"""Os caminhos entre dois arquivos, o sentido de saída da travessia e os ciclos que passam por um arquivo, pelo índice de verdade: ``index.sync`` seguido de
``lookup`` com ``graph.op`` ``reach``, ``between`` e ``cycles``."""

import json
import tempfile
import unittest
from pathlib import Path

import _paths  # noqa: F401
from support_analysis import source

from contracts import messages
from contracts.messages import BetweenOptions, ContractError, ReachOptions, parse_search
from knowledge import index as rag
from knowledge import lookup
from knowledge.analysis import blind_spots, traversal

PROJECT = "p-dddddddddddd"

# a -> b -> c -> d é o caminho longo; a -> e -> d é o curto. d não depende de ninguém. ring1 <-> ring2 é um ciclo que usa d.
SOURCES = [
    ("src/a.ts", "import { b } from './b';\nimport { e } from './e';\nexport const a = [b, e];\n"),
    ("src/b.ts", "import { c } from './c';\nexport const b = c;\n"),
    ("src/c.ts", "import { d } from './d';\nexport const c = d;\n"),
    ("src/e.ts", "import { d } from './d';\nexport const e = d;\n"),
    ("src/d.ts", "export const d = 1;\n"),
    ("src/lone.ts", "export const lone = 1;\n"),
    ("src/ring1.ts", "import { ring2 } from './ring2';\nimport { d } from './d';\nexport const ring1 = [ring2, d];\n"),
    ("src/ring2.ts", "import { ring1 } from './ring1';\nexport const ring2 = ring1;\n"),
    ("src/x.ts", "export const x = 1;\n"),
    ("src/x.tsx", "export const x = 2;\n"),
    ("src/amb.ts", "import { x } from './x';\nexport const amb = x;\n"),
    ("src/behind.ts", "import { amb } from './amb';\nexport const behind = amb;\n"),
]


class _Index(unittest.TestCase):
    def setUp(self) -> None:
        self._root = tempfile.TemporaryDirectory()
        self.addCleanup(self._root.cleanup)
        self.root = self._root.name
        rag.sync(self.root, PROJECT, [source(path, text) for path, text in SOURCES])

    def _ask(self, op: str, *paths: str, project_root: str = "", **options) -> dict:
        body: dict = {"op": op, "paths": list(paths)}
        if options:
            body[op] = options
        if project_root:
            body["root"] = project_root
        request = parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "q", "knowledgeRoot": self.root, "limit": 1, "graph": body})
        reply = lookup.lookup(request)
        self.assertTrue(reply["indexed"])
        return reply["graph"][op]


class DirectionTests(_Index):
    def test_sem_direction_a_resposta_nao_tem_campo_novo(self) -> None:
        found = self._ask("reach", "src/d.ts", depth=2)

        self.assertEqual(
            {"graphRevision", "generatedAt", "depth", "seeds", "affected", "tests", "cut", "blindSpots", "stale", "limitations"}, set(found))
        explicit = self._ask("reach", "src/d.ts", depth=2, direction="in")
        self.assertEqual({key: value for key, value in found.items() if key != "generatedAt"}, {key: value for key, value in explicit.items() if key != "generatedAt"})

    def test_out_traz_de_quem_o_arquivo_depende_com_o_caminho_e_a_evidencia(self) -> None:
        found = self._ask("reach", "src/a.ts", depth=6, direction="out")

        self.assertEqual("out", found["direction"])
        self.assertEqual([], found["affected"])
        by_file = {item["file"]: item for item in found["dependencies"]}
        self.assertEqual({"src/b.ts": 1, "src/e.ts": 1, "src/c.ts": 2, "src/d.ts": 2}, {file: item["distance"] for file, item in by_file.items()})
        self.assertEqual(["src/a.ts", "src/e.ts", "src/d.ts"], by_file["src/d.ts"]["path"])
        self.assertEqual({"file": "src/a.ts", "startLine": 2, "endLine": 2}, by_file["src/e.ts"]["evidence"][0])
        self.assertIn(blind_spots.EXTERNAL_DEPENDENCIES, [spot["kind"] for spot in found["blindSpots"]])

    def test_both_sao_duas_travessias_e_nao_um_passeio_sem_direcao(self) -> None:
        found = self._ask("reach", "src/c.ts", depth=6, direction="both")

        self.assertEqual({"src/b.ts", "src/a.ts"}, {item["file"] for item in found["affected"]})
        self.assertEqual({"src/d.ts"}, {item["file"] for item in found["dependencies"]})

    def test_os_tetos_de_saida_contam_o_que_cortaram_a_parte(self) -> None:
        found = self._ask("reach", "src/a.ts", depth=2, direction="out", maxPerDepth=1)

        self.assertEqual(2, len(found["dependencies"]))
        self.assertEqual(0, found["cut"]["omitted"])
        self.assertEqual([{"depth": 1, "omitted": 1}], found["dependenciesCut"]["byDepth"][:1])

    def test_a_chave_ambigua_na_saida_sai_como_possivel_com_os_candidatos(self) -> None:
        found = self._ask("reach", "src/behind.ts", depth=6, direction="out")

        by_file = {item["file"]: item for item in found["dependencies"]}
        self.assertEqual({"src/amb.ts", "src/x.ts", "src/x.tsx"}, set(by_file))
        self.assertEqual("possible", by_file["src/x.ts"]["strength"])
        self.assertEqual(2, by_file["src/x.ts"]["candidatesTotal"])
        self.assertIn(blind_spots.AMBIGUOUS_EDGES, [spot["kind"] for spot in found["blindSpots"]])

    def test_sem_indice_o_sentido_de_saida_responde_vazio_com_o_motivo(self) -> None:
        with tempfile.TemporaryDirectory() as empty:
            request = parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "q", "knowledgeRoot": empty, "limit": 1,
                                    "graph": {"op": "reach", "paths": ["src/a.ts"], "reach": {"direction": "both"}}})
            found = lookup.lookup(request)["graph"]["reach"]

        self.assertEqual(([], []), (found["affected"], found["dependencies"]))
        self.assertIn(blind_spots.NOT_INDEXED, [spot["kind"] for spot in found["blindSpots"]])


