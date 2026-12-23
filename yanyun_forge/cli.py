"""CLI entrypoint for YanyunForge Agent Hub."""

from __future__ import annotations

import argparse
import json
from dataclasses import asdict

import uvicorn

from yanyun_forge.agents.orchestrator import YanyunForgeOrchestrator


def main() -> None:
    parser = argparse.ArgumentParser(prog="yanyun-forge", description="YanyunForge Self-Evolving Client Tooling Hub")
    sub = parser.add_subparsers(dest="cmd", required=True)

    sub.add_parser("status", help="Show hub status, model config, memory & skill counts")

    p_pcg = sub.add_parser("pcg", help="Generate a playable chapter recipe from natural language")
    p_pcg.add_argument("--prompt", required=True)
    p_pcg.add_argument("--chapter-id", default="ch_cli_01")
    p_pcg.add_argument("--apply-unity", action="store_true")
    p_pcg.add_argument("--save-scene", action="store_true")
    p_pcg.add_argument("--offline", action="store_true")

    p_qa = sub.add_parser("qa", help="Run Self-Evolving QA Agent episode")
    p_qa.add_argument("--policy", choices=["fixed_patrol", "random_explore", "self_evolving"], default="self_evolving")
    p_qa.add_argument("--steps", type=int, default=24)

    sub.add_parser("unity-validate", help="Run Unity plugin validation via Bridge or Batchmode")
    sub.add_parser("unity-fault-heal", help="Run real Unity 5-Fault Injection -> Validate -> AutoFix -> Re-Validate cycle")

    p_srv = sub.add_parser("serve", help="Start FastAPI Agent Hub dashboard on 127.0.0.1:17891")
    p_srv.add_argument("--port", type=int, default=17891)

    args = parser.parse_args()

    if args.cmd == "serve":
        uvicorn.run("yanyun_forge.server:app", host="127.0.0.1", port=args.port, reload=False)
        return

    hub = YanyunForgeOrchestrator(offline=getattr(args, "offline", False))

    if args.cmd == "status":
        print(json.dumps(hub.status_snapshot(), ensure_ascii=False, indent=2))
    elif args.cmd == "pcg":
        rep = hub.generate_chapter(
            args.prompt,
            chapter_id=args.chapter_id,
            apply_to_unity=args.apply_unity,
            save_scene=args.save_scene,
        )
        print(json.dumps(asdict(rep), ensure_ascii=False, indent=2))
    elif args.cmd == "qa":
        rep = hub.qa_agent.run_episode(policy_name=args.policy, steps_budget=args.steps)
        print(json.dumps(asdict(rep), ensure_ascii=False, indent=2))
    elif args.cmd == "unity-validate":
        print(json.dumps(hub.unity.call_tool("scene.validate"), ensure_ascii=False, indent=2))
    elif args.cmd == "unity-fault-heal":
        print(json.dumps(hub.qa_agent.verify_real_unity_self_heal(), ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
