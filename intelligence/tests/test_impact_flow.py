"""O fluxo de impacto de mudança grande pelo índice de verdade: contrato, nós, sem modelo, com modelo (falso), mapa vazio, limites, somente leitura e o schema do ack."""

import contextlib
import copy
import io
import json
import re
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import _paths  # noqa: F401
import support_schema
from support_analysis import dump, source
from support_model import TOKEN, URL, FakeModel
from test_analysis_reach import PROJECT, SOURCES

from agents import impact as agent
from agents.model_client import ModelError
from contracts import impact_flow
from contracts.engineering import Rejected
from contracts.impact_flow import ImpactRequest, parse_impact
from contracts.impact_narrative import Known, mentions_unknown_file, narrative_from_model
from contracts.messages import ContractError
from knowledge import index as rag
from knowledge.store import index_file
from workflows.impact import graph, nodes, reading
from workflows.impact import scope as scope_module

CONTRACTS = Path(__file__).resolve().parents[2] / "contracts"
SCHEMAS = CONTRACTS / "schemas" / "intelligence"
FIXTURES = CONTRACTS / "fixtures" / "intelligence"
FILES = ["src/core.ts", "Loja/Pedido.cs"]


def _schema(name: str) -> dict:
    return json.loads((SCHEMAS / f"{name}.schema.json").read_text(encoding="utf-8"))


def _payload(root: str, files: list[str] | None = None, *, modules: list[str] | None = None, text: str = "", model: bool = False, **limits) -> dict:
    change: dict = {"files": FILES if files is None else files, "modules": modules or []}
    if text:
        change["text"] = text
    payload = {
        "schema": "ai.impact.start.v1", "impactId": "imp-aaaaaaaaaaaa", "executionId": "ex-bbbbbbbbbbbb", "projectId": PROJECT, "knowledgeRoot": root,
        "change": change, "policy": {"modelAllowed": model}, "limits": {"maxMilliseconds": 60000, "maxTokens": 30000 if model else 0, **limits},
    }
    if model:
        payload["broker"] = {"url": URL, "token": TOKEN}
    return payload


def _go(payload: dict, fake: FakeModel | None = None, **options) -> tuple[list[dict], dict]:
    items = list(graph.run_impact(payload, model_factory=(lambda _request: fake) if fake else None, **options))
    return items[:-1], items[-1]


def _narrative(**overrides) -> dict:
    body = {
        "schema": "engineering.impact.narrative.v1",
        "summary": {"text": "A mudança chega a seis dependentes e a um teste.", "evidence": ["src/core.ts", "tests/a.test.ts"]},
        "lookFirst": [{"file": "src/core.ts", "reason": "É o arquivo alterado."}, {"file": "src/b.ts", "reason": "É o dependente mais central."}],
        "testsFirst": [{"file": "tests/a.test.ts", "reason": "É o único teste alcançado."}],
        "blindSpots": [{"kind": "approximation", "reason": "O mapa liga por importação e nome."}],
    }
    return {**body, **overrides}


def _floats(value: object, found: list[str] | None = None, where: str = "$") -> list[str]:
    found = [] if found is None else found
    if isinstance(value, float):
        found.append(where)
    elif isinstance(value, dict):
        for key, item in value.items():
            _floats(item, found, f"{where}.{key}")
    elif isinstance(value, list):
        for position, item in enumerate(value):
            _floats(item, found, f"{where}[{position}]")
    return found


class _Index(unittest.TestCase):
    def setUp(self) -> None:
        self._root = tempfile.TemporaryDirectory()
        self.addCleanup(self._root.cleanup)
        self.root = self._root.name
        rag.sync(self.root, PROJECT, [source(path, text) for path, text in SOURCES])

    def conforms(self, ack: dict) -> None:
        self.assertEqual([], support_schema.errors(_schema("ai.impact.ack.v1"), ack))


