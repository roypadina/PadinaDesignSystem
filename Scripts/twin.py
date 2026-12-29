#!/usr/bin/env python3
from datetime import datetime, timedelta, timezone
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile

GRACE = timedelta(hours=24)  # so long a change may wait for an answer before an issue is opened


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


def old_commits(gh, repo, other, now):
    """The commits that were on the twin's default branch before the grace time: when they were pushed counts."""
    branch = git("symbolic-ref", "--short", "HEAD", cwd=other).strip()
    pages = json.loads(gh("api", f"repos/{repo}/activity?ref=refs/heads/{branch}&time_period=week&per_page=100", "--paginate", "--slurp"))
    limit = now - GRACE
    recent = [(when, push["before"]) for page in pages for push in page
              if (when := datetime.fromisoformat(push["timestamp"].replace("Z", "+00:00"))) > limit]
    tip = min(recent)[1] if recent else "HEAD"
    try:
        git("--no-lazy-fetch", "rev-parse", "--verify", "--quiet", f"{tip}^{{commit}}", cwd=other)
    except subprocess.CalledProcessError as error:
        if error.returncode != 1:
            raise
        return set()  # the branch was new or rewritten within the grace time
    # GitHub can list a push late, so the commit itself must be old enough too.
    return set(git("rev-list", f"--min-age={int(limit.timestamp())}", tip, cwd=other).split())


def read_answers(path, other, old, now):
    """The commits that have an answer in the list, the lines that still wait for one, and whether one of those waits too long."""
    answered, waiting, late = set(), [], False
    lines = enumerate(Path(path).read_text(encoding="utf-8").splitlines(), 1)
    rows = [(number, [cell.strip() for cell in line.strip().strip("|").split("|")])
            for number, line in lines if line.lstrip().startswith("|")]
    if [cells for _, cells in rows[:1]] != [["What", "Mac", "Date", "State"]]:
        raise ValueError(f"{path!r} needs a table with the columns What, Mac, Date and State.")
    for number, cells in rows[2:]:  # after the head and the line under it
        if len(cells) != 4:
            raise ValueError(f"Line {number} of {path!r} does not have four cells.")
        what, commits, date, state = cells
        if not re.fullmatch(r"no answer yet|to do|done `[0-9a-f]{7,40}`|not for Windows: .+", state):
            raise ValueError(f"Line {number} of {path!r} has an unknown state.")
        named = set()
        for commit in re.findall(r"`([^`]+)`", commits):
            try:
                named.add(git("--no-lazy-fetch", "rev-parse", "--verify", "--quiet", f"{commit}^{{commit}}", cwd=other).strip())
            except subprocess.CalledProcessError as error:
                raise ValueError(f"Line {number} of {path!r} names something that is not one commit of the twin repo.") from error
        if state != "no answer yet":
            answered |= named
            continue
        waiting.append(what)
        if named:
            late |= bool(named & old)
        else:
            try:
                noted = datetime.strptime(date, "%Y-%m-%d").replace(tzinfo=timezone.utc)
            except ValueError as error:
                raise ValueError(f"Line {number} of {path!r} needs a date like 2026-12-29.") from error
            late |= noted + timedelta(days=1) + GRACE <= now  # the line has a day, not a time: counted from its end
    return answered, waiting, late


def code_span(subject):
    # Anyone's text: kept in a code span it cannot leave, and short enough for GitHub's limit on an issue.
    return "`" + (subject.replace("`", "'").strip()[:200] or "(no subject)") + "`"


def path_list(text):
    lines = (re.sub(r"#.*", "", line).strip().rstrip("/") for line in text.splitlines())
    return [line for line in lines if line]


def list_entries(repo, commits, waiting=()):
    entries = [f"- {code_span(what)}" for what in waiting]
    for record in commits:
        sha, date, subject = record.split("\t", 2)
        entries.append(f"- [{sha[:12]}](https://github.com/{repo}/commit/{sha}) {date} {code_span(subject)}")
    return entries


def update_issue(gh, caller, repo, entries, late, answers=None):
    """Opens the issue only when a change waits too long. No comments: each one is a notification."""
    def get(resource, query=""):
        pages = json.loads(gh("api", f"repos/{caller}/{resource}?per_page=100{query}", "--paginate", "--slurp"))
        return (item for page in pages for item in page)

    if not any(label["name"].lower() == "twin" for label in get("labels")):
        gh("label", "create", "twin", "--repo", caller)
    issues = get("issues", "&state=open&labels=twin&sort=created&direction=asc")
    issue = next((item for item in issues if "pull_request" not in item), None)
    if not entries:
        if issue:
            gh("issue", "close", str(issue["number"]), "--repo", caller)
        return
    if issue is None and not late:
        return

    title = f"Review changes in {repo}"
    lines = [f"These changes have no answer in `{answers}` yet: to do, done or not for Windows." if answers
             else "Review these twin changes and update the seen commit when done.", ""]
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


def check(repo, seen, code, shared, caller, gh, source=None, answers=None, since=None, now=None):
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
        problems, waiting, late = [], [], False
        now = now or datetime.now(timezone.utc)
        old = old_commits(gh, repo, other, now)
        if answers:
            answered, waiting, late = read_answers(answers, other, old, now)
            commits = [record for record in commits if record.split("\t")[0] not in answered]
            passed = set(git("rev-list", base, cwd=other).split())
            problems = [f"The pin has passed {record[:12]}, which has no answer in {answers!r}."
                        for record in commits if record.split("\t")[0] in passed]
        entries = list_entries(repo, commits, waiting)
        if entries:  # release-state.sh reads this list from the log, up to the first line that is no entry
            report("\n".join([f"Open changes in {repo}: {len(entries)}. An issue is opened when one has waited for 24 hours.", "",
                              *entries, ""]).replace("##[", "# #["))
        update_issue(gh, caller, repo, entries, late or any(record.split("\t")[0] in old for record in commits), answers)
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
        return report("Twin check passed.")


if __name__ == "__main__":
    env = os.environ
    try:
        status = check(env["TWIN_REPO"], env["TWIN_SEEN"], env["TWIN_CODE"], env.get("TWIN_SHARED"),
                       env["GITHUB_REPOSITORY"], lambda *args, **kwargs: run("gh", *args, **kwargs),
                       answers=env.get("TWIN_ANSWERS"), since=env.get("TWIN_SINCE"))
    except (ValueError, OSError, subprocess.CalledProcessError) as error:
        status = report(f"Twin check failed. {error}", failed=True)
    raise SystemExit(status)
