import hashlib
import json
import tempfile
import unittest

import _paths  # noqa: F401

from contracts.messages import SEARCH_SCHEMA, parse_search
from evaluations import ide_questions
from evaluations import recall as recall_eval
from knowledge import index, retrieval
from knowledge.lookup import lookup

PROJECT = "p-cccccccccccc"
TRACE_KEYS = {"strategy", "parameters", "rounds", "merge", "results", "candidateScores", "timingsMs"}
ROUND_KEYS = {"kind", "terms", "added", "symbolNames", "symbolStems", "candidates", "dropped", "returned", "timingsMs"}
RESULT_KEYS = {"position", "chunkId", "filePath", "heading", "startLine", "score", "fusion", "passes"}
PASS_KEYS = {"round", "rank", "rrf", "score", "lexical", "symbol", "coverage", "matchedTerms", "weights", "relation"}


def _doc(path: str, text: str) -> dict:
    return {"path": path, "hash": hashlib.sha256(text.encode("utf-8")).hexdigest(), "text": text}


def _impact() -> list[dict]:
    noise = "Mudar a regra de taxa quebra o fluxo. Quem vai mudar isso? O que quebra quando mudar? Quebra e mudar de novo.\n"
    helpers = "".join(f"    public int Auxiliar{n}(int valor) => valor + {n};\n" for n in range(30))
    return [
        _doc("src/TaxaPolicy.cs", "public sealed class TaxaPolicy\n{\n    public decimal Aplicar(decimal valor) => valor * 0.1m;\n}\n"),
        _doc("src/Cobranca.cs", f"public sealed class Cobranca(TaxaPolicy politica)\n{{\n{helpers}    public decimal Total(decimal valor) => valor + politica.Aplicar(valor);\n}}\n"),
        *(_doc(f"docs/nota-{n}.md", f"# Nota {n}\n\n{noise}{noise}") for n in range(1, 9)),
    ]


def _recomputed(step: dict) -> float:
    """A nota de uma rodada refeita das parcelas do rastro, na ordem em que a busca as soma."""
    score = 0.0
    for channel in ("lexical", "symbol"):
        if step[channel] is not None:
            score += step[channel]["rrf"]
    score += step["coverage"]["bonus"]
    score *= step["weights"]["test"]
    score *= step["weights"]["comment"]
    if step["relation"] is not None:
        score += step["relation"]["gain"]
    return round(score, 6)


