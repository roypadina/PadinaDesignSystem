#!/usr/bin/env python3
from contextlib import redirect_stdout
from datetime import datetime, timedelta, timezone
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.dont_write_bytecode = True
from twin import check, git, list_entries, run, update_issue


class FakeGH:
    def __init__(self):
        self.calls = []
        self.labels = []
        self.issues = []
        self.pushes = []

    def __call__(self, *args, body=None):
        self.calls.append(args[:2])
        if args[0] == "api":
            endpoint = args[1].split("?")[0]
            if args[2:] != ("--paginate", "--slurp"):
                raise AssertionError(args)
            if endpoint == "repos/example/caller/labels":
                return json.dumps([self.labels])
            if endpoint == "repos/example/caller/issues":
                return json.dumps([[issue for issue in self.issues if issue["open"]]])
            if args[1] == "repos/example/other/activity?ref=refs/heads/trunk&time_period=week&per_page=100":
                return json.dumps([self.pushes[:1], self.pushes[1:]])
            raise AssertionError(args)
        if args[args.index("--repo") + 1] != "example/caller":
            raise AssertionError(args)
        if args[:2] == ("label", "create"):
            self.labels.append({"name": args[2]})
            return
        if args[:2] == ("issue", "close"):
            if len(args) != 5:  # a comment would be one more notification
                raise AssertionError(args)
            self.issues[int(args[2]) - 1]["open"] = False
            return
        if args[:2] == ("issue", "create"):
            if args[args.index("--label") + 1] != "twin" or {"name": "twin"} not in self.labels:
                raise AssertionError(args)
            issue = {"number": len(self.issues) + 1, "open": True}
            self.issues.append(issue)
        elif args[:2] == ("issue", "edit"):
            issue = self.issues[int(args[2]) - 1]
        else:
            raise AssertionError(args)
        if args[args.index("--body-file") + 1] != "-" or body is None:
            raise AssertionError(args)
        issue.update(title=args[args.index("--title") + 1], body=body)


class TwinTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.addCleanup(os.chdir, Path.cwd())
        scratch = Path(temp.name)
        self.other, self.app = scratch / "other", scratch / "app"
        self.summary = scratch / "summary"
        environment = patch.dict(os.environ, GIT_CONFIG_GLOBAL=os.devnull, GIT_CONFIG_NOSYSTEM="1",
                                 GIT_ALLOW_PROTOCOL="file", GITHUB_STEP_SUMMARY=str(self.summary))
        environment.start()
        self.addCleanup(environment.stop)
        for repo in (self.other, self.app):
            git("init", "-q", "-b", "trunk", repo)
            git("config", "user.name", "Twin Test", cwd=repo)
            git("config", "user.email", "twin@example.invalid", cwd=repo)
        git("config", "uploadpack.allowFilter", "true", cwd=self.other)
        self.write("Sources/app.swift", "first")
        self.write("Shared/settings.txt", "same")
        self.base = self.snapshot(self.other, "First")
        (self.app / "shared.txt").write_text("# Settings\n\nShared # keep in sync\n")
        self.pin(self.base)
        os.chdir(self.app)
        self.gh = FakeGH()
        self.now = datetime.now(timezone.utc) + timedelta(days=9)  # most tests: every change is old enough for an issue

    def write(self, path, content):
        file = self.other / path
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(content)

    def snapshot(self, repo, subject):
        git("add", "-A", cwd=repo)
        tree = git("write-tree", cwd=repo).strip()
        parents = ("-p", "HEAD") if git("for-each-ref", "refs/heads/trunk", cwd=repo) else ()
        sha = git("commit-tree", tree, *parents, "-m", subject, cwd=repo).strip()
        git("update-ref", "refs/heads/trunk", sha, cwd=repo)
        return sha

    def pin(self, sha):
        git("update-index", "--add", "--cacheinfo", f"160000,{sha},external/App", cwd=self.app)
        tree = git("write-tree", cwd=self.app).strip()
        commit = git("commit-tree", tree, "-m", "Pin the twin", cwd=self.app).strip()
        git("update-ref", "refs/heads/trunk", commit, cwd=self.app)

    def code_change(self, subject="Change code", content="second"):
        self.write("Sources/app.swift", content)
        return self.snapshot(self.other, subject)

    def answer(self, *rows):
        (self.app / "ANSWERS.md").write_text("# Changes\n\n| What | Mac | Date | State |\n|---|---|---|---|\n"
                                             + "".join(f"| {row} |\n" for row in rows))

    def invoke(self, seen="external/App", shared="shared.txt", **answers):
        output = io.StringIO()
        with redirect_stdout(output):
            status = check("example/other", seen, "Sources", shared,
                           "example/caller", self.gh, source=self.other, now=self.now, **answers)
        return status, output.getvalue()

    def test_equal(self):
        status, output = self.invoke()
        self.assertEqual(status, 0)
        self.assertEqual(len(output.splitlines()), 1)
        self.assertEqual(self.summary.read_text(), output)
        self.assertEqual(self.gh.issues, [])

    def test_shared_file_differs(self):
        self.write("Shared/settings.txt", "different")
        self.snapshot(self.other, "Change settings")
        status, output = self.invoke()
        self.assertEqual(status, 1)
        self.assertIn("Shared/settings.txt", output)
        self.assertEqual(output.count("::error::"), 1)
        self.assertEqual(self.gh.issues, [])

    def test_only_code_differs(self):
        sha = self.code_change()
        self.assertEqual(self.invoke()[0], 0)
        self.assertEqual(len(self.gh.issues), 1)
        body = self.gh.issues[0]["body"]
        self.assertIn(f"[{sha[:12]}](https://github.com/example/other/commit/{sha})", body)
        self.assertRegex(body, r" \d{4}-\d{2}-\d{2} `Change code`")

    def test_same_run_does_not_edit(self):
        self.code_change()
        self.assertEqual(self.invoke()[0], 0)
        self.gh.calls.clear()
        self.assertEqual(self.invoke()[0], 0)
        self.assertTrue(all(command == "api" for command, _ in self.gh.calls))

    def test_new_commit_edits_one_issue(self):
        self.code_change("First change")
        self.invoke()
        self.code_change("Second change", "third")
        self.assertEqual(self.invoke()[0], 0)
        self.assertIn(("issue", "edit"), self.gh.calls)
        self.assertEqual(len(self.gh.issues), 1)
        body = self.gh.issues[0]["body"]
        self.assertLess(body.index("First change"), body.index("Second change"))

    def test_moved_pin_closes_issue(self):
        newest = self.code_change()
        self.invoke()
        self.pin(newest)
        self.assertEqual(self.invoke()[0], 0)
        issue = self.gh.issues[0]
        self.assertFalse(issue["open"])

    def test_text_pin_without_shared_check(self):
        (self.app / "seen.txt").write_text(f"{self.base} reviewed\n")
        self.snapshot(self.app, "Record seen commit")
        (self.app / "seen.txt").write_text("uncommitted change\n")
        self.code_change()
        self.assertEqual(self.invoke(seen="seen.txt", shared="")[0], 0)
        self.assertEqual(len(self.gh.issues), 1)

    def test_unknown_seen_commit(self):
        self.pin("f" * 40)
        with self.assertRaisesRegex(ValueError, "does not exist"):
            self.invoke()
        self.assertEqual(self.gh.calls, [])

    def test_seen_commit_is_not_an_ancestor(self):
        tree = git("rev-parse", "HEAD^{tree}", cwd=self.other).strip()
        side = git("commit-tree", tree, "-m", "Side branch", cwd=self.other).strip()
        git("update-ref", "refs/heads/side", side, cwd=self.other)
        self.pin(side)
        with self.assertRaisesRegex(ValueError, "not an ancestor"):
            self.invoke()
        self.assertEqual(self.gh.calls, [])

    def test_missing_shared_path(self):
        (self.app / "shared.txt").write_text("Shared/typo.txt\n")
        status, output = self.invoke()
        self.assertEqual(status, 1)
        self.assertIn("Shared/typo.txt", output)

    def test_subject_stays_in_code_span(self):
        subject = "`one` ``two`` @someone #12 ](x)"
        self.code_change(subject)
        self.invoke()
        self.assertTrue(self.gh.issues[0]["body"].endswith("`'one' ''two'' @someone #12 ](x)`"))

    def test_long_subjects_fit_an_issue(self):
        commits = [f"{number:040x}\t2026-12-28\t{'long `' * 2000}" for number in range(102)]
        update_issue(self.gh, "example/caller", "example/other", list_entries("example/other", commits), True)
        self.assertLess(len(self.gh.issues[0]["body"]), 65000)

    def test_slash_after_a_shared_path(self):
        (self.app / "shared.txt").write_text("Shared/settings.txt/\n")
        self.write("Shared/settings.txt", "different")
        self.snapshot(self.other, "Change settings")
        self.assertEqual(self.invoke()[0], 1)

    def test_file_name_is_no_runner_command(self):
        self.write("Shared/##[warning]x", "new")
        self.snapshot(self.other, "Add a file")
        status, output = self.invoke()
        self.assertEqual(status, 1)
        self.assertNotIn("##[", output)

    def test_deleted_shared_file(self):
        (self.other / "Shared/settings.txt").unlink()
        self.snapshot(self.other, "Delete settings")
        status, output = self.invoke()
        self.assertEqual(status, 1)
        self.assertIn("Shared/settings.txt", output)

    def test_renamed_shared_file(self):
        (self.other / "Shared/settings.txt").rename(self.other / "Shared/renamed.txt")
        self.snapshot(self.other, "Rename settings")
        status, output = self.invoke()
        self.assertEqual(status, 1)
        self.assertIn("Shared/settings.txt", output)
        self.assertIn("Shared/renamed.txt", output)

    def test_shared_diff_and_issue_in_one_run(self):
        self.write("Shared/settings.txt", "different")
        sha = self.code_change()
        self.assertEqual(self.invoke()[0], 1)
        self.assertIn(sha, self.gh.issues[0]["body"])

    def test_empty_shared_list(self):
        (self.app / "shared.txt").write_text("# No paths\n\n")
        status, output = self.invoke()
        self.assertEqual(status, 1)
        self.assertIn("is empty", output)

    def test_malformed_seen_commit(self):
        (self.app / "seen.txt").write_text("HEAD\n")
        self.snapshot(self.app, "Record bad pin")
        with self.assertRaisesRegex(ValueError, "full commit ID"):
            self.invoke(seen="seen.txt")
        self.assertEqual(self.gh.calls, [])

    def test_oldest_issue_is_used(self):
        self.code_change()
        self.gh.issues = [dict(number=n, open=True, title="Old", body="Old") for n in (1, 2)]
        self.invoke()
        self.assertIn("Change code", self.gh.issues[0]["body"])
        self.assertEqual(self.gh.issues[1]["body"], "Old")
        self.assertEqual(len(self.gh.issues), 2)

    def test_issue_lists_at_most_100_commits(self):
        commits = [f"{number:040x}\t2026-12-28\tChange {number}" for number in range(102)]
        update_issue(self.gh, "example/caller", "example/other", list_entries("example/other", commits), True)
        body = self.gh.issues[0]["body"]
        self.assertEqual(body.count("\n- ["), 100)
        self.assertTrue(body.endswith("and 2 more"))

    def test_many_lines_without_an_answer_fit_an_issue(self):
        update_issue(self.gh, "example/caller", "example/other", list_entries("example/other", [], ["x" * 300] * 330), True, "ANSWERS.md")
        body = self.gh.issues[0]["body"]
        self.assertLess(len(body), 65000)
        self.assertTrue(body.endswith("and 230 more"))

    def ask(self):
        return self.invoke(answers="ANSWERS.md", since=self.base)

    def test_every_kind_of_answer_counts(self):
        ids = [self.code_change(f"Change {n}", str(n)) for n in range(4)]
        self.answer(f"One | `{ids[0][:7]}`, `{ids[1][:9]}` | 2026-12-29 | to do",
                    f"Two | `{ids[2][:7]}` | 2026-12-29 | done `{'a' * 7}`",
                    f"Three | `{ids[3]}` | 2026-12-29 | not for Windows: a Mac program")
        self.pin(ids[3])
        self.assertEqual(self.ask(), (0, "Twin check passed.\n"))
        self.assertEqual(self.gh.issues, [])

    def test_pin_cannot_pass_a_change_without_an_answer(self):
        first, second = self.code_change("First", "1"), self.code_change("Second", "2")
        self.answer(f"Second | `{second[:7]}` | 2026-12-29 | to do")
        self.assertEqual(self.ask()[0], 0)  # not passed yet: only the issue says so
        self.pin(second)
        status, output = self.ask()
        self.assertEqual(status, 1)
        self.assertIn(f"passed {first[:12]}", output)
        self.assertNotIn(second[:12], output)
        self.assertIn("First", self.gh.issues[0]["body"])
        self.assertNotIn("Second", self.gh.issues[0]["body"])

    def test_line_without_an_answer_keeps_the_issue_open(self):
        sha = self.code_change()
        self.answer("Old gap | – | 2026-12-29 | no answer yet", f"New one | `{sha[:7]}` | 2026-12-29 | no answer yet")
        self.assertEqual(self.ask()[0], 0)
        body = self.gh.issues[0]["body"]
        self.assertIn("no answer in `ANSWERS.md`", body)
        self.assertIn("- `Old gap`", body)
        self.assertIn(sha, body)
        self.answer("Old gap | – | 2026-12-29 | to do", f"New one | `{sha[:7]}` | 2026-12-29 | to do")
        self.assertEqual(self.ask()[0], 0)
        self.assertFalse(self.gh.issues[0]["open"])

    def test_broken_list_is_an_error(self):
        for row, message in (("A | – | 2026-12-29 | ##[warning]later", "unknown state"), ("A | – | 2026-12-29 | done", "unknown state"),
                             ("A | – | 2026-12-29 | done 20261229", "unknown state"), ("A | – | 2026-12-29 | not for Windows", "unknown state"),
                             ("A | to do", "four cells"), ("A | `abcdef0` | 2026-12-29 | to do", "not one commit"),
                             ("A | – | today | no answer yet", "needs a date")):
            self.answer(row)
            with self.assertRaisesRegex(ValueError, f"Line 5 .*{message}") as caught:
                self.ask()
            self.assertNotIn("##[", str(caught.exception))
        (self.app / "ANSWERS.md").write_text("  | Old gap | – | 2026-12-29 | no answer yet |\n")
        with self.assertRaisesRegex(ValueError, "needs a table"):
            self.ask()
        self.answer()
        with self.assertRaisesRegex(ValueError, "full commit ID"):
            self.invoke(answers="ANSWERS.md")
        self.assertTrue(all(command == "api" for command, _ in self.gh.calls))

    def pushed(self, hours, before, after):
        self.gh.pushes.insert(0, {"timestamp": (self.now - timedelta(hours=hours)).strftime("%Y-%m-%dT%H:%M:%SZ"),
                                  "before": before, "after": after})

    def test_issue_waits_for_24_hours_after_the_push(self):
        self.answer()
        first = self.code_change("First", "1")  # days old by its own date
        self.pushed(23, self.base, first)
        status, output = self.ask()
        self.assertEqual((status, self.gh.issues), (0, []))
        self.assertIn(f"Open changes in example/other: 1. An issue is opened when one has waited for 24 hours.\n\n- [{first[:12]}]", output)
        self.assertEqual(self.summary.read_text(), output)
        self.now += timedelta(hours=2)
        self.assertEqual(self.ask()[0], 0)
        self.assertIn(first, self.gh.issues[0]["body"])

    def test_a_young_change_joins_the_open_issue_and_the_answers_close_it(self):
        self.answer()
        first, second = self.code_change("First", "1"), self.code_change("Second", "2")
        self.pushed(25, self.base, first)
        self.ask()
        self.assertIn("Second", self.gh.issues[0]["body"])  # its push is not listed yet; the first one is what counts
        self.pushed(1, first, second)
        self.gh.calls.clear()
        self.ask()
        self.assertNotIn(("issue", "edit"), self.gh.calls)
        self.answer(f"First | `{first[:7]}` | 2026-12-29 | to do")
        self.ask()
        self.assertTrue(self.gh.issues[0]["open"])
        self.assertNotIn("First", self.gh.issues[0]["body"])
        self.answer(f"Both | `{first[:7]}`, `{second[:7]}` | 2026-12-29 | to do")
        self.assertEqual(self.ask(), (0, "Twin check passed.\n"))
        self.assertFalse(self.gh.issues[0]["open"])
        self.assertEqual(len(self.gh.issues), 1)

    def test_a_change_answered_within_the_day_opens_nothing(self):
        first = self.code_change()
        self.pushed(23, self.base, first)
        self.answer()
        self.ask()
        self.answer(f"First | `{first[:7]}` | 2026-12-29 | to do")
        self.now += timedelta(hours=5)
        self.ask()
        self.assertEqual(self.gh.issues, [])

    def test_a_push_that_is_not_listed_yet_is_not_old(self):
        self.answer()
        self.code_change()
        self.now = datetime.now(timezone.utc) + timedelta(minutes=1)
        self.ask()
        self.assertEqual(self.gh.issues, [])

    def test_a_rewritten_branch_counts_as_new(self):
        self.answer()
        self.pushed(1, "f" * 40, self.code_change())
        self.assertEqual(self.ask()[0], 0)
        self.assertEqual(self.gh.issues, [])

    def test_a_young_line_without_an_answer_waits_too(self):
        first = self.code_change()
        self.pushed(23, self.base, first)
        day = self.now.date()
        self.answer(f"With a commit | `{first[:7]}` | 2026-01-01 | no answer yet", f"Without | – | {day - timedelta(days=1)} | no answer yet")
        output = self.ask()[1]
        self.assertIn("- `Without`", output)
        self.assertEqual(self.gh.issues, [])
        self.answer(f"Without | – | {day - timedelta(days=2)} | no answer yet")
        self.ask()
        self.assertEqual(len(self.gh.issues), 1)

    def test_red_does_not_wait(self):
        first = self.code_change()
        self.pushed(1, self.base, first)
        self.answer()
        self.pin(first)
        status, output = self.ask()
        self.assertEqual((status, self.gh.issues), (1, []))
        self.assertIn(f"passed {first[:12]}", output)

    def test_failed_command_propagates(self):
        with self.assertRaises(subprocess.CalledProcessError):
            run("git", "rev-parse", "--verify", "--quiet", "missing")
        with patch.object(self, "gh", side_effect=subprocess.CalledProcessError(1, "gh")):
            with self.assertRaises(subprocess.CalledProcessError):
                self.invoke()


if __name__ == "__main__":
    unittest.main()
