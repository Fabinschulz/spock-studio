"""O impacto transitivo pelo índice de verdade: ``index.sync`` de um projeto de vários níveis, ``lookup`` com ``graph.op = reach``, a validação do pedido e a
compatibilidade com o que ``users`` devolve hoje (a profundidade 1 reproduz todos os dependentes diretos)."""

import json
import tempfile
import unittest
from pathlib import Path

import _paths  # noqa: F401
from support_analysis import source

from contracts import messages
from contracts.messages import ContractError, ReachOptions, parse_search
from evaluations import relations
from evaluations.project_recall import project_sources, revision_exists
from knowledge import graph, lookup, revisions
from knowledge import index as rag
from knowledge.analysis import blind_spots, reach, strength, traversal

PROJECT = "p-cccccccccccc"
_ROOT = Path(__file__).resolve().parents[2]
_SCHEMA = _ROOT / "contracts" / "schemas" / "intelligence" / "ai.knowledge.search.v1.schema.json"

SOURCES = [
    ("src/core.ts", "export const core = 1;\n"),
    ("src/a.ts", "import { core } from './core';\nexport const a = core;\n"),
    ("src/b.ts", "import { a } from './a';\nexport const b = a;\n"),
    ("src/c.ts", "import { b } from './b';\nexport const c = b;\n"),
    ("src/d.ts", "import { c } from './c';\nexport const d = c;\n"),
    ("tests/a.test.ts", "import { a } from '../src/a';\nit('a', () => a);\n"),
    ("src/x.ts", "export const x = 1;\n"),
    ("src/x.tsx", "export const x = 2;\n"),
    ("src/amb.ts", "import { x } from './x';\nexport const amb = x;\n"),
    ("src/after.ts", "import { amb } from './amb';\nexport const after = amb;\n"),
    ("Loja/Pedido.cs", "namespace Loja;\npublic class Pedido { }\n"),
    ("Loja/Fecha.cs", "namespace Loja;\npublic class Fecha { private Pedido _p; }\n"),
    ("Loja/Relatorio.cs", "namespace Loja;\npublic class Relatorio { private Fecha _f; }\n"),
    ("legado/util.go", "package main\n\nfunc Util() {}\n"),
]


def _request(*paths: str, root: str, project_root: str = "", **options) -> messages.SearchRequest:
    graph_body: dict = {"op": "reach", "paths": list(paths)}
    if options:
        graph_body["reach"] = options
    if project_root:
        graph_body["root"] = project_root
    return parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "alcance", "knowledgeRoot": root, "limit": 1, "graph": graph_body})


def _numbers(value, found=None) -> list[tuple[str, object]]:
    """Todo número que a resposta carrega, com a chave que o guarda."""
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
        rag.sync(self.root, PROJECT, [source(path, text) for path, text in SOURCES])

    def _reach(self, *paths: str, project_root: str = "", **options) -> dict:
        reply = lookup.lookup(_request(*paths, root=self.root, project_root=project_root, **options))
        self.assertTrue(reply["indexed"])
        self.assertEqual([], reply["hits"])
        return reply["graph"]["reach"]