class BetweenTests(_Index):
    def test_o_menor_caminho_vem_primeiro_e_o_de_um_salto_a_mais_depois(self) -> None:
        found = self._ask("between", "src/a.ts", "src/d.ts")

        self.assertEqual(2, found["shortest"])
        self.assertEqual(
            [["src/a.ts", "src/e.ts", "src/d.ts"], ["src/a.ts", "src/b.ts", "src/c.ts", "src/d.ts"]], [path["files"] for path in found["paths"]])
        self.assertEqual({"out"}, {path["direction"] for path in found["paths"]})

    def test_cada_elo_traz_classe_e_evidencia(self) -> None:
        link = self._ask("between", "src/a.ts", "src/d.ts")["paths"][0]["links"][0]

        self.assertEqual(("src/a.ts", "src/e.ts", "imports", "extracted"), (link["source"], link["target"], link["kind"], link["confidence"]))
        self.assertEqual({"file": "src/a.ts", "startLine": 2, "endLine": 2}, link["evidence"])

    def test_a_folga_zero_deixa_so_os_mais_curtos(self) -> None:
        found = self._ask("between", "src/a.ts", "src/d.ts", slack=0)

        self.assertEqual([2], [path["length"] for path in found["paths"]])

    def test_o_sentido_contrario_e_in_e_a_lista_segue_quem_depende(self) -> None:
        found = self._ask("between", "src/d.ts", "src/a.ts")

        self.assertEqual({"in"}, {path["direction"] for path in found["paths"]})
        self.assertEqual("src/a.ts", found["paths"][0]["files"][0])
        self.assertEqual([], self._ask("between", "src/d.ts", "src/a.ts", direction="out")["paths"])

    def test_sem_caminho_a_lista_vem_vazia_com_os_pontos_cegos(self) -> None:
        found = self._ask("between", "src/a.ts", "src/lone.ts")

        self.assertEqual(([], None), (found["paths"], found["shortest"]))
        kinds = [spot["kind"] for spot in found["blindSpots"]]
        self.assertIn(blind_spots.NO_KNOWN_PATH, kinds)
        self.assertIn(blind_spots.APPROXIMATION, kinds)
        self.assertTrue(found["limitations"])

    def test_a_profundidade_pedida_limita_a_busca(self) -> None:
        self.assertEqual([], self._ask("between", "src/a.ts", "src/d.ts", maxDepth=1)["paths"])

    def test_o_teto_de_caminhos_conta_o_que_ficou_de_fora(self) -> None:
        found = self._ask("between", "src/a.ts", "src/d.ts", maxPaths=1)

        self.assertEqual(1, len(found["paths"]))
        self.assertEqual(1, found["cut"]["paths"])

    def test_uma_chave_ambigua_so_vale_como_ultimo_elo(self) -> None:
        near = self._ask("between", "src/amb.ts", "src/x.ts")
        far = self._ask("between", "src/behind.ts", "src/x.tsx")

        self.assertEqual("possible", near["paths"][0]["strength"])
        self.assertEqual(2, near["paths"][0]["links"][0]["candidatesTotal"])
        self.assertEqual(["src/behind.ts", "src/amb.ts", "src/x.tsx"], far["paths"][0]["files"])
        self.assertEqual([], self._ask("between", "src/x.ts", "src/behind.ts", direction="out")["paths"])

    def test_arquivo_fora_do_indice_sai_dito_e_nada_e_procurado(self) -> None:
        found = self._ask("between", "src/a.ts", "nao/existe.ts")

        self.assertEqual("notIndexed", found["target"]["state"])
        self.assertEqual([], found["paths"])
        self.assertIn(blind_spots.NOT_INDEXED, [spot["kind"] for spot in found["blindSpots"]])

    def test_o_disco_diz_o_que_mudou_no_trecho_do_caminho(self) -> None:
        with tempfile.TemporaryDirectory() as project:
            for path, text in SOURCES:
                target = Path(project, path)
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes((("// topo\nimport { z } from './z';\n" + text) if path == "src/e.ts" else text).encode("utf-8"))
            found = self._ask("between", "src/a.ts", "src/d.ts", project_root=project)

        self.assertEqual({"checked": True, "files": ["src/e.ts"]}, found["stale"])

    def test_nada_e_probabilidade(self) -> None:
        found = self._ask("between", "src/a.ts", "src/d.ts")

        text = json.dumps(found).lower()
        for word in ("probabilit", "score", "likelihood", "chance"):
            self.assertNotIn(word, text)
        self.assertNotIn(".", json.dumps([path["length"] for path in found["paths"]]))


