"""A atenção pelo índice de verdade: ``index.sync`` de um projeto com ciclo, hub, commits e violação, ``lookup`` com ``graph.op = attention``, a validação do pedido e o contrato."""

import hashlib
import json
import tempfile
import unittest
from pathlib import Path

import _paths  # noqa: F401
from support_analysis import source

from contracts import messages
from contracts.messages import AttentionOptions, ContractError, parse_search
from evaluations import relations
from knowledge import graph, lookup, store
from knowledge import index as rag
from knowledge.analysis import attention
from knowledge.analysis import slice as graph_slice

PROJECT = "p-dddddddddddd"
_ROOT = Path(__file__).resolve().parents[2]
_SCHEMA = _ROOT / "contracts" / "schemas" / "intelligence" / "ai.knowledge.search.v1.schema.json"
_USERS = [f"src/u{number:02d}.ts" for number in range(12)]

SOURCES = [
    ("src/core.ts", "export const core = 1;\n"),
    ("src/a.ts", "import { b } from './b';\nimport { core } from './core';\nexport const a = core + b;\n"),
    ("src/b.ts", "import { a } from './a';\nexport const b = a;\n"),
    *[(path, f"import {{ core }} from './core';\nexport const {Path(path).stem} = core;\n") for path in _USERS],
    ("tests/core.test.ts", "import { core } from '../src/core';\nit('core', () => core);\n"),
    ("src/lonely.ts", "export const lonely = 1;\n"),
    ("src/viol.ts", "export const viol = 1;\n"),
    ("src/v1.ts", "import { viol } from './viol';\nexport const v1 = viol;\n"),
    ("src/hot.ts", "export const hot = 1;\n"),
    ("src/p.ts", "export const p = 1;\n"),
    ("src/q.ts", "export const q = 1;\n"),
    ("legado/util.go", "package main\n\nfunc Util() {}\n"),
]


def _commit(number: int, day: str, *files: str) -> dict:
    text = f"# Commit c{number}\nData: {day}\n"
    return {"path": f"@activity/c{number:02d}.md", "hash": hashlib.sha256(text.encode()).hexdigest(), "text": text, "touches": list(files)}


def _commits() -> list[dict]:
    hot = [_commit(number, f"2026-12-{number:02d}", "src/hot.ts") for number in range(1, 6)]
    pair = [_commit(10 + number, f"2026-11-{number:02d}", "src/p.ts", "src/q.ts") for number in range(1, 5)]
    return [*hot, *pair]


def _request(*paths: str, root: str, **options) -> messages.SearchRequest:
    body: dict = {"op": "attention"}
    if paths:
        body["paths"] = list(paths)
    if options:
        body["attention"] = options
    return parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "atencao", "knowledgeRoot": root, "limit": 1, "graph": body})


def _numbers(value, found=None) -> list[tuple[str, object]]:
    found = [] if found is None else found
    if isinstance(value, dict):
        for key, item in value.items():
            if isinstance(item, (int, float)) and not isinstance(item, bool):
                found.append((key, item))
            _numbers(item, found)
    elif isinstance(value, list):
        for item in value:
            _numbers(item, found)
    return found


class _Index(unittest.TestCase):
    def setUp(self) -> None:
        self._root = tempfile.TemporaryDirectory()
        self.addCleanup(self._root.cleanup)
        self.root = self._root.name
        analysis = {"path": "@analysis/arquitetura.md", "hash": hashlib.sha256(b"arq").hexdigest(), "text": "# Violacoes\n", "violates": ["src/viol.ts"]}
        rag.sync(self.root, PROJECT, [source(path, text) for path, text in SOURCES] + [analysis])
        rag.sync(self.root, PROJECT, _commits(), scope="activity")

    def _attention(self, *paths: str, **options) -> dict:
        reply = lookup.lookup(_request(*paths, root=self.root, **options))
        self.assertTrue(reply["indexed"])
        self.assertEqual([], reply["hits"])
        return reply["graph"]["attention"]

    def _by_file(self, found: dict) -> dict[str, dict]:
        return {item["file"]: item for item in found["attention"]}