class ReachTests(_Index):
    def test_cada_salto_traz_quem_depende_do_anterior_com_o_caminho(self) -> None:
        found = self._reach("src/core.ts", depth=6)

        by_file = {item["file"]: item for item in found["affected"]}
        self.assertEqual({"src/a.ts": 1, "tests/a.test.ts": 2, "src/b.ts": 2, "src/c.ts": 3, "src/d.ts": 4}, {file: item["distance"] for file, item in by_file.items()})
        self.assertEqual(["src/core.ts", "src/a.ts", "src/b.ts", "src/c.ts"], by_file["src/c.ts"]["path"])
        self.assertEqual(6, found["depth"])

    def test_o_padrao_e_a_profundidade_3(self) -> None:
        found = self._reach("src/core.ts")

        self.assertEqual(3, found["depth"])
        self.assertEqual({"src/a.ts", "src/b.ts", "src/c.ts", "tests/a.test.ts"}, {item["file"] for item in found["affected"]})

    def test_a_profundidade_pedida_limita_a_travessia(self) -> None:
        self.assertEqual(["src/a.ts"], [item["file"] for item in self._reach("src/core.ts", depth=1)["affected"]])

    def test_import_explicito_e_forte_e_a_evidencia_tem_arquivo_e_linhas(self) -> None:
        item = self._reach("src/core.ts", depth=1)["affected"][0]

        self.assertEqual(("strong", "extracted", "imports"), (item["strength"], item["pathConfidence"], item["kind"]))
        self.assertEqual([{"file": "src/a.ts", "startLine": 1, "endLine": 1}], item["evidence"])

    def test_uso_de_tipo_por_nome_rebaixa_o_caminho_para_provavel(self) -> None:
        found = self._reach("Loja/Pedido.cs")

        by_file = {item["file"]: item for item in found["affected"]}
        self.assertEqual(("probable", "inferred", "uses", 1), tuple(by_file["Loja/Fecha.cs"][key] for key in ("strength", "pathConfidence", "kind", "distance")))
        self.assertEqual(("probable", 2), (by_file["Loja/Relatorio.cs"]["strength"], by_file["Loja/Relatorio.cs"]["distance"]))

    def test_um_caminho_misto_vale_a_menor_classe(self) -> None:
        rag.sync(self.root, PROJECT, [source(path, text) for path, text in SOURCES]
                 + [source("web/Tela.cs", "using Loja;\nnamespace Web;\npublic class Tela { private Relatorio _r; }\n")])

        by_file = {item["file"]: item for item in self._reach("Loja/Pedido.cs")["affected"]}

        self.assertEqual(("probable", 3), (by_file["web/Tela.cs"]["strength"], by_file["web/Tela.cs"]["distance"]))

    def test_chave_ambigua_sai_como_possivel_com_os_candidatos_e_nao_leva_adiante(self) -> None:
        found = self._reach("src/x.ts")

        self.assertEqual(["src/amb.ts"], [item["file"] for item in found["affected"]])
        item = found["affected"][0]
        self.assertEqual(("possible", "ambiguous"), (item["strength"], item["pathConfidence"]))
        self.assertEqual((["src/x.ts", "src/x.tsx"], 2), (item["candidates"], item["candidatesTotal"]))
        self.assertIn(blind_spots.AMBIGUOUS_EDGES, [spot["kind"] for spot in found["blindSpots"]])

    def test_os_testes_alcancados_saem_direct_ou_transitive(self) -> None:
        self.assertEqual([{"file": "tests/a.test.ts", "reason": "direct", "strength": "strong"}], self._reach("src/a.ts")["tests"])
        self.assertEqual("transitive", self._reach("src/core.ts")["tests"][0]["reason"])

    def test_filtros_de_tipo_e_de_confianca(self) -> None:
        self.assertEqual([], self._reach("Loja/Pedido.cs", minConfidence="extracted")["affected"])
        self.assertEqual({"src/a.ts", "src/b.ts", "src/c.ts"}, {item["file"] for item in self._reach("src/core.ts", kinds=["imports"])["affected"]})
        self.assertEqual(["tests/a.test.ts"], [item["file"] for item in self._reach("src/a.ts", kinds=["tests"])["affected"]])

    def test_varias_sementes_numa_so_resposta(self) -> None:
        found = self._reach("Loja/Pedido.cs", "src/core.ts", depth=1)

        self.assertEqual({"Loja/Fecha.cs", "src/a.ts"}, {item["file"] for item in found["affected"]})
        self.assertEqual(["src/core.ts", "Loja/Pedido.cs"], sorted([seed["file"] for seed in found["seeds"]], key=lambda name: name != "src/core.ts"))

    def test_os_tetos_cortam_e_a_resposta_conta_o_que_cortou(self) -> None:
        many = [source(f"src/p{n:03d}.ts", "import { core } from './core';\n") for n in range(12)]
        rag.sync(self.root, PROJECT, [source(path, text) for path, text in SOURCES] + many)

        found = self._reach("src/core.ts", depth=1, maxPerDepth=5)

        self.assertEqual(5, len(found["affected"]))
        self.assertEqual({"byDepth": [{"depth": 1, "omitted": 8}], "byTotal": 0, "omitted": 8}, found["cut"])
        capped = self._reach("src/core.ts", depth=3, maxTotal=4)
        self.assertEqual((4, 0, capped["cut"]["omitted"]), (len(capped["affected"]), len(capped["cut"]["byDepth"]), capped["cut"]["byTotal"]))
        self.assertGreater(capped["cut"]["byTotal"], 0)

    def test_dependentes_que_o_indice_cortou_viram_ponto_cego(self) -> None:
        many = [source(f"src/q{n:03d}.ts", "import { core } from './core';\n") for n in range(graph.MAX_INCOMING + 5)]
        rag.sync(self.root, PROJECT, [source(path, text) for path, text in SOURCES] + many)

        found = self._reach("src/core.ts", depth=1, maxPerDepth=1000, maxTotal=2000)

        cut = [spot for spot in found["blindSpots"] if spot["kind"] == blind_spots.DEPENDENTS_CUT]
        self.assertEqual(["src/core.ts"], [spot["where"] for spot in cut])

    def test_a_revisao_do_grafo_e_a_do_indice(self) -> None:
        self.assertEqual(revisions.current(self.root, PROJECT)["revision"], self._reach("src/core.ts")["graphRevision"])


