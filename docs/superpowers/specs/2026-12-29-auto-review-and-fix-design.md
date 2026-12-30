# Automatic checks, review and fixes: design

Date: 2026-12-29. Status: approved by the owner on 2026-12-29, in conversation.

## Intent

The owner wants every change to this repository reviewed, and clear problems fixed, without having to ask for it. A pull request should be ready to merge by the time they look at it.

## What happens when

| Event | Build and checks on Windows | Claude reviews | Claude fixes |
|---|---|---|---|
| The owner opens a pull request, pushes to it, or marks a draft ready | yes | yes | at most one commit |
| The same on a draft | yes | no | no |
| Claude pushes its fix | yes | no | no |
| A pull request from a fork | yes | no | no |
| A push to `main` | yes | no | no |

- **Build and checks**: `build.cmd`, then `tests\animation-check.ps1`. GitHub has no keyboard, so `tests\engine-check.ps1` stays a step for a person.
- **Review**: Claude waits for the checks and reads their output, also when they failed. It comments on the line of each problem and ends with one summary. It does not repeat what an earlier review of the same pull request said, but a clear bug that is still there gets its fix.
- **Fixes**: clear bugs and failed checks, in one commit. What is a choice for the owner stays a comment.
- **Fixes in keyboard code** are pushed too, although GitHub cannot test them. The pull request then gets the label `run the keyboard check before merging`. Keyboard code is `src/Hidpp.cs`, `src/Backlight.cs`, `src/Keeper.cs` and `tests/engine-check.ps1`.

## Rules

- Claude never merges, never pushes to `main` and never forces a push. Its only way to push is one script, which commits only the program's own files, once for each run, and only while the pull request is open.
- No loops: Claude's own push starts the build and the checks, never another review.
- A newer push by the owner stops the review of the one before it.
- The repository is public. Forks get no secrets, and of the comments on a pull request Claude is given only its own and the owner's.
- Claude never weakens a check to make it pass.

## Approaches

How reviews are started:

1. **A GitHub workflow in this repository (picked).** Runs on the owner's Claude plan, can build on Windows, and everything it does is in one file. The owner adds one secret.
2. Claude's managed Code Review with automatic fixes: nothing to maintain, but it needs a Team or Enterprise plan.
3. A Claude cloud task started by pull requests: it pushes as the owner, so its fixes would start it again, and it cannot build on Windows.

What to do with a clear bug in keyboard code:

1. **Push the fix and mark the pull request (picked by the owner).** Every clear fix arrives by itself; it stays untested until someone runs the keyboard check.
2. Only suggest it: nothing untested lands, but most fixes would need a click, because about 70 % of the code talks to the keyboard.

Who pushes the fix:

1. **Claude, through the Claude GitHub App (picked).** GitHub then checks the fix like any other push. A fix that fails on Windows shows as a failed check on the pull request.
2. A separate job, after the fix has passed on Windows: a failing fix would never arrive. But GitHub holds back the runs that such a push starts until someone approves them, so every fix would leave a banner to click. The way around it, a skip marker in the commit message, would end up in the squash commit and switch off the checks on `main`.

## What the owner does

- Once: add the secret `CLAUDE_CODE_OAUTH_TOKEN` (from `claude setup-token`) and merge the workflow. Claude's part starts working after the merge, because the Claude GitHub App only trusts a workflow that is on `main`.
- Always: pull before pushing again, and run the keyboard check when the label asks for it.

## Left to the builder

The wording of the instructions to Claude, the names of files and jobs, and the model: `opus` at `high` effort, which the repository variables `CLAUDE_REVIEW_MODEL` and `CLAUDE_REVIEW_EFFORT` can change, as in the owner's other repository.
