# Node MCP wrapper (stub)

This folder is reserved for a Model Context Protocol (MCP) server wrapper that exposes the bridge's HTTP endpoints as native MCP tools — so Claude Desktop / Cursor / Cline / Continue can drive the Unity Editor without curl plumbing.

Status: stub for now. Initial v0.2.0 release will include:

- `index.js` — MCP server using `@modelcontextprotocol/sdk`
- Tools registered:
  - `unity_status`
  - `unity_menu`
  - `unity_invoke`
  - `unity_console`
  - `unity_refresh`
  - `unity_save_all`
  - `unity_scene`
  - `unity_play` / `unity_stop`
- `claude_desktop_config.json.example` — drop-in config snippet for Claude Desktop's `mcpServers` map
- `cursor_mcp_config.json.example` — Cursor equivalent

PRs welcome if you want to ship this earlier.