class BlindSpotsAlwaysTests(_Index):
    def test_toda_resposta_traz_pontos_cegos_mesmo_sem_nenhum_alcancado(self) -> None:
        for paths in (("src/d.ts",), ("nao/existe.ts",), ("src/core.ts",), ("legado/util.go",)):
            with self.subTest(paths=paths):
                found = self._reach(*paths)
                self.assertTrue(found["blindSpots"])
                self.assertIn(blind_spots.APPROXIMATION, [spot["kind"] for spot in found["blindSpots"]])
                self.assertTrue(found["limitations"])

    def test_semente_fora_do_indice_e_semente_sem_extrator_sao_ditas(self) -> None:
        found = self._reach("nao/existe.ts", "legado/util.go")

        self.assertEqual({"nao/existe.ts": "notIndexed", "legado/util.go": "unmapped"}, {seed["file"]: seed["state"] for seed in found["seeds"]})
        kinds = {spot["kind"]: spot["where"] for spot in found["blindSpots"]}
        self.assertEqual("nao/existe.ts", kinds[blind_spots.NOT_INDEXED])
        self.assertEqual("legado/util.go", kinds[blind_spots.NO_EXTRACTOR])
        self.assertIn(blind_spots.UNMAPPED_LANGUAGES, kinds)

    def test_sem_indice_a_resposta_diz_que_nada_foi_procurado(self) -> None:
        with tempfile.TemporaryDirectory() as empty:
            found = lookup.lookup(_request("src/a.ts", root=empty))["graph"]["reach"]

        self.assertEqual(([], None), (found["affected"], found["graphRevision"]))
        self.assertEqual("notIndexed", found["seeds"][0]["state"])
        self.assertIn(blind_spots.NOT_INDEXED, [spot["kind"] for spot in found["blindSpots"]])


class NoProbabilityTests(_Index):
    def test_a_saida_nao_tem_campo_numerico_de_probabilidade(self) -> None:
        for paths in (("src/core.ts",), ("Loja/Pedido.cs",), ("src/x.ts",), ("nao/existe.ts",)):
            with self.subTest(paths=paths):
                found = self._reach(*paths)
                self.assertEqual([], [(key, number) for key, number in _numbers(found) if isinstance(number, float)])
                text = json.dumps(found).lower()
                for word in ("probabilit", "score", "likelihood", "chance"):
                    self.assertNotIn(word, text)

    def test_cada_numero_e_contagem_distancia_ou_linha(self) -> None:
        found = self._reach("src/core.ts", depth=6)

        allowed = {"graphRevision", "depth", "distance", "startLine", "endLine", "candidatesTotal", "byTotal", "omitted"}
        self.assertTrue({key for key, _ in _numbers(found)} <= allowed, {key for key, _ in _numbers(found)} - allowed)

    def test_a_forca_so_tem_as_tres_faixas(self) -> None:
        bands = {item["strength"] for paths in (("src/core.ts",), ("Loja/Pedido.cs",), ("src/x.ts",)) for item in self._reach(*paths)["affected"]}

        self.assertEqual(set(strength.STRENGTHS), bands)


