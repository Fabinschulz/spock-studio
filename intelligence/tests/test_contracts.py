import json
import socket
import unittest
from pathlib import Path

import _paths  # noqa: F401
from support_files import TemporaryDirectory

from contracts import engineering, investigation, messages
from workflows.engineering import graph

CONTRACTS = Path(__file__).resolve().parents[2] / "contracts"
SCHEMAS = CONTRACTS / "schemas" / "intelligence"
FIXTURES = CONTRACTS / "fixtures" / "intelligence"


def _payload(root: str, **input_fields) -> dict:
    return {
        "schema": "ai.workflow.start.v2",
        "workflowId": graph.WORKFLOW_ID,
        "workflowVersion": graph.WORKFLOW_VERSION,
        "runId": "run-dddddddddddd",
        "projectId": "p-dddddddddddd",
        "executionId": "ex-dddddddddddd",
        "input": {"goal": "descrever o módulo", **input_fields},
        "context": {"available": True, "stacks": ["dotnet", "typescript"], "knowledgeRoot": root, "executionRoot": root,
                    "sources": [{"path": "docs/modulo.md", "hash": "a" * 64, "text": "Descrever o módulo de faturamento recorrente."}]},
        "limits": {"maxIterations": 8, "maxMilliseconds": 10000, "maxTokens": 0, "maxCostUsd": 0},
        "policy": {"allowedActions": [], "modelAllowed": False},
    }


def _schema(name: str) -> dict:
    return json.loads((SCHEMAS / f"{name}.schema.json").read_text(encoding="utf-8"))


