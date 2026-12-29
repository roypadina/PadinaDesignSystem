# Check an app's twin

Add this workflow to each app's repo, with `repo` set to the other public repo. Call it by commit, never by `@main`. Do not make it a required check.

```yaml
name: Twin
on:
  push:
    branches: [main]
  schedule:
    - cron: "23 5 * * *"
  workflow_dispatch:
permissions:
  contents: read
  issues: write
jobs:
  twin:
    uses: roypadina/PadinaDesignSystem/.github/workflows/twin.yml@<commit>
    with:
      repo: owner/App
      seen: external/App
      shared: shared.txt
      code: |
        Sources
```

`seen` points to the last commit of the other repo that someone reviewed. Use either a submodule path or a committed text file with the full commit ID as its first word. For a submodule, the check reads the commit recorded in `HEAD` without checking out the submodule. Update the pin after reviewing through that commit on the twin's default branch.

`code` lists files or directories in the other repo, one per line. New commits touching them go into the `twin` issue, oldest first. The issue closes when the pin moves past every listed commit.

`shared` names a file in this repo. List one file or directory from the other repo per line. Blank lines are skipped and `#` starts a comment. The check fails when shared files differ from the pin or a listed path is missing from both commits. The issue still updates. Omit `shared` to skip this check. A list with no paths is an error.

## Answers: what happens with each change

A Windows repo adds two inputs:

```yaml
      answers: MAC-CHANGES.md
      since: <full ID of the Mac commit the first version was made from>
```

`answers` names a table in this repo with the columns What, Mac, Date and State. Mac holds commit IDs of at least seven characters. A state is one of:

- `to do`
- `done` and the commit in this repo
- `not for Windows:` and the reason
- `no answer yet`

The issue then lists every commit after `since` that no answered line names, and every line without an answer. Moving the pin no longer takes a commit off the issue. The check fails when the pin has passed a commit without an answer, or when a line of the table cannot be read. Never move `since`: that would hide changes.
