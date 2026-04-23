# Security model

This package opens an HTTP server inside your running Unity Editor. That server can:

- Execute arbitrary menu items (which can do anything menu items can do — including running custom Editor scripts you have installed).
- Invoke any public OR non-public static method by reflection (which is more or less arbitrary code execution within the Editor's domain).
- Save scenes, refresh assets, enter playmode.

Treat it accordingly.

## Defaults

- **Bind address:** `localhost` only. Other machines on your LAN cannot reach it.
- **Authentication:** none. Anything running on your local machine can curl the bridge without credentials.

For solo development on your own machine, this is the right default. It matches the security model of any other localhost dev server (e.g., Vite, Next.js, Jupyter).

## When to add a bearer token

Set a token in `Edit ▸ Project Settings ▸ Editor Bridge` whenever:

- You change the bind address to anything non-loopback (`0.0.0.0`, your LAN IP, etc.).
- You're on a shared workstation where multiple users might curl the bridge.
- You want defense in depth even on localhost-only setups.

The token is required as `Authorization: Bearer <token>` header on every request. Stored per-machine in `EditorPrefs` — never in your project's source control.

## Threats this protects against

- **Local privilege boundary** — only your user account can read your `EditorPrefs`, so the token is private to you.
- **Curious LAN peers** — if you bind to `0.0.0.0` for remote dev, a token-less bridge is open season for anyone on your network. With a token, you require something they don't have.

## Threats this does NOT protect against

- **Other processes running as your user.** Any program you launch inherits your file system access; a malicious one could read your `EditorPrefs` token. The bridge is no worse than your `~/.ssh/` directory in this regard, but no better either.
- **Internet exposure.** Don't. The bearer token is a tripwire, not a real auth system. If you genuinely need to drive Unity from outside your network, put a real auth proxy in front (nginx + OAuth, Cloudflare Tunnel + Access, etc.).
- **Code execution within your Unity project.** The `/invoke` endpoint runs arbitrary static methods. If you've imported untrusted Unity packages, they may have static methods that do dangerous things. The bridge gives any token-bearing client the same power as a script you wrote yourself running in Editor mode.
- **Token leakage in CI logs.** Don't echo the token in CI output. If you must use the bridge from CI, put the token in a CI secret, not the script.

## Hardening checklist

If you're nervous, do all of these:

- [ ] Generate a random bearer token (use the Project Settings panel's "Generate random token" button).
- [ ] Bind to `localhost` (default), not `0.0.0.0`.
- [ ] Add a firewall rule denying inbound on port 7787 from anything except loopback.
- [ ] If on shared infrastructure, change the default port to something less guessable.
- [ ] Periodically rotate the token. The Project Settings panel makes this trivial.

## Reporting vulnerabilities

If you find a security issue, please open a private GitHub Security Advisory rather than a public issue, so it can be patched before disclosure.