class ProjectTests(_Index):
    def test_cada_sinal_aparece_no_arquivo_que_o_merece(self) -> None:
        found = self._by_file(self._attention(top=200))

        def names(path: str) -> list[str]:
            return [signal["name"] for signal in found[path]["signals"]]

        self.assertIn(attention.CYCLE, names("src/a.ts"))
        self.assertIn(attention.CYCLE, names("src/b.ts"))
        self.assertIn(attention.CENTRALITY, names("src/core.ts"))
        self.assertNotIn(attention.UNTESTED, names("src/core.ts"))
        self.assertIn(attention.VIOLATION, names("src/viol.ts"))
        self.assertIn(attention.UNTESTED, names("src/viol.ts"))
        self.assertIn(attention.CHURN, names("src/hot.ts"))
        self.assertIn(attention.COCHANGE, names("src/p.ts"))
        self.assertIn(attention.COCHANGE, names("src/q.ts"))

    def test_arquivo_sem_sinal_teste_e_linguagem_sem_extrator_nao_entram_na_lista(self) -> None:
        listed = set(self._by_file(self._attention(top=200)))

        self.assertNotIn("src/lonely.ts", listed)
        self.assertNotIn("tests/core.test.ts", listed)
        self.assertNotIn("legado/util.go", listed)

    def test_a_ordem_vai_da_faixa_mais_alta_para_a_mais_baixa(self) -> None:
        found = self._attention(top=200)["attention"]

        bands = [attention.BANDS.index(item["band"]) for item in found]
        self.assertEqual(sorted(bands, reverse=True), bands)
        self.assertEqual(attention.HIGH, self._by_file(self._attention(top=200))["src/viol.ts"]["band"])

    def test_cada_posicao_traz_os_sinais_com_valor_e_regra_e_o_texto_da_faixa(self) -> None:
        item = self._by_file(self._attention(top=200))["src/viol.ts"]

        for signal in item["signals"]:
            self.assertEqual({"name", "value", "rule"}, set(signal))
            self.assertTrue(signal["value"] and signal["rule"])
        self.assertTrue(item["ruleText"].startswith("alta atenção: "))
        self.assertEqual("src", item["module"])

    def test_os_ciclos_saem_com_os_nos_e_um_exemplo(self) -> None:
        found = self._attention()["cycles"]

        self.assertEqual(1, found["files"]["total"])
        component = found["files"]["components"][0]
        self.assertEqual({"size": 2, "nodes": ["src/a.ts", "src/b.ts"], "nodesOmitted": 0, "example": ["src/a.ts", "src/b.ts"]}, component)
        self.assertEqual(0, found["modules"]["total"])

    def test_top_corta_e_a_resposta_conta_o_que_cortou(self) -> None:
        everything = self._attention(top=200)
        found = self._attention(top=2)

        self.assertEqual(2, len(found["attention"]))
        self.assertEqual(everything["attention"][:2], found["attention"])
        self.assertEqual(len(everything["attention"]) - 2, found["cut"]["omitted"])
        self.assertEqual(len(everything["attention"]), found["cut"]["total"])

    def test_o_filtro_de_sinal_deixa_so_quem_o_tem(self) -> None:
        found = self._attention(signal="cycle", top=200)

        self.assertEqual(["src/a.ts", "src/b.ts"], sorted(item["file"] for item in found["attention"]))
        self.assertEqual("cycle", found["signal"])

    def test_cada_hub_e_resumido_e_sem_hub_a_lista_vem_vazia(self) -> None:
        found = self._attention()["hubs"]

        self.assertEqual({"threshold": attention.HUB_IN_DEGREE, "total": 0, "omitted": 0, "listed": []}, found)

    def test_a_resposta_diz_o_que_mediu(self) -> None:
        found = self._attention()

        self.assertEqual(len([path for path, _ in SOURCES if path.endswith(".ts")]), found["measured"]["files"])
        self.assertTrue(found["measured"]["pagerank"]["converged"])
        self.assertEqual(9, found["measured"]["history"]["commits"])
        self.assertEqual(90, found["measured"]["history"]["windowDays"])
        self.assertIsNotNone(found["graphRevision"])