class ContractTests(unittest.TestCase):
    """A validação completa por JSON Schema roda nos testes do motor; aqui fica o que a stdlib confere."""

    def test_schemas_da_fronteira_se_identificam_pelo_nome_do_arquivo(self) -> None:
        for path in SCHEMAS.glob("*.schema.json"):
            schema = json.loads(path.read_text(encoding="utf-8"))
            self.assertEqual(schema["$id"], f"https://mariliz.dev/schemas/intelligence/{path.name}", path.name)

    def test_teto_de_tokens_do_runtime_e_o_maximo_do_schema(self) -> None:
        for schema, ceiling in (("ai.workflow.start.v2", messages.MAX_TOKENS), ("ai.investigation.start.v3", investigation.MAX_TOKENS)):
            body = _schema(schema)
            limits = body["properties"]["limits"]
            if "$ref" in limits:
                limits = body["$defs"][limits["$ref"].rsplit("/", 1)[-1]]
            self.assertEqual(limits["properties"]["maxTokens"]["maximum"], ceiling, schema)

    def test_operacoes_do_grafo_sao_as_do_schema_da_busca(self) -> None:
        ops = _schema("ai.knowledge.search.v1")["properties"]["graph"]["properties"]["op"]["enum"]
        self.assertEqual(sorted(messages.GRAPH_OPS), sorted(ops))

    def test_toda_fixture_aponta_para_um_schema_existente(self) -> None:
        names = {path.name[: -len(".schema.json")] for path in SCHEMAS.glob("*.schema.json")}
        for kind in ("valid", "invalid"):
            for path in (FIXTURES / kind).glob("*.json"):
                self.assertIn(path.stem.split("--", 1)[0], names, path.name)

    def test_fixtures_validas_declaram_o_proprio_schema(self) -> None:
        for path in (FIXTURES / "valid").glob("*.json"):
            body = json.loads(path.read_text(encoding="utf-8"))
            self.assertEqual(body["schema"], path.stem.split("--", 1)[0], path.name)

    def test_saida_do_grafo_usa_so_campos_dos_schemas(self) -> None:
        with TemporaryDirectory() as tmp:
            messages = list(graph.run_start(_payload(tmp, impact=True, requiresApproval=True)))
            paused = messages[-1]
            resumed = list(graph.run_resume({
                "schema": "ai.workflow.resume.v2", "runId": paused["runId"], "executionId": paused["executionId"],
                "projectId": paused["projectId"], "interruptId": paused["approval"]["interruptId"],
                "decision": {"approvalId": "apr-dddddddddddd", "approved": True, "actionIds": []},
                "context": {"executionRoot": tmp},
            }))
        ack_schema = _schema("ai.ack.v4")
        event_schema = _schema("ai.event.v1")
        for ack in (paused, resumed[-1]):
            self.assertTrue(set(ack_schema["required"]) <= set(ack), ack["status"])
            self.assertTrue(set(ack) <= set(ack_schema["properties"]), ack["status"])
            self.assertTrue(set(ack["output"]) <= set(ack_schema["properties"]["output"]["properties"]))
        self.assertEqual(paused["status"], "interrupted")
        self.assertEqual(resumed[-1]["status"], "completed")
        for event in messages[:-1] + resumed[:-1]:
            self.assertEqual(set(event) - {"agentId"}, set(event_schema["required"]))
            self.assertIn(event["type"], event_schema["properties"]["type"]["enum"])

        plan = resumed[-1]["output"]["plan"]
        impact = resumed[-1]["output"]["impact"]
        self.assertEqual(set(plan), set(_schema("engineering.plan.v1")["required"]))
        impact_schema = _schema("engineering.impact.v1")
        self.assertEqual(set(impact), set(impact_schema["required"]))
        self.assertTrue(set(impact["areas"]) <= set(impact_schema["properties"]["areas"]["items"]["enum"]))

    def test_grafo_do_impacto_passa_na_conferencia_so_nas_fixtures_validas(self) -> None:
        def output(kind: str, name: str) -> dict:
            return json.loads((FIXTURES / kind / f"ai.ack.v4--{name}.json").read_text(encoding="utf-8"))["output"]

        for name in ("com-grafo", "com-grafo-transitivo"):
            valid = output("valid", name)
            self.assertTrue(engineering.graph_ok(valid["dependencyGraph"], valid["evidence"]), name)
        invalid_names = (
            "grafo-com-tipo-fora-do-vocabulario", "grafo-com-caminho-absoluto", "grafo-com-chave-path", "grafo-sem-pontos-cegos",
            "grafo-com-probabilidade", "no-sem-distancia", "forca-fora-do-vocabulario", "via-com-caminho-absoluto", "distancia-zero",
        )
        for name in invalid_names:
            invalid = output("invalid", name)
            self.assertFalse(engineering.graph_ok(invalid["dependencyGraph"], invalid["evidence"]), name)

    def test_o_v3_continua_no_repositorio_e_o_grafo_v1_nao_passa_na_conferencia_do_v2(self) -> None:
        old = json.loads((FIXTURES / "valid" / "ai.ack.v3--com-grafo.json").read_text(encoding="utf-8"))
        self.assertEqual("ai.ack.v3", old["schema"])
        self.assertEqual("engineering.impact.graph.v1", old["output"]["dependencyGraph"]["schema"])
        self.assertFalse(engineering.graph_ok(old["output"]["dependencyGraph"], old["output"]["evidence"]))

    def test_grafo_do_impacto_so_vale_para_arquivo_da_evidencia_e_dentro_dos_tetos(self) -> None:
        valid = json.loads((FIXTURES / "valid" / "ai.ack.v4--com-grafo-transitivo.json").read_text(encoding="utf-8"))["output"]
        evidence = valid["evidence"]

        def changed(edit) -> dict:
            copy = json.loads(json.dumps(valid["dependencyGraph"]))
            edit(copy)
            return copy

        def node(graph: dict) -> dict:
            return graph["files"][1]["dependents"]["items"][0]

        cases = {
            "arquivo fora da evidência": lambda g: g["files"][0].update(file="outro/arquivo.cs"),
            "arquivo repetido": lambda g: g["files"].append(dict(g["files"][0])),
            "documento do motor": lambda g: g["files"][0].update(file="@run/abc"),
            "caminho com ..": lambda g: g["files"][1]["dependencies"]["items"][0].update(file="../fora.cs"),
            "caminho com barra invertida": lambda g: g["files"][1]["dependencies"]["items"][0].update(file="src\\\\Tabela.cs"),
            "estado desconhecido": lambda g: g["files"][0].update(state="lido"),
            "lista vazia com estado sem leitura trazendo item": lambda g: g["files"][0]["dependencies"].update(total=1, items=[{"file": "a.cs", "kind": "uses"}]),
            "itens acima do total": lambda g: g["files"][1]["dependencies"].update(total=0),
            "itens acima do teto": lambda g: g["files"][1]["dependents"].update(
                total=21, items=[{**node(g), "file": f"t/{n}.cs"} for n in range(21)]),
            "corte que não é booleano": lambda g: g["files"][1]["dependents"].update(cut="sim"),
            "campo a mais": lambda g: g.update(extra=1),
            "sem arquivos": lambda g: g.update(files=[]),
            "origem desconhecida": lambda g: g.update(source="git"),
            "dependente com caminho (path)": lambda g: node(g).update(path=["a", "b"]),
            "dependente sem via": lambda g: node(g).pop("via"),
            "dependente além da profundidade": lambda g: node(g).update(distance=3),
            "distância booleana": lambda g: node(g).update(distance=True),
            "classe de confiança desconhecida": lambda g: node(g).update(pathConfidence="provavel"),
            "profundidade acima do teto": lambda g: g.update(depth=7),
            "revisão negativa": lambda g: g.update(graphRevision=-1),
            "corte que não soma": lambda g: g["cut"].update(omitted=99),
            "salto do corte fora da profundidade": lambda g: g["cut"]["byDepth"][0].update(depth=5),
            "sem pontos cegos": lambda g: g.update(blindSpots=[]),
            "ponto cego com tipo fora do formato": lambda g: g["blindSpots"][0].update(kind="Aproximacao"),
            "ponto cego sem texto": lambda g: g["blindSpots"][0].update(detail=""),
            "ponto cego com texto acima do teto": lambda g: g["blindSpots"][0].update(detail="x" * 401),
            "ponto cego com arquivo absoluto": lambda g: g["blindSpots"][0].update(where="/etc/passwd"),
            "pontos cegos acima do teto": lambda g: g.update(blindSpots=[{"kind": "x", "detail": "d", "where": None}] * 41),
            "stale sem conferência": lambda g: g["stale"].pop("checked"),
            "stale com arquivo absoluto": lambda g: g["stale"].update(files=["C:/a.cs"]),
            "grafo sem stale": lambda g: g.pop("stale"),
        }
        for name, edit in cases.items():
            self.assertFalse(engineering.graph_ok(changed(edit), evidence), name)
        self.assertTrue(engineering.graph_ok(changed(lambda g: g.update(graphRevision=None)), evidence))
        self.assertFalse(engineering.graph_ok(None, evidence))
        self.assertFalse(engineering.graph_ok(valid["dependencyGraph"], []))

    def test_execucao_nao_abre_conexao_fora_do_loopback(self) -> None:
        opened: list[object] = []
        original = socket.socket.connect

        def spy(sock, address):
            opened.append(address)
            return original(sock, address)

        socket.socket.connect = spy
        try:
            with TemporaryDirectory() as tmp:
                list(graph.run_start(_payload(tmp, impact=True)))
        finally:
            socket.socket.connect = original
        self.assertEqual([address for address in opened if not str(address[0]).startswith("127.")], [])


if __name__ == "__main__":
    unittest.main()
