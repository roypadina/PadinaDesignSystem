#!/usr/bin/env python3
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile


def run(*args, cwd=None, body=None):
    return subprocess.run(args, cwd=cwd, input=None if body is None else body.encode(),
                          stdout=subprocess.PIPE, check=True).stdout.decode(errors="replace")


def git(*args, cwd=None):
    return run("git", "--literal-pathspecs", *args, cwd=cwd)


def seen_commit(path, other):
    entry = git("ls-tree", "-z", "HEAD", "--", path.rstrip("/"))
    if not entry:
        raise ValueError(f"The seen path {path!r} is missing from HEAD.")
    if entry.startswith("160000 commit "):
        seen = entry.split()[2]
    else:
        words = git("cat-file", "blob", f"HEAD:{path}").split(maxsplit=1)
        seen = words[0] if words else ""
    if not re.fullmatch(r"[0-9a-fA-F]{40}|[0-9a-fA-F]{64}", seen):
        raise ValueError(f"The seen commit in {path!r} must be a full commit ID.")
    try:
        commit = git("--no-lazy-fetch", "rev-parse", "--verify", "--quiet", f"{seen}^{{commit}}", cwd=other).strip()
    except subprocess.CalledProcessError as error:
        if error.returncode != 1:
            raise
        raise ValueError(f"The seen commit {seen} does not exist in the twin repo.") from error
    if commit != seen.lower():
        raise ValueError(f"The seen ID {seen} does not name a commit in the twin repo.")
    try:
        git("merge-base", "--is-ancestor", commit, "HEAD", cwd=other)
    except subprocess.CalledProcessError as error:
        if error.returncode != 1:
            raise
        raise ValueError(f"The seen commit {seen} is not an ancestor of the default branch.") from error
    return commit


def code_span(subject):
    # Anyone's text: kept in a code span it cannot leave, and short enough for GitHub's limit on an issue.
    return "`" + (subject.replace("`", "'").strip()[:200] or "(no subject)") + "`"


def path_list(text):
    lines = (re.sub(r"#.*", "", line).strip().rstrip("/") for line in text.splitlines())
    return [line for line in lines if line]


def update_issue(gh, caller, repo, commits):
    def get(resource, query=""):
        pages = json.loads(gh("api", f"repos/{caller}/{resource}?per_page=100{query}", "--paginate", "--slurp"))
        return (item for page in pages for item in page)

    if not any(label["name"].lower() == "twin" for label in get("labels")):
        gh("label", "create", "twin", "--repo", caller)
    issues = get("issues", "&state=open&labels=twin&sort=created&direction=asc")
    issue = next((item for item in issues if "pull_request" not in item), None)
    if not commits:
        if issue:
            gh("issue", "close", str(issue["number"]), "--repo", caller,
               "--comment", "The pin has moved past every commit.")
        return

    title = f"Review changes in {repo}"
    lines = ["Review these twin changes and update the seen commit when done.", ""]
    for record in commits[:100]:
        sha, date, subject = record.split("\t", 2)
        lines.append(f"- [{sha[:12]}](https://github.com/{repo}/commit/{sha}) {date} {code_span(subject)}")
    if len(commits) > 100:
        lines.extend(["", f"and {len(commits) - 100} more"])
    body = "\n".join(lines)
    fields = ("--repo", caller, "--title", title, "--body-file", "-")
    if issue is None:
        gh("issue", "create", "--label", "twin", *fields, body=body)
    elif (issue["title"], issue["body"]) != (title, body):
        gh("issue", "edit", str(issue["number"]), *fields, body=body)


def report(message, failed=False):
    print(message)
    if summary := os.environ.get("GITHUB_STEP_SUMMARY"):
        with Path(summary).open("a", encoding="utf-8") as file:
            file.write(message + "\n")
    return int(failed)


def check(repo, seen, code, shared, caller, gh, source=None):
    if not re.fullmatch(r"[a-zA-Z0-9-]+/[a-zA-Z0-9_.-]+", repo):
        raise ValueError("The twin repo must be given as owner/name.")
    with tempfile.TemporaryDirectory() as other:
        git("clone", "-q", "--bare", "--no-local", "--filter=blob:none", "--",
            source or f"https://github.com/{repo}", other)
        base = seen_commit(seen, other)
        paths = path_list(code)
        if not paths:
            raise ValueError("List at least one code path to review.")
        log = git("log", "-z", "--full-history", "--reverse", "--date-order", "--format=%H%x09%cs%x09%s",
                  f"{base}..HEAD", "--", *paths, cwd=other)
        commits = log.rstrip("\0").split("\0") if log else []
        update_issue(gh, caller, repo, commits)
        if shared:
            paths = path_list(Path(shared).read_text(encoding="utf-8"))
            problems = [f"The shared list {shared!r} is empty."] if not paths else []
            for path in paths:
                if not any(git("ls-tree", "-z", rev, "--", path, cwd=other) for rev in (base, "HEAD")):
                    problems.append(f"Shared path {path!r} is missing from both commits.")
            if paths:
                changed = git("diff", "--name-only", "--no-renames", "-z", base, "HEAD", "--", *paths, cwd=other)
                problems.extend(f"Shared file changed: {path!r}" for path in changed.split("\0") if path)
            if problems:
                for problem in problems:
                    print(problem.replace("##[", "# #["))  # "##[" is a command for the runner
                print("::error::Fix the shared path list or sync the changed files and update the seen commit.")
                return report("Twin check found a problem with shared files.", failed=True)
        return report("Twin check passed. See the twin issue for code changes." if commits else "Twin check passed.")


if __name__ == "__main__":
    env = os.environ
    try:
        status = check(env["TWIN_REPO"], env["TWIN_SEEN"], env["TWIN_CODE"], env.get("TWIN_SHARED"),
                       env["GITHUB_REPOSITORY"], lambda *args, **kwargs: run("gh", *args, **kwargs))
    except (ValueError, OSError, subprocess.CalledProcessError) as error:
        status = report(f"Twin check failed. {error}", failed=True)
    raise SystemExit(status)
