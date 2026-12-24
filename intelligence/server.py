#!/usr/bin/env python3
"""Não lê o projeto nem grava nele; as chamadas de modelo passam pelo proxy do runtime, e o runtime .NET é quem autoriza,
aplica e publica eventos.
"""

from __future__ import annotations

import argparse
import hmac
import json
import os
import re
import sys
import traceback
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

# Telemetria de terceiros desligada antes de qualquer import do LangChain.
os.environ["LANGSMITH_TRACING"] = "false"
os.environ["LANGCHAIN_TRACING_V2"] = "false"
os.environ["LANGSMITH_OTEL_ENABLED"] = "false"

_HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, _HERE)
_PACKAGES = os.path.join(_HERE, "packages")
if os.path.isdir(_PACKAGES):
    sys.path.insert(0, _PACKAGES)

from contracts.messages import ContractError, parse_preview, parse_search, parse_surface, parse_sync  # noqa: E402
from infrastructure.parent_watch import watch_parent  # noqa: E402
from knowledge.index import KnowledgeError, manifest  # noqa: E402
from knowledge.lookup import lookup  # noqa: E402
from knowledge.refresh import refresh  # noqa: E402
from knowledge.surface import scan as scan_surface  # noqa: E402
from workflows.engineering.graph import run_cancel, run_resume, run_start  # noqa: E402
from workflows.engineering.preview import preview  # noqa: E402
from workflows.impact.graph import run_impact  # noqa: E402
from workflows.investigation.graph import run_investigation  # noqa: E402
from workflows.parity.match import run_parity_match  # noqa: E402
from workflows.parity.run import run_parity  # noqa: E402
from workflows.parity.state import run_parity_state  # noqa: E402

# O maior pedido é a sincronização do índice de um projeto grande: a lista inteira das fontes (até 10.000 arquivos, mais os documentos
# que o motor monta) e até 1,5 milhão de caracteres de texto. O motor escreve \uXXXX para o que não é ASCII e para aspas e os sinais
# < > & ' +, então o texto chega a 6 bytes por caractere (9 MB), e a lista, com caminhos longos, a uns 350 bytes por fonte (3,7 MB).
MAX_BODY = 16_000_000
_ACTION_ROUTE = re.compile(r"^/v1/workflows/[^/]+/(resume|cancel)$")


def _log_failure(where: str, error: BaseException) -> None:
    """Só o tipo e as linhas do código, nunca a mensagem: ela pode ter caminhos e conteúdo do projeto."""
    frames = "".join(traceback.format_tb(error.__traceback__))
    print(f"[ai] falha em {where}: {type(error).__name__}\n{frames}", file=sys.stderr, flush=True)


def main() -> None:
    parser = argparse.ArgumentParser(description="Servidor local da inteligência do Mariliz")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, required=True)
    parser.add_argument(
        "--parent-pid",
        type=int,
        default=0,
        help="Processo do motor: o servidor termina quando ele deixa de existir. Sem o argumento, nada é vigiado.",
    )
    args = parser.parse_args()
    token = os.environ.get("MARILIZ_AI_TOKEN", "")
    if args.host != "127.0.0.1":
        raise SystemExit("O runtime só escuta em 127.0.0.1.")
    if not token:
        raise SystemExit("Token de sessão ausente.")

    handler = make_handler(token)
    server = ThreadingHTTPServer((args.host, args.port), handler)
    if args.parent_pid > 0:
        # Saída imediata, sem esperar as conexões: o checkpoint grava só a pausa e o fim (durability="exit"), então uma pausa
        # já gravada sobrevive e uma execução em andamento termina junto, sem retomada.
        watch_parent(args.parent_pid, lambda: os._exit(0))
    server.serve_forever()