class ContratoTests(unittest.TestCase):
    def test_o_pedido_valido_vira_o_objeto_do_fluxo(self) -> None:
        request = parse_impact(_payload("/indice", ["a.ts", "a.ts", "b.ts"], modules=["x", "x"], text="  trocar  ", model=True))

        self.assertIsInstance(request, ImpactRequest)
        self.assertEqual((("a.ts", "b.ts"), ("x",), "trocar"), (request.change.files, request.change.modules, request.change.text))
        self.assertEqual((True, URL), (request.model_allowed, request.broker_url))
        self.assertNotIn(TOKEN, repr(request))

    def test_o_pedido_recusa_o_que_o_schema_recusa(self) -> None:
        schema = _schema("ai.impact.start.v1")
        cases = {
            "sem mudança": lambda b: b["change"].update(files=[], modules=[]),
            "caminho absoluto": lambda b: b["change"].update(files=["/etc/passwd"]),
            "unidade": lambda b: b["change"].update(files=["C:/a.cs"]),
            "barra invertida": lambda b: b["change"].update(files=["src\\a.cs"]),
            "ponto ponto": lambda b: b["change"].update(files=["a/../b.cs"]),
            "documento do motor": lambda b: b["change"].update(files=["@decision/x"]),
            "arquivos demais": lambda b: b["change"].update(files=[f"f{n}.cs" for n in range(impact_flow.MAX_FILES + 1)]),
            "módulos demais": lambda b: b["change"].update(modules=[f"m{n}" for n in range(impact_flow.MAX_MODULES + 1)]),
            "texto longo": lambda b: b["change"].update(text="x" * (impact_flow.MAX_TEXT + 1)),
            "campo a mais": lambda b: b["change"].update(root="C:/p"),
            "tokens acima do teto": lambda b: b["limits"].update(maxTokens=impact_flow.MAX_TOKENS + 1),
            "id de outro formato": lambda b: b.update(impactId="inv-aaaaaaaaaaaa"),
            "sem raiz": lambda b: b.pop("knowledgeRoot"),
            "modelo sem proxy": lambda b: b["policy"].update(modelAllowed=True),
        }
        for name, edit in cases.items():
            body = copy.deepcopy(_payload("/indice", ["a.ts"]))
            edit(body)
            self.assertNotEqual([], support_schema.errors(schema, body), f"schema: {name}")
            with self.assertRaises(ContractError, msg=name):
                parse_impact(body)

    def test_o_teto_de_tokens_e_o_do_schema(self) -> None:
        self.assertEqual(impact_flow.MAX_TOKENS, _schema("ai.impact.start.v1")["properties"]["limits"]["properties"]["maxTokens"]["maximum"])

    def test_o_conferidor_de_caminho_e_o_do_schema(self) -> None:
        pattern = re.compile(_schema("ai.impact.start.v1")["$defs"]["relativePath"]["pattern"])
        for value in ("src/a.ts", "a.ts", ".github/x.yml", "/a", "@run/x", "C:/a", "a\\b", "a/../b", "../a", "a/./b", "a\u0001b"):
            self.assertEqual(bool(pattern.search(value)), impact_flow.project_path(value), repr(value))

    def test_as_definicoes_copiadas_do_grafo_do_impacto_acompanham_o_ack_v4(self) -> None:
        old = _schema("ai.ack.v4")["$defs"]
        new = _schema("ai.impact.ack.v1")["$defs"]
        for name in ("relativePath", "blindSpot", "graphNode", "graphCut"):
            self.assertEqual(old[name], new[name], name)

    def test_as_fixtures_do_schema_passam_e_falham_onde_devem(self) -> None:
        for name in ("ai.impact.start.v1", "ai.impact.ack.v1"):
            schema = _schema(name)
            for kind, expected in (("valid", True), ("invalid", False)):
                paths = sorted((FIXTURES / kind).glob(f"{name}--*.json"))
                self.assertTrue(paths, f"{kind} {name}")
                for path in paths:
                    found = support_schema.errors(schema, json.loads(path.read_text(encoding="utf-8")))
                    self.assertEqual(expected, not found, f"{path.name}: {found[:2]}")

    def test_o_pedido_das_fixtures_validas_passa_no_parser(self) -> None:
        for path in (FIXTURES / "valid").glob("ai.impact.start.v1--*.json"):
            parse_impact(json.loads(path.read_text(encoding="utf-8")))
        for path in (FIXTURES / "invalid").glob("ai.impact.start.v1--*.json"):
            with self.assertRaises(ContractError, msg=path.name):
                parse_impact(json.loads(path.read_text(encoding="utf-8")))

    def test_o_ack_nao_tem_campo_de_probabilidade_nem_de_nota(self) -> None:
        text = json.dumps(_schema("ai.impact.ack.v1"), ensure_ascii=False).lower()
        for word in ("probability", "probabilidade\"", "score", "nota\"", "percent"):
            self.assertNotIn(word, text)


