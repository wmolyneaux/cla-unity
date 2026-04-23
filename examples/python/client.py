"""
Minimal Python client for cla-unity.

Install:
    pip install requests

Usage:
    from client import EditorBridge

    bridge = EditorBridge()  # defaults to localhost:7787, no token
    bridge.wait_until_ready()
    bridge.menu("File/Save")
    bridge.refresh()
    print(bridge.console(limit=20))
"""

from __future__ import annotations

import time
from dataclasses import dataclass

import requests


@dataclass
class EditorBridge:
    host: str = "localhost"
    port: int = 7787
    token: str | None = None
    timeout_s: float = 30.0

    @property
    def base_url(self) -> str:
        return f"http://{self.host}:{self.port}"

    @property
    def headers(self) -> dict[str, str]:
        h = {"Content-Type": "application/json"}
        if self.token:
            h["Authorization"] = f"Bearer {self.token}"
        return h

    def status(self) -> dict:
        return requests.get(f"{self.base_url}/status",
                            headers=self.headers,
                            timeout=self.timeout_s).json()

    def wait_until_ready(self, max_wait_s: float = 60.0, poll_interval_s: float = 1.0) -> None:
        deadline = time.monotonic() + max_wait_s
        while time.monotonic() < deadline:
            try:
                if self.status().get("data", {}).get("ready"):
                    return
            except requests.RequestException:
                pass
            time.sleep(poll_interval_s)
        raise TimeoutError(f"Editor not ready within {max_wait_s}s")

    def menu(self, path: str) -> dict:
        return requests.post(f"{self.base_url}/menu",
                             headers=self.headers,
                             json={"path": path},
                             timeout=self.timeout_s).json()

    def invoke(self, type_name: str, method_name: str) -> dict:
        return requests.post(f"{self.base_url}/invoke",
                             headers=self.headers,
                             json={"type": type_name, "method": method_name},
                             timeout=self.timeout_s).json()

    def console(self, limit: int = 50) -> list[dict]:
        r = requests.get(f"{self.base_url}/console",
                         headers=self.headers,
                         params={"limit": limit},
                         timeout=self.timeout_s).json()
        return r.get("entries", [])

    def refresh(self) -> dict:
        return requests.post(f"{self.base_url}/refresh",
                             headers=self.headers,
                             timeout=self.timeout_s).json()

    def save_all(self) -> dict:
        return requests.post(f"{self.base_url}/save-all",
                             headers=self.headers,
                             timeout=self.timeout_s).json()

    def scene(self) -> dict:
        return requests.get(f"{self.base_url}/scene",
                            headers=self.headers,
                            timeout=self.timeout_s).json()

    def play(self) -> dict:
        return requests.post(f"{self.base_url}/play",
                             headers=self.headers,
                             timeout=self.timeout_s).json()

    def stop(self) -> dict:
        return requests.post(f"{self.base_url}/stop",
                             headers=self.headers,
                             timeout=self.timeout_s).json()


if __name__ == "__main__":
    bridge = EditorBridge()
    print("status:", bridge.status())
    print("scene:", bridge.scene())
