# Connections (MCP)

SignetMail can be connected to AI tools such as **Claude** through the **Model Context Protocol (MCP)**, an open standard that lets an assistant call tools on your server. Once connected, you can ask in plain language:

- *"Which signature does Ana Novak get, and why?"*
- *"List the rules in the order they are evaluated and tell me which ones have expired."*
- *"Show me the Liquid source of the `default` signature and suggest how to make it shorter."*
- *"Which campaigns are running right now and how many clicks did they get?"*
- *"What changed in the portal this week?"*

> **Read-only.** A connected tool can only **read**. It cannot publish, edit, delete, grant access or change anything. Changes are always made by people in the portal, where they are reviewed and recorded in the [audit log](audit.md).

## What a connected tool can see

| Tool | What it returns |
|---|---|
| `list_organizations` | The organization tree and the fields available to templates as `org.*`. |
| `list_signatures` | Signatures with status (Draft, Live, Disabled), published version and pending changes. |
| `get_signature` | The Liquid/HTML source of a signature: the current draft and the published version. |
| `list_rules` | The assignment rules in evaluation order with criteria, time window and state (Active, Scheduled, Expired, Disabled). |
| `list_campaigns` | Campaigns with schedule, approval state and totals (inserted, clicks). |
| `search_users` | Directory users by name, e-mail, department or job title. |
| `preview_signature` | The signature a user would get now, or with a chosen published signature. Previews are **not** counted as insertions. |
| `get_audit_log` | The most recent portal changes, newest first. |
| `get_license_status` | License state, expiry and active users versus the limit. |

A token is created by an **Owner** and sees the whole system, so it is **not** limited to the organizations of the person who uses it. It exposes names, e-mail addresses, job titles and departments from your directory to the AI service you connect it to. Create tokens only for people and tools you trust, and read the privacy terms of the AI service you use.

## Create an access token

1. Sign in to the portal as an **Owner** and open **Connections**.
2. Enter a **name** (for example the tool and the person: *Claude Code – Ana*) and choose when the token **expires**.
3. Select **Create token**. The token (it starts with `smt_`) is shown **once**. Copy it now; only a hash is stored on the server, so it cannot be shown again.
4. The page shows ready-to-use commands for the clients below.

You can create as many tokens as you like (one per person or tool) and **revoke** any of them at any time under **Connections**; a revoked token stops working immediately. The list shows when each token was last used. Creating and revoking tokens is recorded in the audit log (the token itself never is).

## Connect a client

The MCP address is `https://<host>/mcp`, shown on the **Connections** page.

### Claude Code

```bash
claude mcp add --transport http signetmail https://<host>/mcp \
  --header "Authorization: Bearer smt_…"
```

Or put it in a project file `.mcp.json`:

```json
{
  "mcpServers": {
    "signetmail": {
      "type": "http",
      "url": "https://<host>/mcp",
      "headers": { "Authorization": "Bearer smt_…" }
    }
  }
}
```

Then run `/mcp` in Claude Code to check that `signetmail` is connected.

### claude.ai and Claude Desktop

Open **Settings → Connectors → Add custom connector**, give it a name and paste the address **with the token inside**:

```
https://<host>/mcp/smt_…
```

These clients cannot send a custom `Authorization` header, so the token is part of the address. Treat the whole address like a password and do not share it. Plans and organization settings decide who may add custom connectors; on Team and Enterprise plans an organization owner may need to allow it.

### Other clients

Any client that supports remote MCP servers over **Streamable HTTP** works. Send the token in the header `Authorization: Bearer smt_…` (preferred) or use the address `https://<host>/mcp/smt_…`. Cursor accepts the same JSON as `.mcp.json` above.

## Security

- **Hash only.** The server stores a SHA-256 hash of each token. A leaked database does not leak usable tokens.
- **Expiry and revocation.** Choose an expiry when you create a token; revoke tokens that are no longer needed or may have leaked.
- **Header preferred.** A token in the address can end up in browser history or in logs of proxies you operate. The default SignetMail setup does not log request addresses; if you add access logging to your own reverse proxy, redact `/mcp/…` paths.
- **Browser protection.** Requests that carry an `Origin` header (browsers) are refused unless the origin is your own server or listed in `SignetMail:Mcp:AllowedOrigins`. Desktop and server clients send no `Origin` and are not affected.
- **Rate limits and size limits** of the API apply; a request may be at most 256 KB.
- **Not indexed.** `/mcp` is excluded from search engines.
- **Independent of your license.** Reading is not locked when a license expires (like viewing in the portal), and tokens can always be created and revoked.

## Switching it off

Set `SignetMail:Mcp:Enabled` to `false` (environment variable `SignetMail__Mcp__Enabled=false`) and restart. `/mcp` then returns *404* and the **Connections** page offers nothing to create. Existing tokens stay in the database and work again if you switch it back on.

## Technical details

- Transport: **Streamable HTTP**, stateless. `POST /mcp` with a JSON-RPC 2.0 message returns a JSON response; notifications return `202`. `GET` and `DELETE` return `405` (the server never pushes messages and keeps no sessions).
- Protocol versions `2025-06-18`, `2025-03-26` and `2024-11-05` are accepted; the server answers with the version the client asks for.
- Methods: `initialize`, `ping`, `tools/list`, `tools/call`. Every tool is annotated `readOnlyHint: true`. Mistakes in a tool's input (an unknown user, a missing argument) come back as a tool result with `isError: true`, so the assistant can correct itself.
- Test from a shell:

```bash
curl -s https://<host>/mcp \
  -H "Authorization: Bearer smt_…" -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
```

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| `401 Unauthorized` | The token is missing, mistyped, expired or revoked. Create a new one under **Connections**. |
| `404 Not Found` on `/mcp` | Connections are switched off (`SignetMail:Mcp:Enabled`) or the server runs an older version. |
| `403 Forbidden` from a browser | The request came from a web page on another origin. Add the origin to `SignetMail:Mcp:AllowedOrigins` only if you trust it. |
| The tool says *"User … is not in the directory"* | Directory sync has not run yet or the user is outside your sync scope. See [Operations](operations.md). |
| The tool says *"No rule assigns a signature"* | No active rule matches this person. Check the rules with `list_rules` or the *Who gets which signature* page. |
| *Custom connector* is missing in claude.ai | Your plan or organization does not allow it; ask an organization owner. |
