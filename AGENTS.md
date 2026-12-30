<!-- codebase-memory-mcp:start -->
# Codebase Knowledge Graph (codebase-memory-mcp)

This project uses codebase-memory-mcp to maintain a knowledge graph of the codebase.
ALWAYS prefer MCP graph tools over grep/glob/file-search for code discovery.

## Priority Order
1. `search_graph` — find functions, classes, routes, variables by pattern
2. `trace_path` — trace who calls a function or what it calls
3. `get_code_snippet` — read specific function/class source code
4. `query_graph` — run Cypher queries for complex patterns
5. `get_architecture` — high-level project summary

## When to fall back to grep/glob
- Searching for string literals, error messages, config values
- Searching non-code files (Dockerfiles, shell scripts, configs)
- When MCP tools return insufficient results
<!-- codebase-memory-mcp:end -->

# Testing before deployment and releases

- Before any deployment or release publication, test every user flow end to end. Use the Playwright MCP server for all browser-based interfaces and generated web pages, including happy paths, validation, error handling, keyboard navigation and regressions.
- Desk Wheel is a native Avalonia desktop app. Playwright does not automate its native windows; test those flows with native UI automation or manual testing on Windows and macOS as well. Cover file dragging and dropping, Space wheel switching, conversions, resizing, settings, installation and updates, following `docs/BUILDING.md`.
- Run the required automated tests and build checks. Fix failures and rerun affected checks before deploying.
- Record what was tested and the results. Do not treat a successful build or mocked interaction as proof that the real UI works.
- If any required flow cannot be tested, report the blocker and leave deployment or release publication pending. Never claim untested behavior passed.
