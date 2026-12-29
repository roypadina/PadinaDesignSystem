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


def seen_commit(path):
    entry = git("ls-tree", "-z", "HEAD", "--", path.rstrip("/"))
    if not entry:
        raise ValueError(f"The seen path {path!r} is missing from HEAD.")
    if entry.startswith("160000 commit "):
        seen = entry.split()[2]
    else:
        words = git("cat-file", "blob", f"HEAD:{path}").split(maxsplit=1)
        seen = words[0] if words else ""
    return seen


def twin_commit(seen, path, other):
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


def read_answers(path, other):
    """The commits that have an answer in the list, and the lines that still wait for one."""
    answered, waiting = set(), []
    lines = enumerate(Path(path).read_text(encoding="utf-8").splitlines(), 1)
    rows = [(number, [cell.strip() for cell in line.strip().strip("|").split("|")])
            for number, line in lines if line.lstrip().startswith("|")]
    if [cells for _, cells in rows[:1]] != [["What", "Mac", "Date", "State"]]:
        raise ValueError(f"{path!r} needs a table with the columns What, Mac, Date and State.")
    for number, cells in rows[2:]:  # after the head and the line under it
        if len(cells) != 4:
            raise ValueError(f"Line {number} of {path!r} does not have four cells.")
        what, commits, _, state = cells
        if state == "no answer yet":
            waiting.append(what)
        elif re.fullmatch(r"to do|done `[0-9a-f]{7,40}`|not for Windows: .+", state):
            for commit in re.findall(r"`([^`]+)`", commits):
                try:
                    answered.add(git("--no-lazy-fetch", "rev-parse", "--verify", "--quiet", f"{commit}^{{commit}}", cwd=other).strip())
                except subprocess.CalledProcessError as error:
                    raise ValueError(f"Line {number} of {path!r} names something that is not one commit of the twin repo.") from error
        else:
            raise ValueError(f"Line {number} of {path!r} has an unknown state.")
    return answered, waiting


def code_span(subject):
    # Anyone's text: kept in a code span it cannot leave, and short enough for GitHub's limit on an issue.
    return "`" + (subject.replace("`", "'").strip()[:200] or "(no subject)") + "`"


def path_list(text):
    lines = (re.sub(r"#.*", "", line).strip().rstrip("/") for line in text.splitlines())
    return [line for line in lines if line]


def update_issue(gh, caller, repo, commits, waiting=(), answers=None):
    def get(resource, query=""):
        pages = json.loads(gh("api", f"repos/{caller}/{resource}?per_page=100{query}", "--paginate", "--slurp"))
        return (item for page in pages for item in page)

    if not any(label["name"].lower() == "twin" for label in get("labels")):
        gh("label", "create", "twin", "--repo", caller)
    issues = get("issues", "&state=open&labels=twin&sort=created&direction=asc")
    issue = next((item for item in issues if "pull_request" not in item), None)
    if not commits and not waiting:
        if issue:
            gh("issue", "close", str(issue["number"]), "--repo", caller,
               "--comment", "Every change has an answer." if answers else "The pin has moved past every commit.")
        return

    title = f"Review changes in {repo}"
    lines = [f"These changes have no answer in `{answers}` yet: to do, done or not for Windows." if answers
             else "Review these twin changes and update the seen commit when done.", ""]
    entries = [f"- {code_span(what)}" for what in waiting]
    for record in commits:
        sha, date, subject = record.split("\t", 2)
        entries.append(f"- [{sha[:12]}](https://github.com/{repo}/commit/{sha}) {date} {code_span(subject)}")
    lines += entries[:100]
    if len(entries) > 100:
        lines.extend(["", f"and {len(entries) - 100} more"])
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


def check(repo, seen, code, shared, caller, gh, source=None, answers=None, since=None):
    if not re.fullmatch(r"[a-zA-Z0-9-]+/[a-zA-Z0-9_.-]+", repo):
        raise ValueError("The twin repo must be given as owner/name.")
    with tempfile.TemporaryDirectory() as other:
        git("clone", "-q", "--bare", "--no-local", "--filter=blob:none", "--",
            source or f"https://github.com/{repo}", other)
        base = twin_commit(seen_commit(seen), seen, other)
        start = twin_commit(since or "", "since", other) if answers else base
        paths = path_list(code)
        if not paths:
            raise ValueError("List at least one code path to review.")
        log = git("log", "-z", "--full-history", "--reverse", "--date-order", "--format=%H%x09%cs%x09%s",
                  f"{start}..HEAD", "--", *paths, cwd=other)
        commits = log.rstrip("\0").split("\0") if log else []
        problems, waiting = [], []
        if answers:
            answered, waiting = read_answers(answers, other)
            commits = [record for record in commits if record.split("\t")[0] not in answered]
            passed = set(git("rev-list", base, cwd=other).split())
            problems = [f"The pin has passed {record[:12]}, which has no answer in {answers!r}."
                        for record in commits if record.split("\t")[0] in passed]
        update_issue(gh, caller, repo, commits, waiting, answers)
        if shared:
            paths = path_list(Path(shared).read_text(encoding="utf-8"))
            if not paths:
                problems.append(f"The shared list {shared!r} is empty.")
            for path in paths:
                if not any(git("ls-tree", "-z", rev, "--", path, cwd=other) for rev in (base, "HEAD")):
                    problems.append(f"Shared path {path!r} is missing from both commits.")
            if paths:
                changed = git("diff", "--name-only", "--no-renames", "-z", base, "HEAD", "--", *paths, cwd=other)
                problems.extend(f"Shared file changed: {path!r}" for path in changed.split("\0") if path)
        if problems:
            for problem in problems:
                print(problem.replace("##[", "# #["))  # "##[" is a command for the runner
            print("::error::" + ("Write the missing answers, or f" if answers else "F")
                  + "ix the shared path list or sync the changed files and update the seen commit.")
            return report(f"Twin check found a problem with {'answers or ' if answers else ''}shared files.", failed=True)
        return report("Twin check passed. See the twin issue for code changes." if commits or waiting else "Twin check passed.")


if __name__ == "__main__":
    env = os.environ
    try:
        status = check(env["TWIN_REPO"], env["TWIN_SEEN"], env["TWIN_CODE"], env.get("TWIN_SHARED"),
                       env["GITHUB_REPOSITORY"], lambda *args, **kwargs: run("gh", *args, **kwargs),
                       answers=env.get("TWIN_ANSWERS"), since=env.get("TWIN_SINCE"))
    except (ValueError, OSError, subprocess.CalledProcessError) as error:
        status = report(f"Twin check failed. {error}", failed=True)
    raise SystemExit(status)
