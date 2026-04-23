# Changelog

All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

After 1.0.0: HTTP API contract is stable. New endpoints additive; existing ones never change shape or status semantics.

## [Unreleased]

## [0.1.0] — initial release

### Added
- First public release of cla-unity.
- HTTP bridge on `http://localhost:7787` exposing 9 endpoints:
  `/status`, `/menu`, `/invoke`, `/console`, `/refresh`, `/save-all`, `/scene`, `/play`, `/stop`.
- Project Settings panel (`Edit ▸ Project Settings ▸ Editor Bridge`) for port, bind address, bearer token.
- Optional bearer-token authentication (default off for localhost-only setups).
- Auto-start on `[InitializeOnLoad]`; clean teardown on assembly reload + Editor quit.
- Main-thread marshalling with 30 s safety timeout.
- 500-entry rolling Console capture across all log types.
- Examples: curl recipes, Python client, Node MCP wrapper stub.