class ScopeTests(_Index):
    def test_um_modulo_traz_so_os_arquivos_dele(self) -> None:
        found = self._attention(module="src", top=200)

        self.assertEqual({"kind": "module", "module": "src", "files": []}, found["scope"])
        self.assertTrue(found["attention"])
        self.assertEqual({"src"}, {item["module"] for item in found["attention"]})
        self.assertEqual(1, found["cycles"]["files"]["total"])

    def test_um_modulo_sem_arquivos_no_indice_e_dito_como_ponto_cego(self) -> None:
        found = self._attention(module="inexistente")

        self.assertEqual([], found["attention"])
        self.assertIn(("unknown_module", "inexistente"), [(spot["kind"], spot["where"]) for spot in found["blindSpots"]])

    def test_arquivos_pedidos_saem_mesmo_sem_sinal_e_o_que_nao_esta_no_indice_vira_ponto_cego(self) -> None:
        found = self._attention("src/lonely.ts", "src/a.ts", "nao/existe.ts")

        self.assertEqual({"kind": "files", "module": None, "files": ["src/lonely.ts", "src/a.ts", "nao/existe.ts"]}, found["scope"])
        by_file = self._by_file(found)
        self.assertEqual({"src/lonely.ts", "src/a.ts"}, set(by_file))
        self.assertEqual(([], attention.LOW), (by_file["src/lonely.ts"]["signals"], by_file["src/lonely.ts"]["band"]))
        self.assertIn(("not_indexed", "nao/existe.ts"), [(spot["kind"], spot["where"]) for spot in found["blindSpots"]])
        self.assertEqual(["src/a.ts", "src/b.ts"], found["cycles"]["files"]["components"][0]["nodes"])

    def test_os_ciclos_do_escopo_sao_os_que_passam_por_ele(self) -> None:
        self.assertEqual(0, self._attention("src/lonely.ts")["cycles"]["files"]["total"])

    def test_a_centralidade_e_a_do_projeto_inteiro_qualquer_que_seja_o_escopo(self) -> None:
        whole = self._by_file(self._attention(top=200))["src/core.ts"]["signals"]
        scoped = self._by_file(self._attention("src/core.ts"))["src/core.ts"]["signals"]

        self.assertEqual(whole, scoped)


class AlwaysSaidTests(_Index):
    def test_toda_resposta_traz_pontos_cegos_regras_e_limites(self) -> None:
        for found in (self._attention(), self._attention(module="src"), self._attention("src/a.ts"), self._attention(signal="churn")):
            kinds = {spot["kind"] for spot in found["blindSpots"]}
            self.assertLessEqual({"approximation", "tests_convention", "violations_source"}, kinds)
            self.assertEqual(list(attention.BANDS)[::-1], [rule["band"] for rule in found["rules"]["bands"]])
            self.assertEqual(list(attention.SIGNALS), [rule["name"] for rule in found["rules"]["signals"]])
            self.assertTrue(found["limitations"])

    def test_a_linguagem_sem_extrator_e_dita(self) -> None:
        kinds = {spot["kind"] for spot in self._attention()["blindSpots"]}

        self.assertIn("unmapped_languages", kinds)

    def test_sem_indice_a_resposta_diz_que_nada_foi_analisado(self) -> None:
        with tempfile.TemporaryDirectory() as empty:
            found = lookup.lookup(_request(root=empty))["graph"]["attention"]

        self.assertEqual([], found["attention"])
        self.assertIsNone(found["measured"])
        self.assertEqual(["not_indexed"], [spot["kind"] for spot in found["blindSpots"]])

    def test_sem_commits_o_historico_e_dito_e_o_resto_funciona(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [source(path, text) for path, text in SOURCES])
            found = lookup.lookup(_request(root=root, top=200))["graph"]["attention"]

        self.assertIn("no_history", {spot["kind"] for spot in found["blindSpots"]})
        self.assertIsNone(found["measured"]["history"])
        self.assertIn(attention.CYCLE, [signal["name"] for item in found["attention"] for signal in item["signals"]])


