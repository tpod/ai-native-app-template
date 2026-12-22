---
description: >
  Enforces conventional commits, branch naming conventions, atomic commits,
  and PR verification workflow for .NET projects.
---

> Edited for this template: differs from dotnet-claude-kit on branch prefixes and the check before a PR. See AGENTS.md → dotnet-claude-kit overrides.
> Source: [dotnet-claude-kit](https://github.com/codewithmukesh/dotnet-claude-kit) `.claude/rules/git-workflow.md`, commit 6de62a5 (kit v0.14.0). MIT License, Copyright (c) 2025 Mukesh Murugan.

# Git Workflow Rules

## Commit Messages

- **DO** use conventional commit prefixes: `feat:`, `fix:`, `refactor:`, `test:`, `docs:`, `chore:`.
  Rationale: Enables automated changelogs, semantic versioning, and scannable git history.

- **DO** write the commit body to explain "why", not "what". The diff shows what changed.
  Rationale: Future readers need motivation and context, not a narration of the code changes.

- **DON'T** write vague messages like "fix bug" or "update code".
  Rationale: Useless in git log. Every commit message should be greppable and meaningful.

## Branch Naming

- **DO** use Conventional Commit types as branch prefixes: `feat/`, `fix/`, `refactor/`.
  Rationale: Prefixes make branch purpose obvious in listings and CI pipeline rules.

- **DON'T** use personal or opaque branch names like `my-branch` or `wip`.
  Rationale: Branch names should communicate intent to the whole team.

## Atomic Commits

- **DO** make one logical change per commit. A feature and its tests belong together.
  Rationale: Atomic commits enable clean reverts, bisects, and cherry-picks.

- **DO** include test changes in the same commit as the feature or fix they cover.
  Rationale: Tests and implementation are one logical unit. Separating them breaks bisectability.

- **DON'T** bundle unrelated changes in a single commit.
  Rationale: Mixed commits make code review harder and reverts dangerous.

## Branch Safety

- **DON'T** force-push to main or master. Ever.
  Rationale: Force-push rewrites shared history and can destroy other contributors' work. (Hook bypass rules live in `hooks.md`.)

## PR Process

- **DO** run `scripts/verify.sh` before creating a PR; it must print `VERIFY OK`. When only Markdown changed, `scripts/verify.sh api` with `STAGE OK` is enough.
  Rationale: Broken PRs waste reviewer time and block CI pipelines.

- **DO** keep PRs focused on a single concern. Split large changes into stacked PRs.
  Rationale: Smaller PRs get faster, higher-quality reviews.