class CyclesTests(_Index):
    def test_so_os_grupos_que_passam_pelo_arquivo_com_o_ciclo_que_sai_dele(self) -> None:
        found = self._ask("cycles", "src/ring2.ts")

        self.assertEqual(1, found["cycles"]["total"])
        component = found["cycles"]["components"][0]
        self.assertEqual(2, component["size"])
        self.assertEqual(["src/ring2.ts", "src/ring1.ts"], component["example"])
        self.assertTrue(found["blindSpots"])

    def test_quem_nao_esta_em_ciclo_nao_traz_nenhum(self) -> None:
        self.assertEqual(0, self._ask("cycles", "src/d.ts")["cycles"]["total"])

    def test_a_segunda_pergunta_le_o_que_foi_guardado(self) -> None:
        first = self._ask("cycles", "src/ring1.ts")
        second = self._ask("cycles", "src/ring2.ts")

        self.assertEqual(first["graphRevision"], second["graphRevision"])
        self.assertEqual(["src/ring2.ts", "src/ring1.ts"], second["cycles"]["components"][0]["example"])


class RequestValidationTests(unittest.TestCase):
    def _parse(self, graph_body: dict) -> messages.SearchRequest:
        return parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "q", "knowledgeRoot": "x", "limit": 1, "graph": graph_body})

    def test_os_padroes_do_contrato(self) -> None:
        self.assertEqual(BetweenOptions(), self._parse({"op": "between", "paths": ["a", "b"]}).graph_between)
        self.assertEqual("in", ReachOptions().direction)

    def test_entradas_invalidas_sao_recusadas(self) -> None:
        invalid = {
            "um arquivo so": {"op": "between", "paths": ["a"]},
            "o mesmo arquivo": {"op": "between", "paths": ["a", "a"]},
            "tres arquivos": {"op": "between", "paths": ["a", "b", "c"]},
            "sentido desconhecido": {"op": "between", "paths": ["a", "b"], "between": {"direction": "up"}},
            "profundidade acima": {"op": "between", "paths": ["a", "b"], "between": {"maxDepth": 7}},
            "folga acima": {"op": "between", "paths": ["a", "b"], "between": {"slack": 3}},
            "teto zero": {"op": "between", "paths": ["a", "b"], "between": {"maxPaths": 0}},
            "campo a mais": {"op": "between", "paths": ["a", "b"], "between": {"depth": 2}},
            "opcoes em outra operacao": {"op": "reach", "paths": ["a"], "between": {}},
            "ciclos sem arquivo": {"op": "cycles"},
            "sentido do reach": {"op": "reach", "paths": ["a"], "reach": {"direction": "up"}},
        }
        for name, body in invalid.items():
            with self.subTest(name), self.assertRaises(ContractError):
                self._parse(body)

    def test_o_schema_diz_o_mesmo_que_o_contrato(self) -> None:
        schema = Path(__file__).resolve().parents[2] / "contracts" / "schemas" / "intelligence" / "ai.knowledge.search.v1.schema.json"
        graph = json.loads(schema.read_text(encoding="utf-8"))["properties"]["graph"]["properties"]

        self.assertEqual(list(messages.REACH_DIRECTIONS), graph["reach"]["properties"]["direction"]["enum"])
        options = graph["between"]["properties"]
        self.assertEqual(messages.REACH_MAX_DEPTH, options["maxDepth"]["maximum"])
        self.assertEqual(messages.BETWEEN_MAX_SLACK, options["slack"]["maximum"])
        self.assertEqual(messages.BETWEEN_MAX_PATHS, options["maxPaths"]["maximum"])


class TraversalOptionTests(unittest.TestCase):
    def test_para_no_salto_em_que_acha_o_destino_mais_a_folga(self) -> None:
        chain = {str(number): [messages_edge(str(number), str(number + 1))] for number in range(6)}

        found = traversal.walk(["0"], lambda file: chain.get(file, []), depth=6, max_per_depth=10, max_total=10, far=traversal.target_of, until="2", slack=1)

        self.assertEqual(["1", "2", "3"], [item.file for item in found.reached])


def messages_edge(source_file: str, target: str):
    from knowledge.analysis.records import Edge

    return Edge(source_file, target, "imports", "extracted")


if __name__ == "__main__":
    unittest.main()