class NoProbabilityTests(_Index):
    def test_a_saida_nao_tem_numero_fracionario_nem_palavra_de_nota(self) -> None:
        for found in (self._attention(top=200), self._attention("src/a.ts"), self._attention(module="src")):
            self.assertEqual([], [(key, number) for key, number in _numbers(found) if isinstance(number, float)])
            text = json.dumps(found).lower()
            for word in ("probabilit", "likelihood", "chance"):
                self.assertNotIn(word, text)

    def test_cada_numero_e_contagem_ou_posicao(self) -> None:
        allowed = {
            "graphRevision", "total", "omitted", "filesNotLoaded", "threshold", "dependents", "size", "nodesOmitted", "files", "relations", "iterations",
            "pivots", "commits", "windowDays",
        }
        found = self._attention(top=200)

        self.assertTrue({key for key, _ in _numbers(found)} <= allowed, {key for key, _ in _numbers(found)} - allowed)

    def test_so_ha_tres_faixas(self) -> None:
        bands = {item["band"] for item in self._attention(top=200)["attention"]}

        self.assertTrue(bands <= {"baixa", "média", "alta atenção"})
        self.assertIn("alta atenção", bands)


class StabilityTests(_Index):
    def _without_time(self, found: dict) -> dict:
        return {key: value for key, value in found.items() if key != "generatedAt"}

    def test_o_mesmo_indice_da_a_mesma_resposta(self) -> None:
        self.assertEqual(self._without_time(self._attention(top=200)), self._without_time(self._attention(top=200)))

    def test_consultar_nunca_grava(self) -> None:
        file = store.index_file(self.root, PROJECT)
        before = hashlib.sha256(file.read_bytes()).hexdigest()
        self._attention(top=200)
        self._attention("src/a.ts")

        self.assertEqual(before, hashlib.sha256(file.read_bytes()).hexdigest())


