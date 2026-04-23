# cla-unity

> HTTP bridge that lets external tools — AI agents, scripts, CI — drive the running Unity Editor.

```
External tool                 Unity Editor
┌────────────┐    HTTP      ┌──────────────────┐
│  Claude    │ ────────────▶│  EditorBridge    │
│  Cursor    │  localhost   │  HttpListener    │
│  curl      │ ◀────── JSON │  (port 7787)     │
│  ...       │              │                  │
└────────────┘              └──────────────────┘
```

When the Editor is open with this package installed, you can curl menu commands, invoke static methods, read the Console, save scenes, enter playmode — without clicking through the UI.

## Why

AI coding agents (Claude Code, Cursor, Cline, Continue, etc.) can read and write files in your Unity project, but they can't *do* anything inside the Editor itself. They can write a script, but not press the menu item that uses it. They can edit `manifest.json`, but not refresh the asset database. They can scaffold a scene file, but not load it.

This package closes that gap. The Editor exposes an HTTP API on localhost; agents and scripts call it.

Works with anything that speaks HTTP — Claude Code via shell tool, Cursor via MCP wrapper, Python scripts, Node tools, your CI runner, your dog with a TCP socket.

## Install

Add to your Unity project's `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.cla-unity": "https://github.com/wmolyneaux/cla-unity.git"
  }
}
```

Restart the Editor. The Console will print:

```
[EditorBridge] Listening on http://localhost:7787/ (PID xxxxx)
```

You're live.

## Try it

In any terminal:

```bash
curl http://localhost:7787/status
# {"ok":true,"data":{"ready":true,"unityVersion":"6000.0.x",...}}

curl -X POST http://localhost:7787/refresh
# {"ok":true,"data":{"refreshed":true}}

curl -X POST http://localhost:7787/menu \
     -H "Content-Type: application/json" \
     -d '{"path":"Window/General/Console"}'
# {"ok":true,"data":{"menu":"Window/General/Console","executed":true}}
```

## Endpoints

| Method | Path | Body | What it does |
|---|---|---|---|
| `GET`  | `/status` | — | Editor readiness, version, isCompiling/isPlaying/isUpdating, PID. |
| `POST` | `/menu` | `{path: "Menu/Item/Path"}` | Invokes the menu item via `EditorApplication.ExecuteMenuItem`. |
| `POST` | `/invoke` | `{type: "Namespace.Class", method: "StaticMethod"}` | Calls a static method by reflection. Returns `result?.ToString()` or `"void"`. |
| `GET`  | `/console?limit=N` | — | Returns the last N Console messages (default 50, max 500). Each entry: `{type, message}`. |
| `POST` | `/refresh` | — | `AssetDatabase.Refresh()`. |
| `POST` | `/save-all` | — | `EditorSceneManager.SaveOpenScenes()` + `AssetDatabase.SaveAssets()`. |
| `GET`  | `/scene` | — | Active scene info: `{name, path, isDirty, rootCount}`. |
| `POST` | `/play` | — | `EditorApplication.EnterPlaymode()`. |
| `POST` | `/stop` | — | `EditorApplication.ExitPlaymode()`. |

All responses: `{ok: bool, data?: ...}` on success, `{ok: false, error: string}` on failure.

## Configure

`Edit ▸ Project Settings ▸ Editor Bridge`:

- **Port** — default `7787`. Restart Editor for changes to take effect.
- **Bind address** — default `localhost`. Set to `0.0.0.0` to expose on LAN (set a token first; see security below).
- **Bearer token** — empty by default (fine for localhost-only). Required when binding non-localhost. Click "Generate random token" for a UUID.

Settings stored per-machine in `EditorPrefs`, never in your project's source control.

## Security

**Default: localhost-only, no auth.** Safe for solo development on your own machine.

**LAN exposure:** if you change Bind address to `0.0.0.0` or another non-loopback address, **always set a bearer token first**. Without one, anyone on your network can drive your Editor — that includes triggering builds, executing arbitrary static methods, entering playmode. Treat as `ssh` access to your machine.

**Internet exposure:** don't. Wrap with a real auth proxy (nginx + OAuth, Cloudflare Tunnel + Access policy) before exposing publicly. The bearer token is a tripwire, not a security boundary.

See `docs/security.md` for the full threat model.

## Use with Claude Code

Claude Code can drive the Editor via its `Bash` tool:

```
You: scaffold a new scene called MainMenu and save it
Claude:
  curl -X POST http://localhost:7787/menu \
       -d '{"path":"File/New Scene"}'
  curl -X POST http://localhost:7787/save-all
  curl http://localhost:7787/scene
  → "MainMenu" saved at Assets/Scenes/MainMenu.unity ✓
```

For a richer experience (auto-discovery, typed tool definitions), use the MCP wrapper at `examples/nodejs/` — exposes the bridge as Model Context Protocol tools that Claude / Cursor / Cline / Continue all natively understand.

## Use with Cursor / Continue / Cline

Same pattern as Claude Code — these editors all support shell execution and most support MCP. Either curl directly or install the MCP wrapper.

## Use from Python

```python
import requests

r = requests.get("http://localhost:7787/status")
print(r.json())

requests.post("http://localhost:7787/menu",
              json={"path": "File/Save"})
```

See `examples/python/client.py` for a typed wrapper.

## Use from CI

Headless CI scenarios: spin up Unity in batch mode, the bridge starts inside the batch-mode editor, your CI orchestrator (GitHub Actions, GitLab CI, Jenkins) curls the endpoints to drive the build. Cleaner than chaining `-executeMethod` flags for multi-step workflows.

## Lifecycle notes

- **Bridge starts** on assembly load via `[InitializeOnLoad]`.
- **Bridge stops** on assembly reload + on Editor quit.
- **During recompile** (you save a `.cs` file), the bridge briefly tears down and restarts. Clients should poll `/status` and retry on connection refused.
- **30-second main-thread timeout** on every request — protects against deadlock if the Editor is mid-import or mid-playmode-transition.

## Troubleshooting

| Symptom | Likely cause | Fix |
|---|---|---|
| `Failed to start HTTP listener` in Console | Another Unity instance owns port 7787 | Change port under Project Settings ▸ Editor Bridge |
| Curl returns connection refused | Editor closed, or recompiling | Wait + retry; poll `/status` |
| 401 Unauthorized | Bearer token configured but not sent | `-H "Authorization: Bearer <token>"` |
| Endpoint hangs ~30s then 500 | Editor is busy (compiling, playmode transition, asset import) | Wait for `/status` to report `ready: true` |
| Menu command returns `executed: false` | Menu path doesn't exist or is currently disabled | Check exact menu path; capitalization matters |

## Contributing

Issues and PRs welcome. No CLA. Stay backwards-compatible on the HTTP API after 1.0.0; new endpoints are fine, breaking existing ones is not.

## License

MIT. See [LICENSE](./LICENSE).
