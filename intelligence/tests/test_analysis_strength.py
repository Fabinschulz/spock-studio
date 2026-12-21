"""A força de um caminho: a menor classe entre as arestas e a faixa nomeada que o leitor vê."""

import unittest

import _paths  # noqa: F401

from knowledge.analysis import strength


class WeakestTests(unittest.TestCase):
    def test_o_caminho_vale_a_menor_classe_entre_as_arestas(self) -> None:
        self.assertEqual("inferred", strength.weakest("extracted", "inferred"))
        self.assertEqual("inferred", strength.weakest("inferred", "extracted"))
        self.assertEqual("extracted", strength.weakest("resolved", "extracted"))
        self.assertEqual("ambiguous", strength.weakest("inferred", "ambiguous"))

    def test_o_comeco_do_caminho_nao_tem_classe_e_a_primeira_aresta_a_define(self) -> None:
        self.assertEqual("declared", strength.weakest(None, "declared"))

    def test_o_empate_nao_depende_da_ordem_das_arestas(self) -> None:
        self.assertEqual(strength.weakest("extracted", "declared"), strength.weakest("declared", "extracted"))

    def test_classe_desconhecida_vale_a_afirmacao_mais_fraca_de_um_extrator(self) -> None:
        self.assertEqual(strength.rank("inferred"), strength.rank("classe-nova"))
        self.assertEqual("probable", strength.classify("classe-nova"))


class ClassifyTests(unittest.TestCase):
    def test_a_faixa_vem_da_classe_do_caminho(self) -> None:
        expected = {
            "resolved": "strong", "extracted": "strong", "declared": "strong", "approved": "strong",
            "inferred": "probable", "ambiguous": "possible", "broken": "possible",
        }
        for confidence, band in expected.items():
            with self.subTest(confidence=confidence):
                self.assertEqual(band, strength.classify(confidence))

    def test_so_ha_tres_faixas_e_nenhuma_e_numero(self) -> None:
        for confidence in ("resolved", "extracted", "inferred", "ambiguous", "broken", "x"):
            band = strength.classify(confidence)
            self.assertIsInstance(band, str)
            self.assertIn(band, strength.STRENGTHS)

    def test_a_ordem_vai_do_mais_firme_para_o_mais_fraco(self) -> None:
        self.assertEqual(["strong", "probable", "possible"], sorted(strength.STRENGTHS, key=strength.order))


class TraversableTests(unittest.TestCase):
    def test_broken_nunca_e_atravessada(self) -> None:
        self.assertFalse(strength.traversable("broken"))
        self.assertTrue(strength.traversable("ambiguous"))

    def test_o_piso_deixa_de_fora_o_que_esta_abaixo_dele(self) -> None:
        self.assertTrue(strength.traversable("extracted", "extracted"))
        self.assertTrue(strength.traversable("declared", "extracted"))
        self.assertFalse(strength.traversable("inferred", "extracted"))
        self.assertTrue(strength.traversable("inferred", "inferred"))
        self.assertFalse(strength.traversable("ambiguous", "inferred"))
        self.assertTrue(strength.traversable("ambiguous", None))


if __name__ == "__main__":
    unittest.main()
