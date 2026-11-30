#!/usr/bin/env python3
"""Roda a jornada Da ideia ao projeto de um projeto real pelo protocolo do motor (o mesmo que a interface usa).

Faz, nesta ordem: autoriza a pasta do projeto, guarda a chave do provedor no cofre de uma pasta de dados descartável, pede ao
modelo a especificação, a arquitetura e o backlog (cada etapa só segue se passou nas verificações; até 3 gerações por etapa, como
o "Gerar de novo"), grava os três documentos em .spock/arquitetura e imprime o plano de criação do projeto (project.scaffold).

A chave nunca passa por argumento, arquivo ou conversa: ela é pedida num prompt oculto e só existe na pasta de dados descartável
e no ambiente do motor. O gateway (endereço e modelo) só vale em build Debug do motor.

  python scripts/journey-from-idea.py --project C:/pasta/do/projeto --idea-file ideia.txt --provider anthropic
"""

from __future__ import annotations

import argparse
import getpass
import json
import os
import queue
import shutil
import subprocess
import sys
import tempfile
import threading
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
ENGINE = ROOT / "runtime/Mariliz.Runtime/bin/Debug/net10.0/Mariliz.Runtime.exe"
STAGES = ("specification", "architecture", "backlog")
MODEL_VARIABLE = {"anthropic": "MARILIZ_DEV_ANTHROPIC_MODEL", "openai": "MARILIZ_DEV_OPENAI_MODEL"}


class Engine:
    def __init__(self, env: dict[str, str], log: Path) -> None:
        self._log = log.open("w", encoding="utf-8")
        self.process = subprocess.Popen([str(ENGINE)], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=self._log,
                                        env=env, text=True, encoding="utf-8", bufsize=1)
        self._lines: queue.Queue[str | None] = queue.Queue()
        threading.Thread(target=self._pump, daemon=True).start()
        self.events: list[dict] = []
        self._seq = 0

    def _pump(self) -> None:
        assert self.process.stdout is not None
        for line in self.process.stdout:
            self._lines.put(line)
        self._lines.put(None)

    def call(self, method: str, params: dict | None = None, timeout: float = 120) -> dict:
        self._seq += 1
        request_id = f"j{self._seq}"
        assert self.process.stdin is not None
        self.process.stdin.write(json.dumps({"v": 1, "kind": "request", "id": request_id, "method": method, "params": params or {}}, ensure_ascii=False) + "\n")
        self.process.stdin.flush()
        deadline = time.monotonic() + timeout
        while True:
            try:
                line = self._lines.get(timeout=max(0.1, deadline - time.monotonic()))
            except queue.Empty:
                raise TimeoutError(f"{method}: sem resposta em {timeout:.0f} s")
            if line is None:
                raise RuntimeError(f"{method}: o motor encerrou")
            message = json.loads(line)
            if message.get("kind") == "event":
                self.events.append(message)
                continue
            if message.get("id") != request_id:
                continue
            if "error" in message:
                error = message["error"]
                raise RuntimeError(f"{method}: {error.get('code')}: {error.get('message')}")
            return message["result"]

    def close(self) -> None:
        try:
            if self.process.stdin:
                self.process.stdin.close()
            self.process.wait(timeout=10)
        except Exception:
            self.process.kill()
        self._log.close()