def make_handler(token: str):
    expected = "Bearer " + token

    class Handler(BaseHTTPRequestHandler):
        protocol_version = "HTTP/1.1"

        def log_message(self, _format: str, *_args) -> None:
            return

        def do_GET(self) -> None:  # noqa: N802
            if not self._authorized(expected):
                return
            if self.path.split("?", 1)[0] != "/health":
                self._send(404, {"error": "not_found"})
                return
            self._send(200, {"schema": "ai.health.v1", "status": "ok"})

        def do_POST(self) -> None:  # noqa: N802
            if not self._authorized(expected):
                return
            payload = self._read_json()
            if payload is None:
                return
            path = self.path.split("?", 1)[0]
            try:
                if path == "/v1/knowledge/manifest":
                    try:
                        files = manifest(_text(payload.get("indexRoot")), _text(payload.get("projectId")))
                    except KnowledgeError:
                        files = []
                    self._send(200, {"files": files})
                    return
                if path == "/v1/knowledge/search":
                    try:
                        self._send(200, lookup(parse_search(payload)))
                    except ContractError:
                        self._send(400, {"error": "invalid_request"})
                    except KnowledgeError:
                        self._send(503, {"error": "knowledge_unavailable"})
                    return
                if path == "/v1/knowledge/sync":
                    try:
                        self._send(200, refresh(parse_sync(payload)))
                    except ContractError:
                        self._send(400, {"error": "invalid_request"})
                    except KnowledgeError:
                        self._send(503, {"error": "knowledge_unavailable"})
                    return
                if path == "/v1/knowledge/surface":
                    try:
                        self._send(200, scan_surface(parse_surface(payload).sources))
                    except ContractError:
                        self._send(400, {"error": "invalid_request"})
                    return
                if path == "/v1/context/preview":
                    try:
                        self._send(200, preview(parse_preview(payload)))
                    except ContractError:
                        self._send(400, {"error": "invalid_request"})
                    except KnowledgeError:
                        self._send(503, {"error": "knowledge_unavailable"})
                    return
                if path == "/v1/workflows":
                    self._stream(run_start(payload))
                    return
                if path == "/v1/investigations":
                    self._stream(run_investigation(payload))
                    return
                if path == "/v1/impact-analyses":
                    self._stream(run_impact(payload))
                    return
                if path == "/v1/parity-spaces":
                    self._stream(run_parity(payload))
                    return
                if path == "/v1/parity-matches":
                    self._stream(run_parity_match(payload))
                    return
                if path == "/v1/parity-states":
                    self._stream(run_parity_state(payload))
                    return
                action = _ACTION_ROUTE.match(path)
                if action and action.group(1) == "resume":
                    self._stream(run_resume(payload))
                    return
                if action:
                    run_cancel(_text(payload.get("runId")), _text(payload.get("projectId")), _text(payload.get("executionRoot")))
                    self._send(200, {"schema": "workflow.ack.v1", "status": "cancelled"})
                    return
            except Exception as error:
                _log_failure(path, error)
                self._send(500, {"error": "workflow_failed"})
                return
            self._send(404, {"error": "not_found"})

        def _authorized(self, expected_header: str) -> bool:
            header = self.headers.get("Authorization", "")
            if len(header) != len(expected_header) or not hmac.compare_digest(header, expected_header):
                self._discard_body()
                self._send(401, {"error": "unauthorized"})
                return False
            return True

        def _discard_body(self) -> None:
            """Fechar o socket com o corpo ainda por ler faz o Windows mandar RST, e o cliente perde a resposta de recusa."""
            try:
                length = int(self.headers.get("Content-Length", "0"))
            except ValueError:
                return
            if 0 < length <= MAX_BODY:
                self.rfile.read(length)

        def _read_json(self) -> dict | None:
            raw_length = self.headers.get("Content-Length", "0")
            try:
                length = int(raw_length)
            except ValueError:
                self._send(400, {"error": "invalid_body"})
                return None
            if length < 0 or length > MAX_BODY:
                self._send(413, {"error": "payload_too_large"})
                return None
            raw = self.rfile.read(length) if length else b"{}"
            try:
                payload = json.loads(raw.decode("utf-8"))
            except UnicodeDecodeError, json.JSONDecodeError:
                self._send(400, {"error": "invalid_body"})
                return None
            if not isinstance(payload, dict):
                self._send(400, {"error": "invalid_body"})
                return None
            return payload

        def _stream(self, lines) -> None:
            """Cada mensagem sai num pedaço próprio. Se o motor fechar a conexão, o grafo para no próximo evento."""
            self.send_response(200)
            self.send_header("Content-Type", "application/x-ndjson; charset=utf-8")
            self.send_header("Transfer-Encoding", "chunked")
            self.send_header("Connection", "close")
            self.end_headers()
            try:
                for message in lines:
                    body = (json.dumps(message, separators=(",", ":"), ensure_ascii=False) + "\n").encode("utf-8")
                    self.wfile.write(f"{len(body):X}\r\n".encode("ascii") + body + b"\r\n")
                    self.wfile.flush()
                self.wfile.write(b"0\r\n\r\n")
                self.wfile.flush()
            except BrokenPipeError, ConnectionResetError, ConnectionAbortedError:
                lines.close()
            except Exception as error:
                # Sem o ai.ack.v4 no fim, o motor trata a resposta como fora do contrato.
                _log_failure("stream", error)
                lines.close()
                try:
                    self.wfile.write(b"0\r\n\r\n")
                except OSError:
                    pass
            self.close_connection = True

        def _send(self, status: int, payload: dict) -> None:
            body = json.dumps(payload, separators=(",", ":")).encode("utf-8")
            self.send_response(status)
            self.send_header("Content-Type", "application/json; charset=utf-8")
            self.send_header("Content-Length", str(len(body)))
            self.send_header("Connection", "close")
            self.end_headers()
            self.wfile.write(body)

    return Handler


def _text(value: object) -> str:
    return value if isinstance(value, str) else ""


if __name__ == "__main__":
    main()
