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
