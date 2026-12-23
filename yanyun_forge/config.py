"""Configuration loader for YanyunForge Agent Hub.

Reads OpenLux API key from environment (OPENLUX_API_KEY) or parent config.txt.
API keys are never logged or committed to Git.
"""

from __future__ import annotations

import os
import socket
from dataclasses import dataclass
from pathlib import Path


AGENT_ROOT = Path(__file__).resolve().parent.parent
WORKSPACE_ROOT = AGENT_ROOT.parent
DATA_DIR = AGENT_ROOT / "data"
RUNS_DIR = AGENT_ROOT / "runs"


def _is_port_open(host: str, port: int, timeout: float = 0.25) -> bool:
    try:
        with socket.create_connection((host, port), timeout=timeout):
            return True
    except OSError:
        return False


def _load_api_key() -> str:
    env_key = os.environ.get("OPENLUX_API_KEY", "").strip()
    if env_key:
        return env_key
    for candidate in (WORKSPACE_ROOT / "config.txt", AGENT_ROOT / "config.txt"):
        if candidate.exists():
            text = candidate.read_text(encoding="utf-8").strip()
            if text:
                return text
    return ""


@dataclass(frozen=True)
class ForgeConfig:
    api_base_url: str = "https://api.openlux.ai/v1"
    model: str = "gpt-6-luna"
    api_key: str = ""
    proxy_url: str = ""
    unity_exe: str = r"D:\Unity\Editors\6000.0.85f2\Editor\Unity.exe"
    unity_project: str = r"D:\Unity\Projects\YanyunSJTU"
    unity_bridge_url: str = "http://127.0.0.1:17890"
    hub_host: str = "127.0.0.1"
    hub_port: int = 17891
    data_dir: Path = DATA_DIR
    runs_dir: Path = RUNS_DIR

    @classmethod
    def load(cls) -> "ForgeConfig":
        proxy = os.environ.get("HTTPS_PROXY") or os.environ.get("HTTP_PROXY") or ""
        if not proxy and _is_port_open("127.0.0.1", 12450):
            proxy = "http://127.0.0.1:12450"
            os.environ.setdefault("HTTP_PROXY", proxy)
            os.environ.setdefault("HTTPS_PROXY", proxy)

        DATA_DIR.mkdir(parents=True, exist_ok=True)
        RUNS_DIR.mkdir(parents=True, exist_ok=True)

        return cls(
            api_base_url=os.environ.get("OPENLUX_BASE_URL", "https://api.openlux.ai/v1"),
            model=os.environ.get("OPENLUX_MODEL", "gpt-6-luna"),
            api_key=_load_api_key(),
            proxy_url=proxy,
            unity_exe=os.environ.get("YANYUN_UNITY_EXE", r"D:\Unity\Editors\6000.0.85f2\Editor\Unity.exe"),
            unity_project=os.environ.get("YANYUN_UNITY_PROJECT", r"D:\Unity\Projects\YanyunSJTU"),
            unity_bridge_url=os.environ.get("YANYUN_BRIDGE_URL", "http://127.0.0.1:17890"),
        )
