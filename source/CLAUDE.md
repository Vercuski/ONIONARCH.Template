# CLAUDE.md

The rules for this service are in AGENTS.md, shared with every coding agent:

@AGENTS.md

## Claude Code

Skills in `.claude/skills/` cover the common changes:

- `add-use-case`: a command or query with its handler and tests.
<!--#if (HasApi) -->
- `add-endpoint`: a controller action that sends a request to a use case.
<!--#endif -->
<!--#if (HasEfCore) -->
- `add-ef-migration`: a migration after an entity or mapping change.
<!--#endif -->
<!--#if (SourceGenerators) -->
- `fix-analyzer-findings`: VBB findings and other build warnings.
<!--#endif -->

When the `factory` MCP server is connected (see `.mcp.json`), run its `verify_service` tool before saying a change is
done.
