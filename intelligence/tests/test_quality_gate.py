"""A régua da camada de qualidade: trava o que a relação ``tests`` prova no corpus (a base do sinal "sem teste") e o contador do censo.

O corpus roda em qualquer máquina. O número do Spock (censo de disparos e churn) depende do histórico do repositório e fica no documento 6, seção 7.5.
"""

import tempfile
import unittest

import _paths  # noqa: F401
from support_analysis import source
from test_analysis_quality import SOURCES

from evaluations import quality as evaluation
from evaluations import relations
from knowledge import index as rag
from knowledge.analysis import quality

PROJECT = "p-eeeeeeeeeeee"

# O piso do recall da direção ``tests`` no corpus: cair é arquivo testado que passaria a aparecer como "sem teste".
TESTS_RECALL_FLOOR = 1.0
# Sobra (teste ligado a quem não testa) não vira "sem teste", mas suja a lista de testes citados; na direção ``tests`` o corpus tem hoje 0,8889.
TESTS_PRECISION_FLOOR = 0.88


class TestsDirectionGateTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.direction = evaluation.tests_direction(relations.run_corpus())

    def test_o_corpus_tem_assuntos_de_teste_suficientes(self) -> None:
        self.assertGreaterEqual(self.direction["subjects"], 5)

    def test_nenhum_arquivo_testado_vira_sem_teste(self) -> None:
        self.assertGreaterEqual(self.direction["recall"], TESTS_RECALL_FLOOR, self.direction["missed"])
        self.assertEqual(0.0, self.direction["falseUntested"])

    def test_a_precisao_da_relacao_nao_cai(self) -> None:
        self.assertGreaterEqual(self.direction["precision"], TESTS_PRECISION_FLOOR)


class CensusTests(unittest.TestCase):
    def test_o_censo_conta_quem_dispara_e_ignora_gerado_e_teste(self) -> None:
        with tempfile.TemporaryDirectory() as index_root:
            rag.sync(index_root, PROJECT, [source(path, text) for path, text in SOURCES])
            report = evaluation.census(index_root, PROJECT)
        self.assertEqual(1, report["signals"][quality.SIZE]["fires"])
        self.assertEqual(1, report["signals"][quality.COMPLEXITY]["fires"])
        self.assertEqual({"typescript": 1}, report["signals"][quality.SIZE]["byLanguage"])


if __name__ == "__main__":
    unittest.main()
