"""OpenLux (gpt-6-luna) OpenAI-compatible LLM client with retries, robust JSON extraction & latency tracking."""

from __future__ import annotations

import json
import re
import time
from dataclasses import dataclass
from typing import Any, Dict, List, Optional

from openai import OpenAI

from yanyun_forge.config import ForgeConfig


@dataclass
class LlmCallStats:
    model: str
    latency_sec: float
    prompt_tokens: int = 0
    completion_tokens: int = 0
    total_tokens: int = 0
    used_offline_fallback: bool = False
    error: str = ""


class OpenLuxClient:
    """Wrapper around OpenLux OpenAI-compatible API (gpt-6-luna) with retries and robust JSON extraction."""

    def __init__(self, cfg: ForgeConfig, offline: bool = False):
        self.cfg = cfg
        self.offline = offline or (not bool(cfg.api_key))
        self.history: List[LlmCallStats] = []
        self._client: Optional[OpenAI] = None
        if not self.offline:
            self._client = OpenAI(
                base_url=cfg.api_base_url,
                api_key=cfg.api_key,
                timeout=90.0,
            )

    @property
    def is_live(self) -> bool:
        return not self.offline and self._client is not None

    def chat_json(
        self,
        system_prompt: str,
        user_prompt: str,
        max_tokens: int = 3072,
        temperature: float = 0.35,
        retries: int = 2,
    ) -> tuple[Optional[Dict[str, Any]], LlmCallStats]:
        """Calls gpt-6-luna with transient-error retries and parses a JSON object from its response."""
        t0 = time.perf_counter()
        if not self.is_live:
            stats = LlmCallStats(
                model="offline-deterministic",
                latency_sec=0.0,
                used_offline_fallback=True,
                error="offline mode",
            )
            self.history.append(stats)
            return None, stats

        last_err = ""
        for attempt in range(retries + 1):
            try:
                resp = self._client.chat.completions.create(
                    model=self.cfg.model,
                    messages=[
                        {"role": "system", "content": system_prompt},
                        {"role": "user", "content": user_prompt},
                    ],
                    max_tokens=max_tokens,
                    temperature=temperature,
                )
                dt = time.perf_counter() - t0
                usage = getattr(resp, "usage", None)
                raw = (resp.choices[0].message.content or "") if resp.choices else ""
                parsed = self._extract_json(raw)
                if parsed is not None:
                    stats = LlmCallStats(
                        model=self.cfg.model,
                        latency_sec=round(dt, 3),
                        prompt_tokens=getattr(usage, "prompt_tokens", 0) or 0,
                        completion_tokens=getattr(usage, "completion_tokens", 0) or 0,
                        total_tokens=getattr(usage, "total_tokens", 0) or 0,
                    )
                    self.history.append(stats)
                    return parsed, stats

                last_err = f"JSON 解析失败（返回长度 {len(raw)}）"
                if attempt < retries:
                    time.sleep(0.8 * (attempt + 1))
                    continue
                stats = LlmCallStats(
                    model=self.cfg.model,
                    latency_sec=round(dt, 3),
                    prompt_tokens=getattr(usage, "prompt_tokens", 0) or 0,
                    completion_tokens=getattr(usage, "completion_tokens", 0) or 0,
                    total_tokens=getattr(usage, "total_tokens", 0) or 0,
                    error=last_err,
                )
                self.history.append(stats)
                return None, stats
            except Exception as exc:
                last_err = f"{type(exc).__name__}: {exc}"
                if attempt < retries:
                    time.sleep(1.0 * (attempt + 1))
                    continue
                dt = time.perf_counter() - t0
                stats = LlmCallStats(
                    model=f"{self.cfg.model}-error:{type(exc).__name__}",
                    latency_sec=round(dt, 3),
                    used_offline_fallback=True,
                    error=last_err,
                )
                self.history.append(stats)
                return None, stats

        dt = time.perf_counter() - t0
        stats = LlmCallStats(model=self.cfg.model, latency_sec=round(dt, 3), used_offline_fallback=True, error=last_err)
        self.history.append(stats)
        return None, stats

    @staticmethod
    def _extract_json(text: str) -> Optional[Dict[str, Any]]:
        text = (text or "").strip()
        if not text:
            return None

        # 1. Try fenced ```json ... ``` blocks first
        for m in re.finditer(r"```(?:json)?\s*(\{.*?\})\s*```", text, re.DOTALL):
            try:
                obj = json.loads(m.group(1))
                if isinstance(obj, dict):
                    return obj
            except json.JSONDecodeError:
                pass

        # 2. Try direct full parse
        try:
            obj = json.loads(text)
            if isinstance(obj, dict):
                return obj
        except json.JSONDecodeError:
            pass

        # 3. Robust raw_decode scan for the first valid JSON object (handles prose before/after or multiple blocks)
        decoder = json.JSONDecoder()
        idx = 0
        best_obj: Optional[Dict[str, Any]] = None
        while idx < len(text):
            brace = text.find("{", idx)
            if brace == -1:
                break
            try:
                obj, end_idx = decoder.raw_decode(text, brace)
                if isinstance(obj, dict):
                    # Prefer a dict that looks like a ReAct/Playtest payload
                    if any(k in obj for k in ("tool", "steps", "passed", "actions", "reply")):
                        return obj
                    if best_obj is None:
                        best_obj = obj
                idx = max(brace + 1, end_idx)
            except json.JSONDecodeError:
                idx = brace + 1
        return best_obj

    def total_tokens_used(self) -> int:
        return sum(s.total_tokens for s in self.history)