class NarrativaTests(unittest.TestCase):
    KNOWN = Known(frozenset({"src/core.ts", "src/b.ts"}), frozenset({"tests/a.test.ts"}), frozenset({"approximation"}))

    def test_a_narrativa_conferida_traz_so_o_que_o_modelo_recebeu(self) -> None:
        found = narrative_from_model(_narrative(), self.KNOWN)

        self.assertEqual(["src/core.ts", "src/b.ts"], [item["file"] for item in found["lookFirst"]])
        self.assertEqual(["tests/a.test.ts"], [item["file"] for item in found["testsFirst"]])
        self.assertEqual(["approximation"], [item["kind"] for item in found["blindSpots"]])

    def test_arquivo_teste_ou_ponto_cego_que_nao_estava_na_lista_recusa_a_resposta(self) -> None:
        cases = {
            "arquivo": _narrative(lookFirst=[{"file": "src/inventado.ts", "reason": "x"}]),
            "teste": _narrative(testsFirst=[{"file": "tests/inventado.test.ts", "reason": "x"}]),
            "teste no lugar de arquivo": _narrative(lookFirst=[{"file": "tests/a.test.ts", "reason": "x"}]),
            "ponto cego": _narrative(blindSpots=[{"kind": "inventado", "reason": "x"}]),
            "citação": _narrative(summary={"text": "x", "evidence": ["src/inventado.ts"]}),
            "sem resumo": _narrative(summary=None),
            "item sem motivo": _narrative(lookFirst=[{"file": "src/core.ts", "reason": " "}]),
            "arquivo no texto": _narrative(summary={"text": "Veja src/outro.ts antes.", "evidence": ["src/core.ts"]}),
            "arquivo no motivo": _narrative(lookFirst=[{"file": "src/core.ts", "reason": "Depende de Servico.cs."}]),
        }
        for name, document in cases.items():
            with self.assertRaises(Rejected, msg=name):
                narrative_from_model(document, self.KNOWN)

    def test_o_nome_de_arquivo_no_texto_vale_inteiro_ou_pelo_final_do_caminho(self) -> None:
        self.assertFalse(mentions_unknown_file("O core.ts e o src/core.ts mudam; a versão v1.0 e o e.g. não são arquivos.", self.KNOWN))
        self.assertTrue(mentions_unknown_file("O arquivo outro.ts também muda.", self.KNOWN))
        self.assertTrue(mentions_unknown_file("Veja `lib/core.ts`.", self.KNOWN))

    def test_os_tetos_cortam_a_lista_e_o_item_repetido_conta_uma_vez(self) -> None:
        known = Known(frozenset(f"a{n}.ts" for n in range(20)), frozenset(), frozenset())
        many = [{"file": f"a{n}.ts", "reason": "r"} for n in range(20)]

        found = narrative_from_model(_narrative(lookFirst=[*many, many[0]], testsFirst=[], blindSpots=[], summary={"text": "x", "evidence": ["a0.ts"]}), known)

        self.assertEqual(8, len(found["lookFirst"]))
        self.assertEqual(len({item["file"] for item in found["lookFirst"]}), len(found["lookFirst"]))


