---
alwaysApply: true
description: >
  Enforces MCP-first tool usage, subagent routing for parallel work,
  and agent selection guidance for .NET projects.
---

> Edited for this template: differs from dotnet-claude-kit on when to delegate and on the agent routing table (this repo has none). See AGENTS.md → dotnet-claude-kit overrides.
> Source: [dotnet-claude-kit](https://github.com/codewithmukesh/dotnet-claude-kit) `.claude/rules/agents.md`, commit 6de62a5 (kit v0.14.0). MIT License, Copyright (c) 2025 Mukesh Murugan.

# Agent & Tool Usage Rules

## MCP Tools Before File Reading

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

- **DO** use Sonnet for routine tasks: formatting, simple refactors, test generation, boilerplate.
  Rationale: Sonnet is faster and cheaper for well-defined, low-ambiguity work.

- **DO** use Opus for complex architecture decisions, design reviews, and multi-system analysis.
  Rationale: Opus handles nuance, trade-offs, and large context better for high-stakes decisions.

- **DO** escalate to Fable for the highest-stakes work: greenfield architecture for long-lived systems, or problems that resisted an Opus pass.
  Rationale: Fable is the frontier tier above Opus. Reserve it for decisions where a mistake is very expensive.

- **DO** use model aliases (`fable`, `opus`, `sonnet`, `haiku`) in agent frontmatter and configs — never pinned version IDs.
  Rationale: Aliases track the latest version of each tier; pinned IDs rot when new versions ship.

## Skill Loading

- **DO** load relevant skills before starting work. Check AGENTS.md skill maps for the current task domain.
  Rationale: Skills carry opinionated patterns and anti-patterns that prevent common mistakes.

- **DON'T** start implementation without checking if a relevant skill exists.
  Rationale: Re-discovering best practices wastes time when they are already codified.
