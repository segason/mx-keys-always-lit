#!/usr/bin/env bash
# Commits Claude's fix and pushes it to the pull request's branch. This is the only way Claude can push. It
# runs in the review job of .github/workflows/checks-and-review.yml, once, after Claude has written the commit
# message to review/commit-message.md.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"

message=review/commit-message.md
label='run the keyboard check before merging'
pr=$(jq -r .pull_request.number "$GITHUB_EVENT_PATH")
reviewed=$(jq -r .pull_request.head.sha "$GITHUB_EVENT_PATH")
branch=$(jq -r .pull_request.head.ref "$GITHUB_EVENT_PATH")

if [ "$branch" = "$(jq -r .repository.default_branch "$GITHUB_EVENT_PATH")" ]; then
  echo "Nothing pushed: this pull request comes from $branch itself, and Claude never pushes there."
  exit 1
fi
if [ "$(git rev-parse HEAD)" != "$reviewed" ]; then
  echo "Nothing pushed: this run has made its commit already, and it gets only one."
  exit 1
fi
if [ ! -s "$message" ]; then
  echo "Nothing pushed: write the commit message to $message first."
  exit 1
fi

# The program and its documents, and nothing else. The checkout holds main's version of CLAUDE.md, put there by
# the action: committing every changed file would undo what the pull request changes in it.
git reset --quiet
git add --all -- src tests docs README.md '*.cmd'
if git diff --cached --quiet; then
  echo "Nothing pushed: no file in src, tests, docs, README.md or *.cmd has changed."
  exit 1
fi

# After a merge the fix would never reach main, and it would bring a deleted branch back.
state=$(gh api "repos/$GITHUB_REPOSITORY/pulls/$pr" --jq .state)
if [ "$state" != open ]; then
  echo "Nothing pushed: the pull request was merged or closed in the meantime."
  exit 1
fi
git commit --quiet --file "$message"

# Never forced. If the owner has pushed in the meantime, this fails, and their push gets its own review.
git push --quiet origin "HEAD:refs/heads/$branch"
echo "Pushed $(git rev-parse --short HEAD) to $branch."

changed=$(git diff --name-only "$reviewed" HEAD)
if grep -qE '^(src/(Hidpp|Backlight|Keeper)\.cs|tests/engine-check\.ps1)$' <<< "$changed"; then
  echo "It changes code that talks to the keyboard, which GitHub cannot test. Ask the owner to run the keyboard check, tests/engine-check.ps1, before merging."
  gh label create "$label" --repo "$GITHUB_REPOSITORY" --color D93F0B --description "Claude's fix changed code that GitHub cannot test" 2> /dev/null || true
  if ! gh api --silent "repos/$GITHUB_REPOSITORY/issues/$pr/labels" -f "labels[]=$label"; then
    echo "The label could not be set. Say so in the summary."
  fi
fi
