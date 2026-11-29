# 0021. Read-only MCP server on the Host, tools registered by modules

- **Status:** Accepted
- **Date:** 2026-11-28

## Context

The maintainer wants to ask Claude about the collected data ("where are 2-room flats cheapest per m² near
Kraków?") instead of writing SQL or clicking through the UI. Claude is used through an existing Claude Code
subscription: no paid API. The answers must be the numbers the UI shows, computed the same way, with their
method and sample size, so an LLM cannot draw different conclusions than the person using the UI.

Constraints: one user, a home server reached on the home network or through Tailscale, no login in the web UI
(SPEC, Non-goals), modules that work on their own, and a platform that contains no module-specific code (ADR 0002).

## Decision

The Host serves an **MCP server over Streamable HTTP at `/mcp`**, built with the official C# SDK
(`ModelContextProtocol.AspNetCore`), stateless, next to the HTTP API on the same port. **Each module registers
its own tools** in its root (`services.AddMcpServer().WithTools<T>()`), so a disabled module contributes no
tools and the platform knows none of them.

- Tools are **read-only** (marked `ReadOnly`, `Idempotent`, not `OpenWorld`): they never change data or start
  jobs. A tool is a thin caller of the same Application handler as the HTTP endpoint; no statistic is computed in
  SQL behind one entry point only (AGENTS.md, "API results are readable").
- A tool class lives in the module's Api layer. Tool names start with the module (`housing_compare_market`); every
  tool and parameter has a description that says what it returns, units and accepted values. Filters are the
  same objects and keys as the HTTP query (`OfferFilterQuery`), and enums are names, as in the HTTP API.
- Results are compact (aggregates and pages of at most a few dozen items) and self-describing: method, sample
  size, what was left out and why.
- **No login**, like the web UI: `/mcp` is reachable wherever the UI is (home network, Tailscale), and nowhere else.
  The client is Claude Code on the maintainer's machine: `claude mcp add --transport http bastion http://<server>/mcp`.

## Alternatives considered

- **MCP over the database (a generic Postgres MCP server):** no code, but the LLM writes its own SQL: it would
  miss the statistics exclusions, estimated rents and the method, and give numbers the UI does not show.
- **stdio server as a separate executable:** works with every client, but needs the code and the database
  connection on the client machine, or a second process on the server; HTTP reuses the running app.
- **Claude Desktop or claude.ai connectors:** they connect from Anthropic's cloud, so the home server would have to
  be reachable from the internet, with a login. Not worth it for one user; Claude Code connects from the
  maintainer's own machine.
- **Tools in the platform calling module endpoints over HTTP:** one place for MCP, but the platform would hold
  module-specific tool descriptions, and every tool would be a second API client.

## Consequences

- A new module statistic is available to Claude by adding a method to the module's tool class.
- The MCP endpoint has the same trust as the UI: anyone who can open the UI can read the data through MCP. Revisit
  together with the login if Bastion is ever reachable from the internet.
- The SDK is one more dependency on the Host and on module Api layers; its protocol revisions follow the MCP
  specification (stateless by default since 2026-07-28).
- Write tools (e.g. triage of offers) need their own decision: they would change data without the UI.
