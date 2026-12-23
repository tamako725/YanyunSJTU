"""OpenLux (gpt-6-luna) OpenAI-compatible LLM client with token/latency tracking."""

from __future__ import annotations

import json
import re
import time
from dataclasses import dataclass, field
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


class OpenLuxClient:
    """Wrapper around OpenLux OpenAI-compatible API (gpt-6-luna) with robust JSON extraction."""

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
    ) -> tuple[Optional[Dict[str, Any]], LlmCallStats]:
        """Calls gpt-6-luna and parses a JSON object from its response."""
        t0 = time.perf_counter()
        if not self.is_live:
            stats = LlmCallStats(model="offline-deterministic", latency_sec=0.0, used_offline_fallback=True)
            self.history.append(stats)
            return None, stats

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
            stats = LlmCallStats(
                model=self.cfg.model,
                latency_sec=round(dt, 3),
                prompt_tokens=getattr(usage, "prompt_tokens", 0) or 0,
                completion_tokens=getattr(usage, "completion_tokens", 0) or 0,
                total_tokens=getattr(usage, "total_tokens", 0) or 0,
            )
            self.history.append(stats)
            raw = resp.choices[0].message.content or ""
            parsed = self._extract_json(raw)
            return parsed, stats
        except Exception as exc:
            dt = time.perf_counter() - t0
            stats = LlmCallStats(
                model=f"{self.cfg.model}-error:{type(exc).__name__}",
                latency_sec=round(dt, 3),
                used_offline_fallback=True,
            )
            self.history.append(stats)
            return None, stats

    @staticmethod
    def _extract_json(text: str) -> Optional[Dict[str, Any]]:
        text = text.strip()
        if not text:
            return None
        # Try fenced json block first
        m = re.search(r"```(?:json)?\s*(\{.*\})\s*```", text, re.DOTALL)
        candidate = m.group(1) if m else text
        try:
            obj = json.loads(candidate)
            return obj if isinstance(obj, dict) else None
        except json.JSONDecodeError:
            # Fallback: find outermost { ... }
            start = candidate.find("{")
            end = candidate.rfind("}")
            if start != -1 and end > start:
                try:
                    obj = json.loads(candidate[start : end + 1])
                    return obj if isinstance(obj, dict) else None
                except json.JSONDecodeError:
                    return None
            return None

    def total_tokens_used(self) -> int:
        return sum(s.total_tokens for s in self.history)