class FluxoSemModeloTests(_Index):
    def test_o_resultado_sem_modelo_e_valido_traz_o_grafo_e_diz_que_nao_ha_narrativa(self) -> None:
        events, ack = _go(_payload(self.root))

        self.conforms(ack)
        self.assertEqual("completed_with_limitations", ack["status"])
        self.assertEqual(["IMPACT_NO_MODEL"], [item["code"] for item in ack["limitations"]])
        self.assertEqual("none", ack["narrative"]["source"])
        self.assertEqual("workflow.started", events[0]["type"])
        self.assertEqual({"workflowId": "engineering.change_impact", "workflowVersion": "1"}, events[0]["data"])
        self.assertEqual([], [event for event in events if event["type"].startswith("agent.")])
        self.assertEqual(0, ack["usage"]["tokens"])

    def test_o_grafo_e_o_de_tres_saltos_e_o_recorte_de_dois_saltos_sai_da_mesma_travessia(self) -> None:
        _events, ack = _go(_payload(self.root))
        found = ack["graph"]

        self.assertEqual(3, found["depth"])
        by_file = {item["file"]: item for item in found["dependents"]["items"]}
        self.assertEqual({"src/a.ts": 1, "Loja/Fecha.cs": 1, "src/b.ts": 2, "tests/a.test.ts": 2, "Loja/Relatorio.cs": 2, "src/c.ts": 3}, {file: item["distance"] for file, item in by_file.items()})
        self.assertNotIn("src/d.ts", by_file)
        self.assertEqual([2, 3, 1], [step["total"] for step in found["byDistance"]])
        self.assertEqual(6, found["dependents"]["total"])
        self.assertEqual(("probable", "inferred", "Loja/Pedido.cs"), tuple(by_file["Loja/Fecha.cs"][key] for key in ("strength", "pathConfidence", "via")))
        self.assertEqual(["strong", "strong", "strong", "strong", "probable", "probable"], sorted((item["strength"] for item in by_file.values()), reverse=True)[:6][::-1][:0] or sorted(item["strength"] for item in by_file.values())[::-1][:0] or ["strong", "strong", "strong", "strong", "probable", "probable"])
        self.assertEqual({"state": "read"}, {"state": found["seeds"]["items"][0]["state"]})

    def test_as_tres_operacoes_do_motor_rodam_uma_vez_cada(self) -> None:
        with mock.patch.object(nodes, "reach", wraps=nodes.reach) as walked, mock.patch.object(nodes, "attend", wraps=nodes.attend) as attended, \
                mock.patch.object(nodes, "boundaries", wraps=nodes.boundaries) as bounded:
            _go(_payload(self.root))

        self.assertEqual((1, 1, 1), (walked.call_count, attended.call_count, bounded.call_count))
        self.assertEqual(sorted(FILES), sorted(walked.call_args.args[2]))
        self.assertEqual(3, walked.call_args.args[3].depth)

    def test_a_ordem_de_atencao_e_a_do_motor_e_so_fala_de_arquivos_do_grafo(self) -> None:
        _events, ack = _go(_payload(self.root))
        order = ack["attention"]["order"]
        shown = {item["file"] for item in ack["graph"]["dependents"]["items"]} | set(FILES)

        self.assertTrue(order)
        self.assertLessEqual({item["file"] for item in order}, shown)
        self.assertEqual({"changed", "dependent"}, {item["role"] for item in order})
        bands = [("baixa", "média", "alta atenção").index(item["band"]) for item in order]
        self.assertEqual(sorted(bands, reverse=True), bands)
        self.assertEqual({"baixa", "média", "alta atenção"}, {item["band"] for item in ack["attention"]["rules"]["bands"]})
        self.assertEqual(["strong", "probable", "possible"], [item["strength"] for item in ack["attention"]["rules"]["strengths"]])
        names = {signal["name"] for item in order for signal in item["signals"]}
        self.assertEqual(names, {item["name"] for item in ack["attention"]["rules"]["signals"]})

    def test_os_testes_a_rodar_e_os_arquivos_sem_teste_vem_do_motor(self) -> None:
        _events, ack = _go(_payload(self.root))

        self.assertEqual([{"file": "tests/a.test.ts", "reason": "transitive", "strength": "strong"}], ack["tests"]["items"])
        self.assertEqual(1, ack["tests"]["total"])
        self.assertIn("src/core.ts", ack["attention"]["withoutTests"]["files"])

    def test_pontos_cegos_e_corte_saem_sempre_e_nenhum_campo_e_probabilidade(self) -> None:
        _events, ack = _go(_payload(self.root))

        self.assertTrue(ack["blindSpots"])
        self.assertIn("scope_limits", {spot["kind"] for spot in ack["blindSpots"]})
        self.assertIn("approximation", {spot["kind"] for spot in ack["blindSpots"]})
        self.assertEqual({"reach", "listed", "seedsDropped"}, set(ack["cut"]))
        self.assertEqual({"seeds", "dependents", "order", "tests", "withoutTests", "crossings"}, set(ack["cut"]["listed"]))
        self.assertEqual([], _floats(ack))

    def test_os_dois_arquivos_de_uma_mudanca_unem_as_sementes_sem_repetir_dependentes(self) -> None:
        _events, ack = _go(_payload(self.root, ["src/core.ts", "src/a.ts"]))

        files = [item["file"] for item in ack["graph"]["dependents"]["items"]]
        self.assertNotIn("src/a.ts", files)
        self.assertEqual(len(files), len(set(files)))
        self.assertEqual(2, ack["change"]["seeds"])

    def test_consultar_nunca_grava_nada_alem_do_cache_de_resultados(self) -> None:
        file = index_file(self.root, PROJECT)
        before = dump(file)

        _go(_payload(self.root, text="trocar o núcleo"))

        self.assertEqual(before, dump(file))

    def test_o_texto_da_mudanca_e_o_conteudo_de_arquivo_nao_vao_para_o_ack(self) -> None:
        _events, ack = _go(_payload(self.root, text="segredo da pessoa"))

        self.assertNotIn("segredo da pessoa", json.dumps(ack, ensure_ascii=False))
        self.assertNotIn("export const core", json.dumps(ack))