def find(value, key: str):
    """O primeiro valor de ``key`` em qualquer nível do resultado."""
    if isinstance(value, dict):
        if key in value:
            return value[key]
        for item in value.values():
            found = find(item, key)
            if found is not None:
                return found
    elif isinstance(value, list):
        for item in value:
            found = find(item, key)
            if found is not None:
                return found
    return None


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--project", type=Path, required=True, help="pasta do projeto (criada se não existir)")
    parser.add_argument("--idea-file", type=Path, required=True)
    parser.add_argument("--provider", choices=("anthropic", "openai"), default="anthropic")
    parser.add_argument("--gateway", help="endereço base do gateway compatível; sem ele, o provedor oficial")
    parser.add_argument("--model", help="modelo a usar no gateway (ex.: claude-opus-4-8)")
    parser.add_argument("--out", type=Path, help="pasta dos resultados por etapa (padrão: <projeto>/../<nome>-spock-journey)")
    parser.add_argument("--chat-timeout", type=int, default=300, help="prazo de cada chamada ao modelo, em segundos")
    args = parser.parse_args()

    project = args.project.resolve()
    project.mkdir(parents=True, exist_ok=True)
    out = (args.out or project.parent / f"{project.name}-spock-journey").resolve()
    out.mkdir(parents=True, exist_ok=True)
    idea = args.idea_file.read_text(encoding="utf-8").strip()
    if not ENGINE.exists():
        print(f"Motor Debug não encontrado em {ENGINE}. Rode: dotnet build runtime/Mariliz.Runtime -c Debug")
        return 2

    gateway = args.gateway or input("Endereço base do gateway (Enter para o provedor oficial): ").strip() or None
    model = args.model or (input("Modelo no gateway (Enter para o padrão do Spock): ").strip() or None)
    key = getpass.getpass(f"Chave de {args.provider} (não aparece na tela): ").strip()
    if not key:
        print("Chave vazia.")
        return 2

    data_dir = Path(tempfile.mkdtemp(prefix="spock-journey-data-"))
    env = {**os.environ, "MARILIZ_DATA_DIR": str(data_dir), "MARILIZ_MODEL_CHAT_TIMEOUT_SECONDS": str(args.chat_timeout)}
    if gateway:
        env["MARILIZ_DEV_MODEL_GATEWAY"] = gateway
    if model:
        env[MODEL_VARIABLE[args.provider]] = model
    engine = Engine(env, out / "motor-stderr.log")
    try:
        engine.call("engine.hello", {"protocol": [1], "hostVersion": "journey-script"})
        authorized = engine.call("workspace.authorize", {"path": str(project)})
        project_id = find(authorized, "projectId")
        print(f"Projeto autorizado: {project_id}")

        saved = engine.call("model.save", {"provider": args.provider, "key": key}, timeout=90)
        del key
        status = next((p for p in saved.get("providers", []) if p.get("id") == args.provider), {})
        print(f"Chave guardada: status={status.get('status')} modelo={status.get('model')} erro={status.get('lastError')}")
        engine.call("model.default", {"provider": args.provider})

        artifacts: dict = {"idea": idea}
        report = []
        for stage in STAGES:
            draft = None
            approved = out / f"{stage}.approved.json"
            if approved.exists():
                artifacts[stage] = json.loads(approved.read_text(encoding="utf-8"))
                print(f"[{stage}] aprovada numa rodada anterior; reaproveitada")
                continue
            for generation in range(1, 6):
                started = time.monotonic()
                try:
                    draft = engine.call("idea.draft", {"projectId": project_id, "stage": stage, **artifacts}, timeout=args.chat_timeout * 3 + 60)
                except RuntimeError as error:
                    # O gateway derruba chamadas longas (502) ou demora; a mesma etapa roda de novo.
                    print(f"[{stage}] geração {generation}: {error}")
                    draft = None
                    continue
                elapsed = time.monotonic() - started
                failed = [c for c in draft["checks"] if not c["passed"]]
                print(f"[{stage}] geração {generation}: {'passou' if draft['valid'] else 'recusada'} em {elapsed:.0f} s "
                      f"(tentativas do motor {draft['attempts']}, tokens {draft['inputTokens']}+{draft['outputTokens']})")
                for check in failed:
                    print(f"    - {check['label']} {('(' + check['detail'] + ')') if check.get('detail') else ''}")
                (out / f"{stage}.g{generation}.json").write_text(json.dumps(draft, ensure_ascii=False, indent=2), encoding="utf-8")
                report.append({"stage": stage, "generation": generation, "valid": draft["valid"], "seconds": round(elapsed), "failed": [c["id"] for c in failed]})
                if draft["valid"]:
                    break
            if not draft or not draft["valid"]:
                print(f"A etapa {stage} não passou em 5 gerações; parando.")
                return 1
            artifacts[stage] = draft["artifact"]
            approved.write_text(json.dumps(draft["artifact"], ensure_ascii=False, indent=2), encoding="utf-8")

        plan = engine.call("idea.plan", {"projectId": project_id, **artifacts})
        print("Plano de gravação:", ", ".join(change["path"] for change in plan["changes"]))
        run = engine.call("idea.save", {"projectId": project_id, "planId": plan["planId"], **artifacts})
        docs = project / ".spock/arquitetura"
        for _ in range(120):
            if docs.exists() and len(list(docs.glob("*.md"))) >= 3:
                break
            time.sleep(0.5)
        print(f"Documentos em {docs}: {sorted(path.name for path in docs.glob('*.md'))} (run {run.get('runId')})")

        scaffold = engine.call("project.scaffold", {"projectId": project_id})
        (out / "scaffold.json").write_text(json.dumps(scaffold, ensure_ascii=False, indent=2), encoding="utf-8")
        plan_body = scaffold["scaffold"]["plan"]
        print(f"Criação do projeto: suportada={plan_body['supported']} problemas={plan_body['problems']}")
        for step in plan_body["steps"]:
            print(f"  {step['id']} [{step['part']}] {step['title']}")
        (out / "relatorio.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
        print(f"\nResultados em {out}")
        return 0
    finally:
        engine.close()
        shutil.rmtree(data_dir, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
