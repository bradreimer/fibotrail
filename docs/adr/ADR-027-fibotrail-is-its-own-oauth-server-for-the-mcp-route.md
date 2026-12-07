# ADR-027: Fibotrail is its own OAuth server for the MCP route

## Status

Accepted

## Context

The MCP server ([ADR-018](ADR-018-an-mcp-server-answers-questions-with-coarse-read-only-data.md),
[ADR-023](ADR-023-the-mcp-server-may-return-a-trips-main-city.md)) accepts one static bearer
token, `MCP_TOKEN`. That works for clients that take a header. VS Code now expects OAuth instead:

- After a 401, VS Code looks for OAuth metadata and runs the sign-in itself. With no metadata,
  Fibotrail can't offer a sign-in. See [mcp-server.md](../specs/mcp-server.md#discovery-paths).
- VS Code's Copilot sessions can't forward a prompted secret into a header, and its documentation
  warns against tokens in settings files.

The MCP specification (revision 2026-07-28) says an HTTP server that uses OAuth MUST publish
Protected Resource Metadata (RFC 9728) that names an authorization server. That server MUST
publish its own metadata (RFC 8414), use PKCE, and issue tokens bound to the MCP resource
(RFC 8707). Clients get a client ID by, in order of preference: a pre-registered ID, a Client ID
Metadata Document (CIMD), or Dynamic Client Registration (DCR). DCR is deprecated. VS Code
publishes its CIMD at `https://vscode.dev/oauth/client-metadata.json`.

Think of the MCP route as a building with one house key (`MCP_TOKEN`). OAuth adds a front desk.
The question is whose desk.

## Decision

- **Fibotrail runs the front desk itself.** It is the authorization server for `/mcp`. The issuer
  is the address the request reached, which is the same address the MCP screen shows.
- **The owner approves each client by signing in.** `/oauth/authorize` needs the web session. A
  person without one signs in with the existing password first, then sees a consent screen that
  names the client and where it sends the code.
- **Clients identify with CIMD only.** A client ID is the URL of its metadata document. Fibotrail
  fetches it, checks it, and matches the redirect address exactly. No DCR, no pre-registered IDs,
  and no client secrets.
- **Only listed clients may sign in.** `MCP_OAUTH_CLIENTS` lists the allowed metadata URLs. Its
  default is VS Code's: `https://vscode.dev/oauth/client-metadata.json`.
- **Tokens are opaque and stored as hashes**, like web sessions. An access token works only on
  `/mcp`, for one hour. A refresh token works once, for 30 days, and returns a new pair.
- **`MCP_TOKEN` keeps working, and still turns the MCP server on.** OAuth adds a second way in. It
  is not a way to turn MCP on without `MCP_TOKEN`, so the README's promise holds: nothing leaves
  your network unless you set `MCP_TOKEN` and connect a client.
- **The same coarse-data rules apply** to a call made with an OAuth token. Nothing in ADR-018 or
  ADR-023 changes.

## Alternatives considered

- **An outside identity provider**, such as Keycloak, Authentik, Entra ID, or Auth0. Mature, with
  more features. Set aside because it adds a second container or a cloud account to a one-person
  app, and the issuer would differ from the MCP address, which clients handle less reliably.
- **Dynamic Client Registration.** VS Code supports it. Set aside because the MCP specification
  deprecates it, and it lets any program register itself.
- **Keep only `MCP_TOKEN`.** No new code. Set aside because VS Code's Copilot sessions can't use
  it without a token in a file or the environment.
- **Signed tokens (JWT).** No database lookup. Set aside because a database lookup is cheap here,
  and a stored hash can be revoked at once.

## Consequences

- **A new outbound request.** Fibotrail fetches a client's metadata document at sign-in. It sends
  no photo, location, or trip data, only an HTTPS GET of a URL on the allowed list. By default the
  only host it can reach this way is `vscode.dev`. The fetch refuses private addresses, redirects,
  bodies over 5 KB, and waits of over 5 seconds.
- **The consent screen sends the browser to another origin.** The site's security policy limits
  form posts to Fibotrail's own origin. A browser applies that rule to the redirect after a form
  post too, so the consent screen's own policy also names the redirect address's origin.
- **Sign-in needs a return address.** The sign-in screen learns to go back to a local path after
  sign-in, so the owner lands on the consent screen.
- **Revoking.** The `reset-password` command, which already ends every web session, also revokes
  every OAuth token. A screen that lists clients is left for later.
- Database tables for authorization codes and tokens, with hashed values only.
- VS Code connects with only the address in its settings, no token and no client ID.