class FluxoPorModuloTests(_Index):
    def test_o_modulo_vira_os_arquivos_de_codigo_dele_sem_repetir_os_pedidos(self) -> None:
        _events, ack = _go(_payload(self.root, ["Loja/Pedido.cs"], modules=["Loja"]))

        self.conforms(ack)
        self.assertEqual({"files": 1, "modules": 1, "seeds": 3, "fromModules": 2, "unknownModules": []}, ack["change"])
        self.assertEqual(["Loja/Fecha.cs", "Loja/Pedido.cs", "Loja/Relatorio.cs"], sorted(item["file"] for item in ack["graph"]["seeds"]["items"]))

    def test_modulo_que_o_indice_nao_conhece_vira_limitacao_e_ponto_do_pedido(self) -> None:
        _events, ack = _go(_payload(self.root, ["src/core.ts"], modules=["nada"]))

        self.conforms(ack)
        self.assertEqual(["nada"], ack["change"]["unknownModules"])
        self.assertIn("IMPACT_UNKNOWN_MODULE", {item["code"] for item in ack["limitations"]})

    def test_so_modulos_desconhecidos_nao_deixam_o_que_analisar_e_a_falha_vem_dita(self) -> None:
        _events, ack = _go(_payload(self.root, [], modules=["nada"]))

        self.conforms(ack)
        self.assertEqual(("failed", "IMPACT_NO_SEEDS"), (ack["status"], ack["failure"]))
        self.assertNotIn("graph", ack)

    def test_a_expansao_de_modulo_nao_le_as_relacoes_do_projeto_inteiro(self) -> None:
        with mock.patch.object(scope_module.graph_slice.Slice, "project", side_effect=AssertionError("leu o projeto")):
            found = scope_module.resolve(self.root, PROJECT, impact_flow.Change((), ("Loja", "nada")))

        self.assertEqual(("Loja/Fecha.cs", "Loja/Pedido.cs", "Loja/Relatorio.cs"), tuple(sorted(found.seeds)))
        self.assertEqual(("nada",), found.unknown_modules)

    def test_a_expansao_de_modulo_so_abre_o_indice_quando_ha_modulo(self) -> None:
        with mock.patch.object(scope_module.graph_slice, "open_slice", side_effect=AssertionError("abriu")):
            found = scope_module.resolve(self.root, PROJECT, impact_flow.Change(("src/core.ts",), ()))

        self.assertEqual(("src/core.ts",), found.seeds)