class StaleTests(_Index):
    def _write(self, folder: str, overrides: dict[str, str] | None = None) -> None:
        for path, text in SOURCES:
            target = Path(folder, path)
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(((overrides or {}).get(path, text)).encode("utf-8"))

    def test_sem_a_pasta_do_projeto_nada_e_lido_e_a_resposta_diz_que_nao_conferiu(self) -> None:
        found = self._reach("src/core.ts")

        self.assertEqual({"checked": False, "files": []}, found["stale"])
        self.assertIn(blind_spots.STALE_UNCHECKED, [spot["kind"] for spot in found["blindSpots"]])

    def test_arquivos_iguais_ao_indexado_nao_sao_velhos(self) -> None:
        with tempfile.TemporaryDirectory() as project:
            self._write(project)
            found = self._reach("src/core.ts", project_root=project)

        self.assertEqual({"checked": True, "files": []}, found["stale"])
        self.assertNotIn(blind_spots.STALE_UNCHECKED, [spot["kind"] for spot in found["blindSpots"]])

    def test_arquivo_que_mudou_no_trecho_da_aresta_sai_como_velho(self) -> None:
        with tempfile.TemporaryDirectory() as project:
            self._write(project, {"src/b.ts": "// nova linha no topo\nimport { z } from './z';\nexport const b = z;\n"})
            found = self._reach("src/core.ts", project_root=project)

        self.assertEqual(["src/b.ts"], found["stale"]["files"])
        self.assertEqual(["src/b.ts"], [spot["where"] for spot in found["blindSpots"] if spot["kind"] == blind_spots.STALE_MAP])