class ProjectSliceTests(unittest.TestCase):
    """A fatia do projeto liga como ``graph.users`` liga: os dependentes de cada arquivo são os mesmos."""

    def test_no_corpus_da_regua_os_dependentes_sao_os_de_users(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            sources = relations.corpus_sources()
            rag.sync(root, PROJECT, sources)
            with graph_slice.open_slice(root, PROJECT) as opened:
                project = opened.project()
            incoming: dict[str, dict[str, str]] = {}
            for edge in project.edges:
                incoming.setdefault(edge.target, {})[edge.source] = edge.kind
            checked = 0
            for path in project.files:
                expected = {item["path"]: item["kind"] for item in graph.users(root, PROJECT, [path])[path]["dependents"]}
                self.assertEqual(expected, incoming.get(path, {}), path)
                checked += len(expected)

        self.assertGreater(checked, 50)

    def test_o_teto_de_arquivos_corta_por_caminho_e_diz_o_corte(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [source(path, text) for path, text in SOURCES])
            with graph_slice.open_slice(root, PROJECT) as opened:
                whole = opened.project()
                cut = opened.project(limit=5)

        self.assertEqual(0, whole.cut)
        self.assertEqual(whole.files[:5], cut.files)
        self.assertEqual(len(whole.files) - 5, cut.cut)
        self.assertTrue(all(edge.source in cut.files and edge.target in cut.files for edge in cut.edges))

    def test_o_modulo_de_cada_arquivo_e_o_do_documento_e_a_raiz_tem_nome(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [source("raiz.ts", "export const r = 1;\n"), source("pasta/x.ts", "export const x = 1;\n")])
            with graph_slice.open_slice(root, PROJECT) as opened:
                project = opened.project()

        self.assertEqual({"raiz.ts": ".", "pasta/x.ts": "pasta"}, dict(project.modules))


class RequestValidationTests(unittest.TestCase):
    def _parse(self, **graph_body) -> messages.SearchRequest:
        return parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "q", "knowledgeRoot": "x", "limit": 1, "graph": {"op": "attention", **graph_body}})

    def test_sem_opcoes_nem_caminhos_vale_o_projeto_com_os_padroes(self) -> None:
        request = self._parse()

        self.assertEqual(("attention", ()), (request.graph_op, request.graph_paths))
        self.assertEqual(AttentionOptions(), request.graph_attention)
        self.assertEqual((30, 200), (messages.ATTENTION_DEFAULT_TOP, messages.ATTENTION_MAX_TOP))

    def test_as_opcoes_e_os_caminhos_valem_como_pedidos(self) -> None:
        self.assertEqual(AttentionOptions(module="core", top=5, signal="cycle"), self._parse(attention={"module": "core", "top": 5, "signal": "cycle"}).graph_attention)
        files = self._parse(paths=["a.ts", "b.ts", "a.ts"], attention={"top": 2})
        self.assertEqual(("a.ts", "b.ts"), files.graph_paths)
        self.assertEqual(AttentionOptions(top=2), files.graph_attention)

    def test_entradas_invalidas_sao_recusadas_antes_de_chegar_ao_indice(self) -> None:
        invalid = {
            "top zero": {"attention": {"top": 0}},
            "top acima do teto": {"attention": {"top": 201}},
            "top em texto": {"attention": {"top": "30"}},
            "top booleano": {"attention": {"top": True}},
            "top fracionario": {"attention": {"top": 2.5}},
            "sinal desconhecido": {"attention": {"signal": "probabilidade"}},
            "sinal que nao e texto": {"attention": {"signal": 3}},
            "modulo que nao e texto": {"attention": {"module": 3}},
            "modulo longo demais": {"attention": {"module": "m" * 201}},
            "modulo e arquivos juntos": {"paths": ["a.ts"], "attention": {"module": "core"}},
            "campo a mais": {"attention": {"top": 3, "texto": "livre"}},
            "opcoes nulas": {"attention": None},
            "opcoes em lista": {"attention": []},
            "arquivo fora do projeto": {"paths": ["../fora.ts"]},
            "pasta do projeto": {"root": "C:/p"},
        }
        for name, body in invalid.items():
            with self.subTest(name), self.assertRaises(ContractError):
                self._parse(**body)

    def test_opcoes_de_atencao_so_valem_na_operacao_attention(self) -> None:
        with self.assertRaises(ContractError):
            parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "q", "knowledgeRoot": "x", "limit": 1,
                          "graph": {"op": "dependents", "paths": ["a"], "attention": {"top": 3}}})

    def test_as_outras_operacoes_nao_ganham_opcoes_de_atencao(self) -> None:
        request = parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "q", "knowledgeRoot": "x", "limit": 1,
                                "graph": {"op": "reach", "paths": ["a"]}})

        self.assertIsNone(request.graph_attention)


class ContractAgreementTests(unittest.TestCase):
    def test_o_schema_diz_o_mesmo_que_o_contrato(self) -> None:
        schema = json.loads(_SCHEMA.read_text(encoding="utf-8"))["properties"]["graph"]["properties"]
        options = schema["attention"]["properties"]

        self.assertIn("attention", schema["op"]["enum"])
        self.assertEqual(messages.ATTENTION_MAX_TOP, options["top"]["maximum"])
        self.assertEqual(list(messages.ATTENTION_SIGNALS), options["signal"]["enum"])
        self.assertEqual(messages.ATTENTION_MAX_MODULE, options["module"]["maxLength"])
        self.assertEqual(sorted(messages.GRAPH_OPS), sorted(schema["op"]["enum"]))

    def test_toda_operacao_do_contrato_tem_uma_entrada_na_tabela_do_lookup(self) -> None:
        self.assertEqual(sorted(messages.GRAPH_OPS), sorted(lookup._GRAPH_OPERATIONS))


if __name__ == "__main__":
    unittest.main()