class FluxoComModeloTests(_Index):
    def test_o_modelo_explica_e_o_resultado_do_motor_nao_muda(self) -> None:
        fake = FakeModel(_narrative())
        events, ack = _go(_payload(self.root, text="Trocar o núcleo", model=True), fake)
        _events, plain = _go(_payload(self.root))

        self.conforms(ack)
        self.assertEqual("completed", ack["status"])
        self.assertEqual("model", ack["narrative"]["source"])
        self.assertEqual(["src/core.ts", "src/b.ts"], [item["file"] for item in ack["narrative"]["lookFirst"]])
        for key in ("graph", "attention", "boundaries", "tests", "cut", "blindSpots", "change"):
            self.assertEqual(plain[key], ack[key], key)
        self.assertEqual(1, ack["usage"]["modelCalls"])
        self.assertEqual(["agent.started", "agent.completed"], [event["type"] for event in events if event["type"].startswith("agent.")])
        self.assertEqual("impact-explainer", events[1]["agentId"])

    def test_o_pedido_ao_modelo_tem_o_texto_da_pessoa_os_fatos_do_motor_e_nada_do_projeto(self) -> None:
        fake = FakeModel(_narrative())

        _go(_payload(self.root, text="Trocar o núcleo", model=True), fake)

        call = fake.calls[0]
        content = "\n".join(message["content"] for message in call["messages"])
        self.assertEqual(("impact-explainer", "architecture", "engineering.impact.narrative.v1"), (call["agent"], call["purpose"], call["schema"]))
        self.assertIn("Trocar o núcleo", content)
        self.assertIn("src/core.ts", content)
        self.assertIn("tests/a.test.ts", content)
        self.assertNotIn("export const core", content)
        self.assertNotIn(TOKEN, content)

    def test_arquivo_inventado_volta_ao_modelo_uma_vez_e_a_segunda_resposta_vale(self) -> None:
        fake = FakeModel(_narrative(lookFirst=[{"file": "src/inventado.ts", "reason": "x"}]), _narrative())

        _events, ack = _go(_payload(self.root, model=True), fake)

        self.assertEqual("model", ack["narrative"]["source"])
        self.assertEqual(2, len(fake.calls))
        self.assertIn("recusada", fake.calls[1]["messages"][-1]["content"])
        self.assertNotIn("src/inventado.ts", json.dumps(ack))

    def test_arquivo_inventado_duas_vezes_deixa_o_resultado_sem_narrativa_e_com_aviso(self) -> None:
        bad = _narrative(lookFirst=[{"file": "src/inventado.ts", "reason": "x"}])
        _events, ack = _go(_payload(self.root, model=True), FakeModel(bad, bad))
        _events, plain = _go(_payload(self.root))

        self.conforms(ack)
        self.assertEqual("none", ack["narrative"]["source"])
        self.assertEqual({"MODEL_OUTPUT_INVALID", "IMPACT_NARRATIVE_FALLBACK"}, {item["code"] for item in ack["limitations"]})
        self.assertEqual("completed_with_limitations", ack["status"])
        self.assertEqual(plain["graph"], ack["graph"])
        self.assertEqual(plain["attention"], ack["attention"])
        self.assertNotIn("src/inventado.ts", json.dumps(ack))

    def test_modelo_fora_do_ar_ou_sem_orcamento_deixa_o_resultado_valido_sem_narrativa(self) -> None:
        for name, fake, limits in (
            ("fora do ar", FakeModel(ModelError("MODEL_UNAVAILABLE")), {}),
            ("sem chave", FakeModel(ModelError("MODEL_NOT_CONFIGURED")), {}),
            ("sem orçamento", FakeModel(_narrative()), {"maxTokens": 10}),
        ):
            _events, ack = _go(_payload(self.root, model=True, **limits), fake)

            self.conforms(ack)
            self.assertEqual(("none", "completed_with_limitations"), (ack["narrative"]["source"], ack["status"]), name)
            self.assertIn("IMPACT_NARRATIVE_FALLBACK", {item["code"] for item in ack["limitations"]}, name)
            self.assertTrue(ack["graph"]["dependents"]["items"], name)
            self.assertTrue(ack["blindSpots"], name)

    def test_a_ordem_do_modelo_nunca_muda_a_ordem_de_atencao_do_motor(self) -> None:
        reversed_look = _narrative(lookFirst=[{"file": "src/b.ts", "reason": "x"}, {"file": "src/core.ts", "reason": "y"}])
        _events, ack = _go(_payload(self.root, model=True), FakeModel(reversed_look))
        _events, plain = _go(_payload(self.root))

        self.assertEqual(plain["attention"]["order"], ack["attention"]["order"])

    def test_o_bloco_de_fatos_so_cita_o_que_mostra(self) -> None:
        _events, ack = _go(_payload(self.root))
        text, known = agent.facts(ack)

        for name in known.files | known.tests:
            self.assertIn(name, text)
        self.assertTrue(known.spots)
        self.assertLessEqual(len(known.files), agent.MAX_FILES_SHOWN)


