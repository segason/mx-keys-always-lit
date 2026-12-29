# Automatic Checks, Review and Fixes Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every push to a pull request is built and checked on Windows, reviewed by Claude, and clear problems are fixed in one commit.

**Architecture:** One workflow with two jobs. `checks` builds and runs the checks that need no keyboard on a Windows machine. `review` waits for it, then runs `anthropics/claude-code-action` on a Linux machine with a short list of allowed tools. Claude pushes only through `.github/scripts/push-fix.sh`, which holds the rules for a fix.

**Tech Stack:** GitHub Actions, `anthropics/claude-code-action@v1` with a Claude plan token, Bash, Mono's `mcs` for a compile check on Linux.

**Spec:** `docs/superpowers/specs/2026-12-29-auto-review-and-fix-design.md`

## Global Constraints

- Never run `build.cmd` on the owner's PC: its `--quit` stops their running copy. Use a scratch clone and the compiler command in `CLAUDE.md`.
- Claude never merges, never pushes to `main`, never forces a push. One review and at most one fix commit for each push of the owner's.
- Secrets reach only the `review` job, and only for pull requests from branches of this repository, pushed by a person.
- The label is exactly `run the keyboard check before merging`; the keyboard code is `src/Hidpp.cs`, `src/Backlight.cs`, `src/Keeper.cs`, `tests/engine-check.ps1`.
- Do not touch the files another session is changing on `standby-hand-back`, except `CLAUDE.md`, and there only lines away from its changes.

## Review Focus

1. A pull request that changes `CLAUDE.md`: the action puts `main`'s version in the checkout, and a fix must not undo the pull request's change. Test: Task 2, step 1, case 3.
2. The owner pushes while Claude works: Claude's push must fail, not overwrite theirs. Test: Task 2, step 1, case 5.
3. Claude's own push must start neither a second review nor stop the running one. Test: Task 5, step 2.
4. A stranger's comment with instructions must not reach Claude. Test: Task 3, step 2.
5. The check script compares the program with this PC's power plan, and GitHub's machine is a virtual server. Test: Task 1, step 3.

---

### Task 1: Build and checks on Windows

**Files:**
- Create: `.github/workflows/checks-and-review.yml` (triggers, concurrency, job `checks`)

**Interfaces:**
- Produces: job id `checks`; artifact `windows-logs` with `build.txt` and `checks.txt`, uploaded also after a failure.

- [ ] **Step 1:** Write the job: `windows-latest`, the pull request's last commit (not GitHub's merge commit), `build.cmd`, then the check script, both with their output kept.
- [ ] **Step 2:** Run `actionlint` with ShellCheck. Expected: no findings.
- [ ] **Step 3:** With the pull request open (Task 4), read the run. Expected: the job is green and its log ends with `0 failed`. If a power plan check fails there, find out why before changing anything.

### Task 2: The only way to push a fix

**Files:**
- Create: `.github/scripts/push-fix.sh` (mode 755)

**Interfaces:**
- Consumes: `GITHUB_EVENT_PATH` (pull request number, head commit, head branch), `GITHUB_REPOSITORY`, `GH_TOKEN`, and the message in `review/commit-message.md`.
- Produces: `.github/scripts/push-fix.sh`, no arguments. Exit 0: pushed. Any other: nothing pushed, with the reason on the last line.

- [ ] **Step 1:** Write a scratch test against a local bare remote, with a stand-in for `gh` that records its calls. Cases:
  1. A changed file in `src` and a new one in `docs`: one commit on the branch with both.
  2. Nothing changed: exit 1, nothing pushed.
  3. `CLAUDE.md`, `.github/` and `review/` differ too: none of them is in the commit.
  4. A second call in the same run: exit 1, still one commit.
  5. The branch has moved on: the push fails and the branch keeps the newer commit.
  6. `src/Keeper.cs` changed: the label is added, and the output says so. `src/Program.cs` alone: no label.
- [ ] **Step 2:** Run it. Expected: every case fails, because there is no script.
- [ ] **Step 3:** Write the script. Run the test again. Expected: every case passes.

### Task 3: Review and fix

**Files:**
- Modify: `.github/workflows/checks-and-review.yml` (job `review`)

**Interfaces:**
- Consumes: job `checks` and its artifact, `.github/scripts/push-fix.sh`.
- Produces: `review/description.md`, `review/earlier-comments.jsonl` and `review/logs/` for Claude; one summary comment on the pull request.

- [ ] **Step 1:** Write the job and the instructions. Permission mode `dontAsk`, so that everything outside the allowed tools is denied. No comma inside a rule: the action splits the list at commas.
- [ ] **Step 2:** Run the comment filter on made-up comments by `claude[bot]`, the owner and a stranger. Expected: the stranger's is gone.
- [ ] **Step 3:** Dry run on this PC, in a scratch clone with a local bare remote, with stand-ins for `gh`, `mcs` and the comment tool: the arguments and instructions taken from the workflow file, and a branch with one planted bug, one check it breaks and one matter of taste. Expected: a comment on the bug's line, one commit that fixes it, one summary, nothing else changed.

### Task 4: Documents and pull request

**Files:**
- Modify: `CLAUDE.md` ("What is where", and a new part "Pull requests" before "Not known yet")

- [ ] **Step 1:** Describe the automation in `CLAUDE.md`: what runs when, pull before pushing again, drafts while pushing often, what the label asks for.
- [ ] **Step 2:** Check that the branch merges with `standby-hand-back` without conflicts.
- [ ] **Step 3:** Have a fresh reviewer read the whole branch. Fix what holds up.
- [ ] **Step 4:** Push `auto-review` and open the pull request.

### Task 5: Proof, after the owner has added the token and merged

- [ ] **Step 1:** Open a small pull request with a planted bug that breaks a check.
- [ ] **Step 2:** Expected: a failed check, a comment on the line, one commit by Claude, a green check on that commit, one summary, and no second review.
- [ ] **Step 3:** Close it and delete its branch.