class TraceInvariants(unittest.TestCase):
    """O que tem de valer para qualquer busca: as contas do rastro fecham com o que a busca devolveu."""

    def check(self, hits: list[dict], trace: dict, label: str) -> None:
        self.assertEqual(set(trace), TRACE_KEYS, label)
        parameters, results = trace["parameters"], trace["results"]
        self.assertEqual([(hit["chunkId"], hit["score"]) for hit in hits], [(item["chunkId"], item["score"]) for item in results], label)
        self.assertEqual([item["position"] for item in results], list(range(1, len(results) + 1)), label)
        self.assertEqual(len({item["chunkId"] for item in results}), len(results), label)
        paths = [item["filePath"] for item in results]
        self.assertTrue(all(paths.count(path) <= parameters["perFile"] for path in paths), label)

        for step in trace["rounds"]:
            self.assertEqual(set(step), ROUND_KEYS, label)
            candidates, dropped = step["candidates"], step["dropped"]
            self.assertLessEqual(candidates["lexical"], parameters["candidatesPerChannel"], label)
            self.assertLessEqual(candidates["symbol"], parameters["candidatesPerChannel"], label)
            self.assertLessEqual(candidates["fused"], candidates["lexical"] + candidates["symbol"], label)
            self.assertGreaterEqual(candidates["fused"], max(candidates["lexical"], candidates["symbol"]), label)
            self.assertEqual(
                candidates["fused"] + candidates["injected"] - dropped["technology"] - dropped["perFile"],
                step["returned"] + dropped["beyondLimit"], label,
            )
            self.assertTrue(all(value >= 0 for value in (*candidates.values(), *dropped.values(), *step["timingsMs"].values())), label)

        scores = trace["candidateScores"]
        self.assertEqual(scores, sorted(scores, reverse=True), label)
        if trace["merge"] is None:
            only = trace["rounds"][0]
            self.assertEqual(len(trace["rounds"]), 1, label)
            self.assertEqual(only["returned"], len(results), label)
            self.assertEqual(len(scores), only["candidates"]["fused"] + only["candidates"]["injected"] - only["dropped"]["technology"], label)
        else:
            merge = trace["merge"]
            self.assertEqual([step["kind"] for step in trace["rounds"]], ["whole", "names"], label)
            self.assertEqual(merge["candidates"] - merge["dropped"]["perFile"] - merge["dropped"]["beyondLimit"], len(results), label)
            self.assertEqual(len(scores), merge["candidates"], label)
            self.assertLessEqual(merge["candidates"], sum(step["returned"] for step in trace["rounds"]), label)

        for item in results:
            self.assertEqual(set(item), RESULT_KEYS, label)
            self.assertIn(item["score"], scores, label)
            self.assertEqual(item["fusion"], "rounds" if trace["merge"] else "channels", label)
            for step in item["passes"]:
                self.assertEqual(set(step), PASS_KEYS, label)
                for channel in ("lexical", "symbol"):
                    if step[channel] is not None:
                        self.assertEqual(step[channel]["rrf"], 1 / (parameters["rrfK"] + step[channel]["rank"]), label)
                if step["lexical"] is not None:
                    self.assertLess(step["lexical"]["bm25"], 0, label)
                if step["symbol"] is not None:
                    self.assertIn(step["symbol"]["tier"], index.SYMBOL_TIERS, label)
                if step["relation"] is not None and "injectedBy" in step["relation"]:
                    # Entrou pelo mapa sem ter casado: não tem canal, cobertura nem peso para explicar.
                    self.assertEqual((step["lexical"], step["symbol"], step["coverage"], step["weights"]), (None, None, None, None), label)
                else:
                    self.assertEqual(_recomputed(step), step["score"], label)
                    self.assertEqual(step["coverage"]["matched"], len(step["matchedTerms"]), label)
            if item["fusion"] == "channels":
                self.assertEqual(len(item["passes"]), 1, label)
                self.assertEqual((item["passes"][0]["score"], item["passes"][0]["rank"], item["passes"][0]["rrf"]), (item["score"], item["position"], None), label)
            else:
                self.assertIn(len(item["passes"]), (1, 2), label)
                self.assertTrue(all(step["rrf"] == 1 / (parameters["rrfK"] + step["rank"]) for step in item["passes"]), label)
                self.assertEqual(round(sum(step["rrf"] for step in item["passes"]), 6), item["score"], label)


class TraceOnEvalSetsTests(TraceInvariants):
    def test_nos_casos_de_recall_a_busca_e_a_mesma_e_as_contas_fecham(self) -> None:
        document = recall_eval.load_dataset()
        with tempfile.TemporaryDirectory() as root:
            for case in document["cases"]:
                sources = case.get("sources") or document["corpora"][case["corpus"]]
                index.sync(root, case["projectId"], [_doc(item["path"], item["text"]) for item in sources])
                for limit in (1, 3, 10):
                    plain = retrieval.search(root, case["projectId"], case["query"], limit)
                    hits, trace = retrieval.search_traced(root, case["projectId"], case["query"], limit)
                    self.assertEqual(plain, hits, case["id"])
                    self.check(hits, trace, f"{case['id']} limite {limit}")

    def test_nas_perguntas_da_ide_a_busca_e_a_mesma_e_as_contas_fecham(self) -> None:
        questions = [case["question"] for case in ide_questions.load_dataset()["cases"] if case["project"] == "shop"]
        variants = ({}, {"mention": False}, {"relations": False}, {"neighbor_boost": 0.25}, {"path_prefixes": ("@decision/", "@knowledge/")})
        seen = {"rounds": 0, "channels": 0, "empty": 0}
        with tempfile.TemporaryDirectory() as root:
            project = ide_questions.build_shop(root, ide_questions.load_manifest(), stale=False)
            for question in [*questions, "ShippingCalculator", "zzzz qqqq termo ausente"]:
                for options in variants:
                    plain = retrieval.search(root, project, question, 5, **options)
                    hits, trace = retrieval.search_traced(root, project, question, 5, **options)
                    self.assertEqual(plain, hits, question)
                    self.check(hits, trace, f"{question} {options}")
                    seen["empty" if not hits else "rounds" if trace["merge"] else "channels"] += 1
        # O conjunto tem de exercitar as duas fusões e a busca vazia, ou o teste acima não prova nada sobre elas.
        self.assertTrue(all(seen.values()), seen)