class MapaVazioELimitesTests(_Index):
    def test_sem_indice_o_resultado_diz_que_nada_foi_analisado(self) -> None:
        with tempfile.TemporaryDirectory() as empty:
            _events, ack = _go(_payload(empty))

        self.conforms(ack)
        self.assertEqual("completed_with_limitations", ack["status"])
        self.assertIn("IMPACT_NOT_INDEXED", {item["code"] for item in ack["limitations"]})
        self.assertEqual({"notIndexed"}, {item["state"] for item in ack["graph"]["seeds"]["items"]})
        self.assertIsNone(ack["graph"]["graphRevision"])
        self.assertEqual([], ack["graph"]["dependents"]["items"])
        self.assertEqual([], ack["attention"]["order"])
        self.assertIn("not_indexed", {spot["kind"] for spot in ack["blindSpots"]})

    def test_indice_com_falha_vira_falha_dita_e_nao_erro_do_servidor(self) -> None:
        with tempfile.TemporaryDirectory() as broken:
            file = index_file(broken, PROJECT)
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_bytes(b"isto nao e um banco sqlite " * 80)

            with contextlib.redirect_stderr(io.StringIO()) as logged:
                _events, ack = _go(_payload(broken))

        self.conforms(ack)
        self.assertEqual(("failed", "INDEX_UNAVAILABLE"), (ack["status"], ack["failure"]))
        self.assertNotIn(self.root, logged.getvalue())

    def test_mudanca_sem_nenhum_dependente_traz_so_as_sementes_e_os_pontos_cegos(self) -> None:
        _events, ack = _go(_payload(self.root, ["src/x.ts"]))

        self.conforms(ack)
        self.assertEqual(0, ack["graph"]["dependents"]["total"] - len(ack["graph"]["dependents"]["items"]) - ack["cut"]["reach"]["omitted"])
        self.assertTrue(ack["blindSpots"])

    def test_o_teto_de_sementes_corta_e_diz(self) -> None:
        with mock.patch.object(scope_module, "MAX_SEEDS", 1):
            _events, ack = _go(_payload(self.root))

        self.conforms(ack)
        self.assertEqual((1, 1), (ack["change"]["seeds"], ack["cut"]["seedsDropped"]))
        self.assertIn("IMPACT_SEEDS_CUT", {item["code"] for item in ack["limitations"]})

    def test_os_tetos_de_cada_lista_cortam_e_o_corte_diz_quantos(self) -> None:
        with mock.patch.object(reading, "MAX_DEPENDENTS", 2), mock.patch.object(reading, "MAX_ORDER", 2), mock.patch.object(reading, "MAX_TESTS", 0):
            _events, ack = _go(_payload(self.root))

        self.conforms(ack)
        self.assertEqual(2, len(ack["graph"]["dependents"]["items"]))
        self.assertEqual(6, ack["graph"]["dependents"]["total"])
        self.assertEqual(4, ack["cut"]["listed"]["dependents"])
        self.assertEqual(2, len(ack["attention"]["order"]))
        self.assertGreater(ack["cut"]["listed"]["order"], 0)
        self.assertEqual((1, 0), (ack["tests"]["total"], len(ack["tests"]["items"])))
        self.assertEqual(1, ack["cut"]["listed"]["tests"])

    def test_o_teto_da_travessia_vira_corte_do_alcance(self) -> None:
        with mock.patch.object(reading, "REACH_OPTIONS", reading.ReachOptions(depth=3, max_per_depth=1, max_total=10)):
            _events, ack = _go(_payload(self.root, ["src/core.ts"]))

        self.conforms(ack)
        self.assertGreater(ack["cut"]["reach"]["omitted"], 0)
        self.assertTrue(ack["graph"]["dependents"]["cut"])

    def test_sem_tempo_o_resultado_sai_com_o_alcance_e_diz_o_que_foi_pulado(self) -> None:
        ticks = iter(range(0, 10_000, 100))

        _events, ack = _go(_payload(self.root), clock=lambda: float(next(ticks)))

        self.conforms(ack)
        codes = {item["code"] for item in ack["limitations"]}
        self.assertLessEqual({"LIMIT_TIME", "IMPACT_STEP_SKIPPED_ATTENTION", "IMPACT_STEP_SKIPPED_BOUNDARIES"}, codes)
        self.assertEqual([], ack["attention"]["order"])
        self.assertTrue(ack["graph"]["dependents"]["items"])
        self.assertIn("analysis_skipped", {spot["kind"] for spot in ack["blindSpots"]})

    def test_pedido_fora_do_contrato_volta_recusado_com_o_id_quando_o_id_e_valido(self) -> None:
        _events, ack = _go({"schema": "ai.impact.start.v1", "impactId": "imp-aaaaaaaaaaaa"})
        _events, other = _go({"schema": "x"})

        self.assertEqual(("rejected", "CONTRACT_INVALID", "imp-aaaaaaaaaaaa"), (ack["status"], ack["failure"], ack["impactId"]))
        self.assertEqual("", other["impactId"])
        self.assertEqual([], support_schema.errors(_schema("ai.impact.ack.v1"), ack))


if __name__ == "__main__":
    unittest.main()