class CompatibilityTests(unittest.TestCase):
    """A profundidade 1 reproduz todos os dependentes diretos que ``graph.users`` devolve, com o mesmo tipo de relação."""

    def _check(self, root: str, paths: list[str]) -> int:
        checked = 0
        for path in paths:
            expected = {item["path"]: item["kind"] for item in graph.users(root, PROJECT, [path])[path]["dependents"]}
            found = reach.reach(root, PROJECT, [path], ReachOptions(depth=1, max_per_depth=1000, max_total=2000))
            self.assertEqual(expected, {item["file"]: item["kind"] for item in found["affected"]}, path)
            self.assertEqual(0, found["cut"]["omitted"], path)
            checked += len(expected)
        return checked

    def test_no_projeto_do_teste_para_todo_arquivo(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [source(path, text) for path, text in SOURCES])
            self.assertGreater(self._check(root, [path for path, _ in SOURCES]), 5)

    def test_no_corpus_da_regua(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            sources = relations.corpus_sources()
            rag.sync(root, PROJECT, sources)
            self.assertGreater(self._check(root, [item["path"] for item in sources]), 50)

    def test_ambiguas_aparecem_na_profundidade_1_como_no_users(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [source(path, text) for path, text in SOURCES])
            found = reach.reach(root, PROJECT, ["src/x.tsx"], ReachOptions(depth=1))

        self.assertEqual(["src/amb.ts"], [item["file"] for item in found["affected"]])


def _pinned_revision_available() -> bool:
    revision = json.loads(relations._DATASET.read_text(encoding="utf-8")).get("revision")
    return bool(revision) and (_ROOT / ".git").exists() and revision_exists(_ROOT, revision)


@unittest.skipUnless(_pinned_revision_available(), "a revisão fixada do gabarito não existe neste clone (clone raso)")
class RepositoryCompatibilityTests(CompatibilityTests):
    def test_no_proprio_repositorio_numa_amostra_de_arquivos(self) -> None:
        revision = json.loads(relations._DATASET.read_text(encoding="utf-8"))["revision"]
        with tempfile.TemporaryDirectory() as root:
            sources = project_sources(_ROOT, rev=revision)
            rag.sync(root, PROJECT, sources)
            paths = sorted(item["path"] for item in sources)
            counts = {path: len(graph.users(root, PROJECT, [path])[path]["dependents"]) for path in paths[::7]}
            hubs = sorted(counts, key=lambda path: (-counts[path], path))[:15]
            self.assertGreater(self._check(root, sorted(set(hubs + paths[::41]))), 200)

    # Estes dois já rodam na classe pai e não precisam repetir contra o repositório.
    test_no_projeto_do_teste_para_todo_arquivo = None
    test_no_corpus_da_regua = None
    test_ambiguas_aparecem_na_profundidade_1_como_no_users = None


class RequestValidationTests(unittest.TestCase):
    def _parse(self, **graph_body) -> messages.SearchRequest:
        return parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "q", "knowledgeRoot": "x", "limit": 1,
                             "graph": {"op": "reach", "paths": ["src/a.ts"], **graph_body}})

    def test_sem_opcoes_valem_os_padroes_do_contrato(self) -> None:
        request = self._parse()

        self.assertEqual(("reach", ("src/a.ts",)), (request.graph_op, request.graph_paths))
        self.assertEqual(ReachOptions(), request.graph_reach)
        self.assertEqual((3, 6), (messages.REACH_DEFAULT_DEPTH, messages.REACH_MAX_DEPTH))

    def test_as_opcoes_valem_como_pedidas(self) -> None:
        request = self._parse(root="C:/p", reach={"depth": 6, "kinds": ["tests", "imports", "tests"], "minConfidence": "extracted", "maxPerDepth": 7, "maxTotal": 9})

        self.assertEqual(ReachOptions(depth=6, kinds=("tests", "imports"), min_confidence="extracted", max_per_depth=7, max_total=9), request.graph_reach)
        self.assertEqual("C:/p", request.graph_root)

    def test_entradas_invalidas_sao_recusadas_antes_de_chegar_ao_indice(self) -> None:
        invalid = {
            "profundidade zero": {"reach": {"depth": 0}},
            "profundidade acima do teto": {"reach": {"depth": 7}},
            "profundidade em texto": {"reach": {"depth": "3"}},
            "profundidade booleana": {"reach": {"depth": True}},
            "profundidade fracionaria": {"reach": {"depth": 2.5}},
            "tipos vazios": {"reach": {"kinds": []}},
            "tipo desconhecido": {"reach": {"kinds": ["imports", "calls"]}},
            "tipos fora de lista": {"reach": {"kinds": "imports"}},
            "piso desconhecido": {"reach": {"minConfidence": "ambiguous"}},
            "piso que nao e texto": {"reach": {"minConfidence": 0}},
            "teto por salto zero": {"reach": {"maxPerDepth": 0}},
            "teto por salto acima": {"reach": {"maxPerDepth": 1001}},
            "teto total acima": {"reach": {"maxTotal": 2001}},
            "campo a mais": {"reach": {"depth": 2, "texto": "livre"}},
            "opcoes nulas": {"reach": None},
            "opcoes em lista": {"reach": []},
            "sem semente": {"paths": []},
            "semente fora do projeto": {"paths": ["../fora.ts"]},
            "semente com barra invertida": {"paths": ["src\\a.ts"]},
        }
        for name, body in invalid.items():
            with self.subTest(name), self.assertRaises(ContractError):
                self._parse(**body)

    def test_opcoes_de_alcance_so_valem_na_operacao_reach(self) -> None:
        with self.assertRaises(ContractError):
            parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "q", "knowledgeRoot": "x", "limit": 1,
                          "graph": {"op": "dependents", "paths": ["a"], "reach": {"depth": 2}}})

    def test_a_pasta_do_projeto_vale_em_neighbors_e_em_reach_e_em_mais_nenhuma(self) -> None:
        base = {"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "q", "knowledgeRoot": "x", "limit": 1}
        for op in ("neighbors", "reach"):
            self.assertEqual("C:/p", parse_search({**base, "graph": {"op": op, "paths": ["a"], "root": "C:/p"}}).graph_root)
        with self.assertRaises(ContractError):
            parse_search({**base, "graph": {"op": "dependents", "paths": ["a"], "root": "C:/p"}})


class ContractAgreementTests(unittest.TestCase):
    """O contrato (que não importa o motor) e o motor falam o mesmo vocabulário e os mesmos limites."""

    def test_o_vocabulario_do_contrato_e_o_da_travessia_e_da_forca(self) -> None:
        self.assertEqual(traversal.RELATIONS, messages.REACH_KINDS)
        self.assertEqual(strength.FLOORS, messages.REACH_FLOORS)

    def test_o_schema_diz_o_mesmo_que_o_contrato(self) -> None:
        options = json.loads(_SCHEMA.read_text(encoding="utf-8"))["properties"]["graph"]["properties"]["reach"]["properties"]

        self.assertEqual(messages.REACH_MAX_DEPTH, options["depth"]["maximum"])
        self.assertEqual(list(messages.REACH_KINDS), options["kinds"]["items"]["enum"])
        self.assertEqual(list(messages.REACH_FLOORS), options["minConfidence"]["enum"])
        self.assertEqual(messages.REACH_MAX_PER_DEPTH, options["maxPerDepth"]["maximum"])
        self.assertEqual(messages.REACH_MAX_TOTAL, options["maxTotal"]["maximum"])

    def test_toda_operacao_do_contrato_tem_uma_entrada_na_tabela_do_lookup(self) -> None:
        self.assertEqual(sorted(messages.GRAPH_OPS), sorted(lookup._GRAPH_OPERATIONS))


if __name__ == "__main__":
    unittest.main()
