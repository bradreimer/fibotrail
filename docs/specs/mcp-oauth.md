# MCP sign-in with OAuth

Tracking issue: [#235](https://github.com/bradreimer/fibotrail/issues/235).

## Purpose

This spec defines how an MCP client, starting with VS Code, signs in to Fibotrail's MCP server
with OAuth instead of a copied token. The decision is
[ADR-027](../adr/ADR-027-fibotrail-is-its-own-oauth-server-for-the-mcp-route.md). The MCP server
itself, its tools, and its result rules are in [mcp-server.md](mcp-server.md), and don't change.

Think of `MCP_TOKEN` as a house key you copy into each client. OAuth is a front desk: the client
asks at the desk, you confirm in your browser that it's you and that you trust the client, and the
desk hands the client a key card that works only on `/mcp` and expires.

```text
VS Code ──POST /mcp──────────────────────────────▶ 401 + resource_metadata
VS Code ──GET protected resource metadata──────────▶ names Fibotrail as the authorization server
VS Code ──GET authorization server metadata────────▶ endpoints, PKCE, CIMD supported
Browser ──GET /oauth/authorize────────────────────▶ sign in if needed ──▶ consent screen
Fibotrail ──GET client metadata (vscode.dev)───────▶ checks the client and its redirect address
You ──Allow──▶ redirect to VS Code with a code
VS Code ──POST /oauth/token (code + verifier)──────▶ access token (1 hour) + refresh token
VS Code ──POST /mcp with the access token──────────▶ tools
```

## User story

As a Fibotrail owner who uses VS Code, I want VS Code to sign in to Fibotrail's MCP server with a
normal browser prompt, so that I connect without copying a long-lived token into a file or an
environment variable.

## Goals

- In VS Code, a settings file with only the address connects after one browser sign-in, in a chat
  and in a Copilot agent session.
- Only the owner, signed in to the web app, can approve a client.
- Only clients on an allowed list can ask, and by default that is VS Code.
- A code or token never appears in a log, an error, or a response it doesn't belong in.
- `MCP_TOKEN` keeps working exactly as before.

## Non-goals

- Dynamic Client Registration, which the MCP specification deprecates.
- Pre-registered client IDs and client secrets.
- The device code grant, OpenID Connect, and `private_key_jwt`.
- An outside identity provider.
- More than one user, or more than one scope.
- A screen that lists or revokes clients. The `reset-password` command revokes every token.
- Turning the MCP server on without `MCP_TOKEN`.

## Requirements

### When OAuth is on

- OAuth is on when the MCP server is on (`MCP_TOKEN` is set) and `MCP_OAUTH_CLIENTS` isn't `none`.
- `MCP_OAUTH_CLIENTS` is a comma-separated list of client metadata URLs. Unset or empty, it is
  `https://vscode.dev/oauth/client-metadata.json`. Each entry must be an `https` URL with a path,
  or startup stops with an error that names the variable and the entry.
- When OAuth is off, everything in this spec answers as it does without it: the discovery paths
  answer 404, `/oauth/` routes answer 404, and the 401 from `/mcp` has no `resource_metadata`.

### Addresses

- **The origin** is the scheme and host the request reached, after the forwarded headers that the
  server already trusts. The issuer is the origin. The resource is the origin plus `/mcp`.
- Nothing is configured by hand, so the metadata always matches the address the MCP screen shows.
  A plain `http` origin works on `localhost` only in clients that allow it. VS Code is expected to
  need `https` elsewhere. See open question 2.

### Discovery

- **The 401 from `/mcp`** says
  `WWW-Authenticate: Bearer resource_metadata="<origin>/.well-known/oauth-protected-resource/mcp", scope="mcp:read"`.
- **Protected resource metadata** (RFC 9728) answers at
  `/.well-known/oauth-protected-resource/mcp` and at `/.well-known/oauth-protected-resource`, with
  no session:

  ```json
  {
    "resource": "<origin>/mcp",
    "authorization_servers": ["<origin>"],
    "scopes_supported": ["mcp:read"],
    "bearer_methods_supported": ["header"]
  }
  ```

- **Authorization server metadata** (RFC 8414) answers at
  `/.well-known/oauth-authorization-server`, with no session:

  ```json
  {
    "issuer": "<origin>",
    "authorization_endpoint": "<origin>/oauth/authorize",
    "token_endpoint": "<origin>/oauth/token",
    "scopes_supported": ["mcp:read"],
    "response_types_supported": ["code"],
    "grant_types_supported": ["authorization_code", "refresh_token"],
    "code_challenge_methods_supported": ["S256"],
    "token_endpoint_auth_methods_supported": ["none"],
    "client_id_metadata_document_supported": true,
    "authorization_response_iss_parameter_supported": true
  }
  ```

  It has no `registration_endpoint`.
- Every other path under `/.well-known/` still answers 404.

### The client metadata document

The client ID is the URL of the client's metadata document (CIMD). At `/oauth/authorize`,
Fibotrail checks it in this order, and stops at the first failure:

1. The `client_id` is on the allowed list, compared as exact strings.
2. The fetch: an HTTPS GET with no cookies or credentials, which follows no redirect, gives up
   after 5 seconds, and reads at most 5 KB. The address it connects to is checked when it
   connects, so a name that resolves to a loopback, private, link-local, unique-local, or
   multicast address is refused, even after a DNS change.
3. The status is 200 and the body is a JSON object.
4. `client_id` equals the URL exactly. `client_name` is a non-empty string. `redirect_uris` is a
   non-empty list of strings. `token_endpoint_auth_method`, if present, is `none`.
5. The request's `redirect_uri` equals one of `redirect_uris` exactly, and is an `http` or
   `https` address.

- A field given twice in a request counts as missing.
- A document is cached for its `Cache-Control: max-age`, at most 24 hours, and for 5 minutes when
  it gives none. A failed fetch isn't cached.
- These failures never redirect, because the redirect address isn't trusted yet. They show an
  error screen that names the step that failed, with status 400.

### The authorize screen

`GET /oauth/authorize` takes `response_type`, `client_id`, `redirect_uri`, `code_challenge`,
`code_challenge_method`, `resource`, `scope`, and `state`.

- **The client is checked first**, as above.
- **Then the request.** Each of these is redirected back to the client as
  `redirect_uri?error=invalid_request&state=…&iss=<issuer>`, or `error=unsupported_response_type`
  or `error=invalid_scope`:
  - `response_type` isn't `code`;
  - `code_challenge` is missing, or isn't 43 to 128 characters of `A–Z a–z 0–9 - . _ ~`;
  - `code_challenge_method` isn't `S256`;
  - `resource` isn't `<origin>/mcp`;
  - `scope` is present and holds a scope other than `mcp:read` and `offline_access`. A refresh
    token is issued either way, so `offline_access` changes nothing.
  - `state` is passed back as it came, and left out when it was missing.
- `GET /oauth/authorize` is a public route, so it can send a signed-out person to sign in.
- **Without a session**, the screen redirects to `/sign-in?return=<this path and query>`. After a
  correct password, sign-in goes back there. Sign-in follows `return` only when it starts with
  `/oauth/authorize?`. Any other value goes to `/`.
- **With a session**, the consent screen shows:
  - the heading "Allow {client name} to read your trips?";
  - the client's `client_name`, HTML-encoded, and the redirect address's host;
  - what the client can read, in the words of the MCP screen's **What your AI client sees**;
  - when the redirect host is `localhost`, `127.0.0.1`, or `[::1]`, the note "Allow only if you
    just started this sign-in from {client name} on this computer. Another app on the computer
    could claim to be it.";
  - two buttons, **Allow** and **Don't allow**, at least 44 px high.
- The consent screen's security policy is the site's, with the redirect address's origin added to
  `form-action`. A browser applies `form-action` to the redirect after a form post, and the
  redirect leaves Fibotrail's origin.

`POST /oauth/authorize` carries the same fields, the anti-forgery token, and the choice. It needs a
session.

- It checks everything again, from the cached client document.
- **Don't allow** redirects with `error=access_denied`.
- **Allow** redirects with `code`, `state`, and `iss`. The code is 32 random bytes, base64url, and
  is good once, for 60 seconds, only with the same `client_id`, `redirect_uri`, and `resource`, and
  the verifier for its challenge.

### The token endpoint

`POST /oauth/token` takes a form body, needs no session and no anti-forgery token, and answers
JSON with `Cache-Control: no-store`.

- **`grant_type=authorization_code`** needs `code`, `redirect_uri`, `client_id`, `code_verifier`,
  and `resource`. They must match the code, and `BASE64URL(SHA256(code_verifier))` must equal the
  challenge. A code is spent by its first use, right or wrong.
- **`grant_type=refresh_token`** needs `refresh_token`, `client_id`, and `resource`, matching the
  token. The refresh token is spent, and a new pair is issued.
- A good request answers 200:

  ```json
  {
    "access_token": "…",
    "token_type": "Bearer",
    "expires_in": 3600,
    "refresh_token": "…",
    "scope": "mcp:read"
  }
  ```

- A bad request answers 400 with `{ "error": "invalid_request" }`, `invalid_grant`,
  `unsupported_grant_type`, or `invalid_client`, and no other detail.
- The token endpoint counts toward the MCP limit of 60 requests a minute.

### Tokens

- Codes, access tokens, and refresh tokens are 32 random bytes, base64url. The database keeps only
  their SHA-256 hashes, with the client ID, the resource, and when each expires.
- An access token lasts 1 hour, and a refresh token 30 days. Both are guesses to check with use.
- Expired rows are deleted when a token is issued.
- `/mcp` accepts `MCP_TOKEN` or a live access token. Every other rule of `/mcp` applies to both: the
  limit, the `Origin` check, the methods, and the results. An access token never works on `/api`,
  and a web session still can't call `/mcp`.
- The `reset-password` command deletes every code and token, as it ends every web session.
- No code, token, verifier, or `state` value appears in a log line or an error message.

### The MCP screen

- `GET /api/mcp/status` adds `oauth`, true when OAuth is on.
- **With OAuth on**, the VS Code way holds only `"type": "http"` and the address, and says that VS
  Code opens a browser to sign in the first time. The token steps are left out for VS Code.
- **With OAuth off**, the VS Code way is the one in [mcp-server.md](mcp-server.md#the-mcp-screen).

## Acceptance criteria

- A 401 from `/mcp` carries the `resource_metadata` and `scope` above. With
  `MCP_OAUTH_CLIENTS=none`, it carries only `Bearer`.
- Both metadata documents answer without a session, with the issuer equal to the request's origin,
  `client_id_metadata_document_supported: true`, and no `registration_endpoint`.
- A whole flow, against a fake metadata document shaped like VS Code's, ends with a tool list from
  `/mcp`: authorize without a session goes to sign-in, sign-in returns to the consent screen,
  **Allow** redirects with a code, `state`, and `iss`, and the token endpoint returns a pair.
- These are refused with the error screen, with nothing issued and no redirect: a client that isn't
  listed, a document whose `client_id` differs, a document without `client_name` or
  `redirect_uris`, a `redirect_uri` that isn't listed, a fetch that redirects, a body over 5 KB, and
  a host that resolves to a private address.
- A missing challenge, a `plain` method, and a wrong `resource` redirect with `invalid_request`.
- **Don't allow** redirects with `access_denied`.
- The consent screen names the client and the redirect host, warns for a loopback redirect, and its
  `form-action` includes the redirect origin.
- Sign-in returns to `/oauth/authorize?…` and ignores a `return` to anywhere else.
- A code works once, only with the right verifier, the same redirect address and resource, and
  within 60 seconds.
- A refresh token works once and returns a new pair.
- An access token works on `/mcp` and not on `/api`. An expired one gets 401. After
  `reset-password`, every token gets 401.
- `MCP_TOKEN` still works.
- No code, token, or verifier appears in a log line or a response body other than its own, in a
  test that runs the whole flow.
- With OAuth on, the MCP screen's VS Code way holds only the address.
- `./scripts/check.sh` passes.

## Open questions

1. **Which redirect address does VS Code use?** Its metadata lists `http://127.0.0.1:33418/` and
   `https://vscode.dev/redirect`. Desktop VS Code likely uses the first. Both are accepted. Record
   what a real run uses.
2. **Does VS Code require `https` for the issuer?** Likely yes, except on `localhost`. Record it
   with the run in VS Code.
3. **Are 1 hour and 30 days the right lifetimes?** Guesses. Change them here after real use.
