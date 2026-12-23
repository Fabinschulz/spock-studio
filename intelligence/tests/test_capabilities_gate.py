"""A régua do fecho: trava o que a operação ``capabilities`` devolve para o corpus contra o gabarito escrito à mão e trava o limiar da DD-PBI-14.

Duas travas:
* o gabarito: por ponto de entrada, a origem, cada arquivo do fecho com a faixa e cada teste que o toca (``evaluations/closures.py``);
* o limiar: as constantes são as que o roteiro fixou antes da medida. Mudar uma é mudar a decisão, e por isso o teste falha.
"""

import unittest

import _paths  # noqa: F401

from evaluations import closures


def _item(files: int, exclusive: int, core: int, omitted: int = 0) -> dict:
    return {"closure": {"files": files, "exclusive": exclusive, "shared": files - exclusive - core, "core": core, "cut": {"omitted": omitted, "limit": 2000}}}


def _answer(items: list[dict], core: int, omitted: int = 0) -> dict:
    return {
        "capabilities": items,
        "cut": {"omitted": omitted, "limit": 500},
        "counts": {"origins": len(items), "closuresCut": sum(1 for item in items if item["closure"]["cut"]["omitted"])},
        "overlap": {"files": 0, "exclusive": 0, "shared": 0, "core": core, "coreAt": 0},
    }


class Gate(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.report = closures.run_corpus()

    def test_cada_fecho_do_corpus_confere_com_o_gabarito(self) -> None:
        self.assertEqual([], self.report["wrong"])
        self.assertTrue(self.report["matches"])
        self.assertEqual(5, self.report["expected"])

    def test_a_medida_do_corpus_e_a_que_o_gabarito_da(self) -> None:
        measure = self.report["measure"]
        self.assertEqual((5, 4), (measure["population"], measure["origins"]))
        self.assertEqual({"min": 3, "median": 7, "max": 8}, measure["closure"])
        self.assertEqual({"files": 11, "exclusive": 4, "shared": 6, "core": 1}, measure["union"])
        # /pedidos e /compras montam a mesma tela: nenhuma das duas tem arquivo próprio.
        self.assertEqual((0, 2), (measure["exclusive"]["min"], measure["exclusive"]["none"]))


class Threshold(unittest.TestCase):
    def test_o_limiar_e_o_que_o_roteiro_fixou_antes_da_medida(self) -> None:
        self.assertEqual((4, 5), closures.SEPARATED_SHARE)
        self.assertEqual(2, closures.MIN_EXCLUSIVE_FILES)
        self.assertEqual((1, 4), closures.EXCLUSIVE_SHARE_OUTSIDE_CORE)
        self.assertEqual((1, 2), closures.CORE_SHARE_OF_MEDIAN)


class Ruler(unittest.TestCase):
    """A própria régua: cada condição do limiar na borda, dos dois lados."""

    def test_passa_quando_as_duas_condicoes_valem(self) -> None:
        report = closures.measure(_answer([_item(10, 4, 2)] * 5, core=2))

        self.assertEqual((True, True, True), (report["l1"]["passes"], report["l2"]["passes"], report["separates"]))
        self.assertEqual((5, 4), (report["l1"]["separated"], report["l1"]["needed"]))

    def test_quatro_de_cinco_passa_e_tres_de_cinco_nao(self) -> None:
        own, origin_only = _item(10, 4, 2), _item(10, 1, 2)

        self.assertTrue(closures.measure(_answer([own] * 4 + [origin_only], core=2))["l1"]["passes"])
        self.assertFalse(closures.measure(_answer([own] * 3 + [origin_only] * 2, core=2))["separates"])

    def test_a_conta_dos_oitenta_por_cento_arredonda_para_cima(self) -> None:
        report = closures.measure(_answer([_item(10, 4, 2)] * 32 + [_item(10, 1, 2)] * 9, core=2))

        self.assertEqual((32, 33, False), (report["l1"]["separated"], report["l1"]["needed"], report["l1"]["passes"]))

    def test_so_a_origem_como_parte_propria_nao_separa(self) -> None:
        report = closures.measure(_answer([_item(4, 1, 2)] * 5, core=2))

        self.assertEqual((0, False), (report["l1"]["separated"], report["separates"]))
        self.assertEqual(5, report["exclusive"]["onlyTheOrigin"])

    def test_a_parte_propria_e_medida_sobre_o_fecho_fora_do_nucleo(self) -> None:
        # 2 de 8 fora do núcleo é um quarto: vale. 2 de 9 é menos: não vale.
        self.assertEqual(5, closures.measure(_answer([_item(10, 2, 2)] * 5, core=2))["l1"]["separated"])
        self.assertEqual(0, closures.measure(_answer([_item(11, 2, 2)] * 5, core=2))["l1"]["separated"])

    def test_o_nucleo_vale_ate_a_metade_do_fecho_mediano(self) -> None:
        self.assertTrue(closures.measure(_answer([_item(10, 4, 5)] * 5, core=5))["l2"]["passes"])
        report = closures.measure(_answer([_item(10, 4, 5)] * 5, core=6))

        self.assertEqual((False, False), (report["l2"]["passes"], report["separates"]))

    def test_fecho_cortado_pelo_teto_conta_como_nao_separado(self) -> None:
        report = closures.measure(_answer([_item(10, 4, 2)] * 3 + [_item(10, 4, 2, omitted=7)] * 2, core=2))

        self.assertEqual((3, False, 2), (report["l1"]["separated"], report["separates"], report["closuresCut"]))

    def test_sem_a_lista_inteira_ou_sem_capacidade_nao_ha_veredito(self) -> None:
        self.assertIsNone(closures.measure(_answer([_item(10, 4, 2)] * 5, core=2, omitted=1))["separates"])
        self.assertIsNone(closures.measure(_answer([], core=0))["separates"])


if __name__ == "__main__":
    unittest.main()
