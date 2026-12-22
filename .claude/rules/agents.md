---
description: >
  Enforces MCP-first tool usage, subagent routing for parallel work,
  and agent selection guidance for .NET projects.
---

> Edited for this template: differs from dotnet-claude-kit on when to delegate, on which model to use and on the agent routing table (this repo has none). See AGENTS.md → dotnet-claude-kit overrides.
> Source: [dotnet-claude-kit](https://github.com/codewithmukesh/dotnet-claude-kit) `.claude/rules/agents.md`, commit 6de62a5 (kit v0.14.0). MIT License, Copyright (c) 2025 Mukesh Murugan.

# Agent & Tool Usage Rules

## MCP Tools Before File Reading

These tools come from the `cwm-roslyn-navigator` MCP server. When it is not connected, use search and `scripts/verify.sh build` instead.

- **DO** use Roslyn MCP tools (`find_symbol`, `find_references`, `get_public_api`, `get_type_hierarchy`) before reading source files.
  Rationale: MCP tools return focused, token-efficient results. Reading full files wastes context window.

- **DO** use `get_project_graph` before making any structural changes (new projects, moved references).
  Rationale: Understanding the dependency tree prevents circular references and misplaced code.

- **DO** use `get_diagnostics` after modifications instead of running `dotnet build` when possible.
  Rationale: Roslyn diagnostics are faster and return structured data without build artifacts.

- **DON'T** read entire files to find a single method or type. Use `find_symbol` first.
  Rationale: A 500-line file costs tokens. A symbol lookup costs almost nothing.

## Subagent Routing

- **DO** use subagents for large, independent pieces of work, such as a wide investigation across unrelated modules. Do work you could finish in a handful of tool calls yourself, including checking your own changes.
  Rationale: Each subagent re-reads its context and you then read its report, so only sizeable pieces repay the cost.

- **DO** assign one task per subagent for focused execution.
  Rationale: Mixed-task subagents produce unfocused results and harder-to-review outputs.

- **DON'T** use subagents for trivial, single-step tasks. The overhead is not worth it.
  Rationale: Spawning a subagent for a one-liner adds latency without benefit.

## Model Selection

- **DO** use Opus at medium effort for features, bug fixes and design work, and for anything with drawings, screenshots or a mouse.
  Rationale: Raise the effort only when medium falls short; effort levels do not carry over between model versions.

- **DO** use Sonnet, or Opus at low effort, for well-defined routine work that you check yourself.
  Rationale: Faster and cheaper when the result is easy to verify.

- **DON'T** use Fable for anything, including subagents and long or unattended work. Use Opus instead.
  Rationale: The project owner's decision.

- **DO** use model aliases (`opus`, `sonnet`, `haiku`) in agent frontmatter and configs — never pinned version IDs.
  Rationale: Aliases track the latest version of each tier; pinned IDs rot when new versions ship.

## Skill Loading

- **DO** load relevant skills before starting work. Check AGENTS.md skill maps for the current task domain.
  Rationale: Skills carry opinionated patterns and anti-patterns that prevent common mistakes.

- **DON'T** start implementation without checking if a relevant skill exists.
  Rationale: Re-discovering best practices wastes time when they are already codified.