class TraceTests(TraceInvariants):
    def _index(self, sources: list[dict]) -> str:
        root = tempfile.TemporaryDirectory()
        self.addCleanup(root.cleanup)
        index.sync(root.name, PROJECT, sources)
        return root.name

    def test_o_bm25_do_rastro_e_o_bruto_do_fts_e_a_nota_do_trecho_esconde_o_termo_comum(self) -> None:
        root = self._index([_doc(f"docs/frete-{n}.md", f"# Nota {n}\n\nO frete do pedido {n} sai pela transportadora.\n") for n in range(4)])

        scored = index.lexical_scored(root, PROJECT, "frete")
        _, trace = retrieval.search_traced(root, PROJECT, "frete", 4, expand_query=False)

        # "frete" está em todos os trechos: o IDF do FTS5 vai ao piso e a nota arredondada do trecho vira zero, com o trecho casado.
        self.assertEqual(len(scored), 4)
        self.assertTrue(all(hit["score"] == 0.0 and bm25 < 0 for hit, bm25 in scored), scored)
        self.assertEqual([hit for hit, _ in scored], index.lexical(root, PROJECT, "frete"))
        ranked = sorted((item["passes"][0]["lexical"] for item in trace["results"]), key=lambda channel: channel["rank"])
        self.assertEqual([channel["bm25"] for channel in ranked], [bm25 for _, bm25 in scored])
        self.assertEqual([channel["bm25"] for channel in ranked], sorted(channel["bm25"] for channel in ranked))

    def test_na_fusao_entre_rodadas_o_rastro_guarda_os_canais_de_verdade(self) -> None:
        root = self._index(_impact())

        hits, trace = retrieval.search_traced(root, PROJECT, "Se eu mudar o TaxaPolicy, o que quebra?", 5)

        self.check(hits, trace, "impacto")
        self.assertTrue(trace["strategy"]["mentionRound"])
        self.assertEqual(trace["rounds"][1]["terms"], ["taxapolicy"])
        user = next(item for item in trace["results"] if item["filePath"] == "src/Cobranca.cs")
        label = next(hit["retriever"] for hit in hits if hit["filePath"] == "src/Cobranca.cs")
        # Quem usa a classe só casou pelo texto, nas duas rodadas: o rótulo diz "fused", o rastro diz que não houve símbolo.
        self.assertEqual(label, "fused")
        self.assertEqual([step["round"] for step in user["passes"]], ["whole", "names"])
        self.assertTrue(all(step["symbol"] is None and step["lexical"] is not None for step in user["passes"]))
        declared = next(item for item in trace["results"] if item["filePath"] == "src/TaxaPolicy.cs")
        self.assertEqual(declared["passes"][-1]["symbol"]["tier"], "exact")

    def test_a_pergunta_que_e_so_o_nome_roda_uma_vez_e_conta_o_corte_pelo_limite(self) -> None:
        root = self._index(_impact())

        hits, trace = retrieval.search_traced(root, PROJECT, "TaxaPolicy", 1)

        self.check(hits, trace, "só o nome")
        self.assertFalse(trace["strategy"]["mentionRound"])
        self.assertEqual((len(hits), trace["rounds"][0]["returned"]), (1, 1))
        self.assertEqual(trace["rounds"][0]["dropped"]["beyondLimit"], len(trace["candidateScores"]) - 1)

    def test_o_teto_por_arquivo_aparece_no_que_saiu(self) -> None:
        methods = "".join(f"    public void Cobrar{n}() {{ /* cobranca mensal da assinatura */ }}\n\n" for n in range(6))
        root = self._index([
            _doc("src/Cobranca.cs", f"public class Cobranca\n{{\n{methods}}}\n"),
            _doc("docs/cobranca.md", "# Cobranca\n\nA cobranca mensal da assinatura sai no dia 5.\n"),
        ])

        hits, trace = retrieval.search_traced(root, PROJECT, "cobranca mensal da assinatura", 5)

        self.check(hits, trace, "teto por arquivo")
        only = trace["rounds"][0]
        self.assertEqual([hit["filePath"] for hit in hits].count("src/Cobranca.cs"), retrieval.PER_FILE)
        self.assertGreater(only["dropped"]["perFile"], 0)
        self.assertEqual(only["candidates"]["fused"], len(hits) + only["dropped"]["perFile"] + only["dropped"]["beyondLimit"])

    def test_o_filtro_de_stack_conta_o_que_tirou(self) -> None:
        root = self._index([
            _doc("@reference/catalogo/frontend-angular.md", "---\ntechnologies: angular\n---\n# Referência Angular\n\n## Estado da tela\n\nSignals guardam o estado da tela.\n"),
            _doc("@reference/catalogo/frontend-react.md", "---\ntechnologies: react\n---\n# Referência React\n\n## Estado da tela\n\nTanStack Query guarda o estado do servidor.\n"),
            _doc("docs/estado.md", "# Estado\n\nO estado da tela deste projeto fica no hook useCart.\n"),
        ])

        everything, open_trace = retrieval.search_traced(root, PROJECT, "estado da tela", 10)
        hits, trace = retrieval.search_traced(root, PROJECT, "estado da tela", 10, ["react"])

        self.check(hits, trace, "stack")
        self.assertEqual(open_trace["rounds"][0]["dropped"]["technology"], 0)
        self.assertEqual(trace["rounds"][0]["dropped"]["technology"], len(everything) - len(hits))
        self.assertGreater(trace["rounds"][0]["dropped"]["technology"], 0)

    def test_o_par_do_teste_que_entrou_pelo_mapa_diz_quem_o_puxou(self) -> None:
        root = self._index([
            _doc("src/Loja/Cobranca/Ledger.cs", "namespace Loja.Cobranca;\n\npublic class Ledger\n{\n    public void Post() { }\n}\n"),
            _doc("tests/Loja.Tests/LedgerTests.cs",
                 "using Loja.Cobranca;\n\nnamespace Loja.Tests;\n\npublic class LedgerTests\n{\n"
                 "    public void Estorno_do_boleto_vencido_devolve_o_valor_ao_cliente()\n    {\n        new Ledger().Post();\n    }\n}\n"),
        ])

        hits, trace = retrieval.search_traced(root, PROJECT, "estorno do boleto vencido", 5, expand_query=False)

        self.check(hits, trace, "mapa")
        self.assertEqual(trace["rounds"][0]["candidates"]["injected"], 1)
        pulled = next(item for item in trace["results"] if item["filePath"] == "src/Loja/Cobranca/Ledger.cs")
        seed = next(item for item in trace["results"] if item["filePath"] == "tests/Loja.Tests/LedgerTests.cs")
        self.assertEqual(pulled["passes"][0]["relation"], {"injectedBy": "tests/Loja.Tests/LedgerTests.cs"})
        # As duas notas do rastro já vêm arredondadas em 6 casas: a conta fecha a menos desse arredondamento.
        self.assertAlmostEqual(pulled["score"], seed["score"] * trace["parameters"]["relationFactor"], delta=2e-6)
        self.assertEqual(seed["passes"][0]["weights"], {"test": retrieval.TEST_WEIGHT, "comment": 1.0})

    def test_os_parametros_do_rastro_sao_os_do_codigo(self) -> None:
        root = self._index(_impact())

        _, trace = retrieval.search_traced(root, PROJECT, "regra de taxa", 3, neighbor_boost=0.25)

        self.assertEqual(trace["parameters"], {
            "limit": 3,
            "rrfK": retrieval.RRF_K,
            "candidatesPerChannel": 50,
            "perFile": retrieval.PER_FILE,
            "bm25Weights": {"body": 1.0, "terms": 3.0},
            "coverageWeight": retrieval.COVERAGE_WEIGHT,
            "testWeight": retrieval.TEST_WEIGHT,
            "commentWeight": retrieval.COMMENT_WEIGHT,
            "neighborBoost": 0.25,
            "relationSeeds": retrieval.RELATION_SEEDS,
            "relationFactor": 0.999,
        })
        self.assertEqual(trace["strategy"], {"expansion": True, "mentionRound": False, "relations": True, "scoped": False})
        self.assertEqual(set(trace["rounds"][0]["timingsMs"]), {"expand", "lexical", "symbols", "fuse", "relations"})
        self.assertGreaterEqual(trace["timingsMs"]["total"], max(trace["rounds"][0]["timingsMs"].values()))

    def test_a_expansao_do_glossario_aparece_nos_termos_acrescentados(self) -> None:
        root = self._index([_doc("src/Forecast.cs", "public class ForecastCalculator\n{\n    public int Days() => 3;\n}\n")])

        hits, trace = retrieval.search_traced(root, PROJECT, "Como a previsão de entrega é calculada?", 3)
        _, plain = retrieval.search_traced(root, PROJECT, "Como a previsão de entrega é calculada?", 3, expand_query=False)

        self.assertEqual(trace["rounds"][0]["added"], ["forecast", "forecastcalculator"])
        self.assertEqual(trace["rounds"][0]["symbolStems"], ["forecast", "forecastcalculator"])
        self.assertTrue(set(trace["rounds"][0]["added"]) <= set(trace["rounds"][0]["terms"]))
        self.assertEqual((plain["rounds"][0]["added"], plain["strategy"]["expansion"]), ([], False))
        self.assertEqual(hits[0]["filePath"], "src/Forecast.cs")


