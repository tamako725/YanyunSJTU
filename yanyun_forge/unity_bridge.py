"""Dual-transport Unity Engine Bridge: Live HTTP JSON-RPC (:17890) + Headless -batchmode CLI."""

from __future__ import annotations

import json
import subprocess
import tempfile
from pathlib import Path
from typing import Any, Dict, Optional

import requests

from yanyun_forge.config import ForgeConfig


class UnityBridgeClient:
    """Connects Python YanyunForge Agent Hub to Unity 6 C# tools."""

    def __init__(self, cfg: ForgeConfig):
        self.cfg = cfg

    def is_live_editor_available(self) -> bool:
        try:
            r = requests.get(f"{self.cfg.unity_bridge_url}/health", timeout=0.6)
            return r.status_code == 200 and r.json().get("ok", False)
        except Exception:
            return False

    def fetch_live_viewport_jpg(self, view: str = "isometric", width: int = 960, height: int = 540) -> Optional[bytes]:
        try:
            r = requests.get(
                f"{self.cfg.unity_bridge_url}/viewport.jpg",
                params={"view": view, "w": width, "h": height},
                timeout=6.0,
            )
            if r.status_code == 200 and r.headers.get("content-type", "").startswith("image/"):
                return r.content
        except Exception:
            pass
        return None

    def call_tool(
        self,
        tool_name: str,
        payload: Optional[Any] = None,
        save_scene: bool = False,
        prefer_live: bool = True,
    ) -> Dict[str, Any]:
        payload_str = (
            payload if isinstance(payload, str) else (json.dumps(payload, ensure_ascii=False) if payload is not None else "")
        )

        if prefer_live and self.is_live_editor_available():
            if tool_name == "tools.list":
                r = requests.get(f"{self.cfg.unity_bridge_url}/tools/list", timeout=15)
                return r.json()
            r = requests.post(
                f"{self.cfg.unity_bridge_url}/tools/call",
                json={"tool": tool_name, "payload": payload_str},
                timeout=30,
            )
            return r.json()

        return self.call_tool_batchmode(tool_name, payload_str, save_scene=save_scene)

    def call_tool_batchmode(
        self,
        tool_name: str,
        payload_str: str = "",
        save_scene: bool = False,
        timeout_sec: int = 180,
    ) -> Dict[str, Any]:
        base_tmp = Path(r"D:\Unity\Temp\yanyun_forge")
        base_tmp.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(prefix="job_", dir=str(base_tmp)) as tmpdir:
            tmp = Path(tmpdir)
            in_path = tmp / "input.json"
            out_path = tmp / "output.json"
            log_path = tmp / "unity_batch.log"

            if payload_str:
                in_path.write_text(payload_str, encoding="utf-8")

            cmd = [
                self.cfg.unity_exe,
                "-batchmode",
                "-nographics",
                "-quit",
                "-projectPath",
                self.cfg.unity_project,
                "-executeMethod",
                "YanyunSJTU.Editor.Forge.ForgeBatchEntry.ExecuteToolFromArgs",
                "-forgeTool",
                tool_name,
                "-forgeOutput",
                str(out_path),
                "-logFile",
                str(log_path),
            ]
            if payload_str:
                cmd.extend(["-forgeInput", str(in_path)])
            if save_scene:
                cmd.append("-forgeSaveScene")

            proc = subprocess.run(cmd, capture_output=True, text=True, timeout=timeout_sec)
            if out_path.exists():
                try:
                    return json.loads(out_path.read_text(encoding="utf-8-sig"))
                except json.JSONDecodeError as exc:
                    return {"ok": False, "error": f"Invalid output JSON: {exc}", "exitCode": proc.returncode}
            return {
                "ok": False,
                "error": f"Unity batchmode did not write output (exitCode={proc.returncode})",
                "exitCode": proc.returncode,
            }

    def run_fault_self_heal_cycle_batchmode(self, timeout_sec: int = 180) -> Dict[str, Any]:
        base_tmp = Path(r"D:\Unity\Temp\yanyun_forge")
        base_tmp.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(prefix="fault_", dir=str(base_tmp)) as tmpdir:
            tmp = Path(tmpdir)
            out_path = tmp / "fault_cycle.json"
            log_path = tmp / "unity_fault.log"

            cmd = [
                self.cfg.unity_exe,
                "-batchmode",
                "-nographics",
                "-quit",
                "-projectPath",
                self.cfg.unity_project,
                "-executeMethod",
                "YanyunSJTU.Editor.Forge.ForgeBatchEntry.RunFaultSelfHealCycleFromArgs",
                "-forgeOutput",
                str(out_path),
                "-logFile",
                str(log_path),
            ]
            proc = subprocess.run(cmd, capture_output=True, text=True, timeout=timeout_sec)
            if out_path.exists():
                return json.loads(out_path.read_text(encoding="utf-8-sig"))
            return {"ok": False, "error": f"Fault cycle failed (exitCode={proc.returncode})"}
