import tempfile
import unittest

import _paths  # noqa: F401

from knowledge import index as rag
from knowledge import query_expand, retrieval

PROJECT = "p-aaaaaaaaaaaa"


class QueryExpandTests(unittest.TestCase):
    def test_previsao_ganha_forecast(self) -> None:
        expanded = query_expand.expand("Como a previsão de entrega do projeto é calculada?")
        self.assertIn("forecast", expanded.added)
        self.assertTrue(expanded.text.endswith("forecast") or " forecast" in expanded.text)

    def test_reversao_ganha_revert(self) -> None:
        expanded = query_expand.expand("Como a reversão desfaz os arquivos aplicados pelo Harness?")
        self.assertIn("revert", expanded.added)

    def test_orcamento_de_tokens_ganha_budget(self) -> None:
        expanded = query_expand.expand("Como o orçamento de tokens é cobrado em cada chamada ao modelo?")
        self.assertIn("budget", expanded.added)
        self.assertLessEqual(len(expanded.added), query_expand.MAX_ADDED)

    def test_sem_termo_conhecido_nao_altera(self) -> None:
        query = "xyzzy plugh apenas termos inventados"
        expanded = query_expand.expand(query)
        self.assertEqual(expanded.added, ())
        self.assertEqual(expanded.text, query)

    def test_busca_com_glossario_acha_forecast_calculator(self) -> None:
        source = {
            "path": "Management/ForecastCalculator.cs",
            "hash": "a" * 64,
            "text": "public static class ForecastCalculator\n{\n    public static object Compute() => null;\n}\n",
        }
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [source])
            without = retrieval.search(root, PROJECT, "Como a previsão de entrega é calculada?", expand_query=False)
            with_expand = retrieval.search(root, PROJECT, "Como a previsão de entrega é calculada?", expand_query=True)
        self.assertTrue(
            not without or without[0]["filePath"] != "Management/ForecastCalculator.cs"
            or with_expand[0]["filePath"] == "Management/ForecastCalculator.cs"
        )
        self.assertEqual(with_expand[0]["filePath"], "Management/ForecastCalculator.cs")

    def test_busca_sem_expansao_continua_disponivel(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [{"path": "docs/a.md", "hash": "b" * 64, "text": "alfa mariliz exclusivo neste arquivo longo"}])
            hits = retrieval.search(root, PROJECT, "alfa mariliz", expand_query=False)
        self.assertEqual(hits[0]["filePath"], "docs/a.md")


if __name__ == "__main__":
    unittest.main()