class LookupTraceTests(unittest.TestCase):
    QUERY = "onde fica o calculo de frete do carrinho"

    def _lookup(self, root: str, query: str) -> dict:
        return lookup(parse_search({"schema": SEARCH_SCHEMA, "projectId": PROJECT, "query": query, "knowledgeRoot": root, "limit": 5}))

    def test_a_resposta_leva_o_rastro_na_ordem_dos_trechos_sem_o_corpo_e_sem_a_consulta(self) -> None:
        body = "public class Frete\n{\n    // calculo de frete do carrinho, com a tabela da transportadora\n}\n"
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, [_doc("src/Frete.cs", body), _doc("docs/outro.md", "# Outro\n\nnada a ver com o pedido\n")])
            reply = self._lookup(root, self.QUERY)

        trace = reply["trace"]
        wire = json.dumps(trace, ensure_ascii=False)
        self.assertEqual([hit["filePath"] for hit in reply["hits"]], [item["filePath"] for item in trace["results"]])
        self.assertEqual(json.loads(wire), trace)
        self.assertIn("tabela da transportadora", reply["hits"][0]["body"])
        self.assertNotIn("tabela da transportadora", wire)
        self.assertNotIn(self.QUERY, wire)
        self.assertNotIn("body", trace["results"][0])

    def test_busca_que_nao_acha_nada_num_projeto_indexado_tem_rastro_e_sem_indice_nao_tem(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            missing = self._lookup(root, self.QUERY)
            index.sync(root, PROJECT, [_doc("docs/outro.md", "# Outro\n\nnada a ver com o pedido\n")])
            empty = self._lookup(root, "zzzz qqqq")

        self.assertNotIn("trace", missing)
        self.assertEqual((empty["indexed"], empty["hits"]), (True, []))
        self.assertEqual(empty["trace"]["results"], [])
        self.assertEqual(empty["trace"]["rounds"][0]["candidates"], {"lexical": 0, "symbol": 0, "fused": 0, "injected": 0})
        self.assertEqual(empty["trace"]["rounds"][0]["terms"], ["zzzz", "qqqq"])


if __name__ == "__main__":
    unittest.main()
