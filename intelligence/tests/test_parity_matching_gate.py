"""A régua do casamento: trava o que o casador determinístico prova hoje contra o gabarito escrito à mão (``evaluations/parity_matching.py``).

A verdade, o tipo esperado de cada correspondência e os pisos foram fixados antes de existir casador (roteiro da fase 5, entrega 5.7) e moram no
``manifest.json`` do corpus. Quatro travas:
* piso de precisão e de recall das correspondências ``matched`` e de cobertura (``matched`` ou ``grouped``), por par: cair abaixo é regressão;
* o tipo exato de cada correspondência, e quem fica sem par de cada lado: nada a mais e nada a menos;
* o par em que o legado tem todas as chamadas no núcleo comum sai só pela rota, com o ponto cego dito, e o nome não compensa;
* o que fica guardado no espaço é o que a resposta trouxe.
"""

import unittest

import _paths  # noqa: F401

from evaluations import parity_matching
from knowledge.parity import match_report, matcher

_SEPARATED = "fechos-que-separam"
_CORE = "nucleo-comum"


class Gate(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.report = parity_matching.run_corpus()["pairs"]

    def test_pisos_de_precisao_recall_e_cobertura_por_par(self) -> None:
        self.assertEqual(set(self.report), {_SEPARATED, _CORE})
        for name, pair in self.report.items():
            for number, floor in pair["floors"].items():
                self.assertTrue(parity_matching.at_least(pair[number], floor), f"{name} {number}: {pair[number]} abaixo de {floor}")

    def test_os_pisos_sao_os_fixados_antes_da_medida(self) -> None:
        self.assertEqual(self.report[_SEPARATED]["floors"], {"matchedPrecision": [8, 8], "matchedRecall": [8, 15], "coverage": [13, 15]})
        self.assertEqual(self.report[_CORE]["floors"], {"matchedPrecision": [3, 4], "matchedRecall": [3, 7], "coverage": [3, 7]})

    def test_cada_correspondencia_sai_com_o_tipo_esperado_e_nada_alem(self) -> None:
        for name, pair in self.report.items():
            for kind in matcher.KINDS:
                self.assertEqual(pair["wrongKind"][kind], {"missing": [], "unexpected": []}, f"{name} {kind}")
            self.assertEqual(pair["wrongUnmatched"], {"legacy": [], "modern": []}, name)
            self.assertEqual(pair["blindSpotsMissing"], [], name)

    def test_as_armadilhas_do_par_que_separa(self) -> None:
        pair = self.report[_SEPARATED]

        self.assertEqual(pair["byKind"], {"matched": 8, "conflicting": 1, "grouped": 7, "candidate": 4})
        self.assertEqual((pair["matchedFalse"], pair["truthMissed"], pair["groupedTrue"]), ([], [], [5, 7]))
        # A chamada sem caminho e a renomeação de tudo de uma vez não têm contrato que compare: ficam candidatas, e é o que se espera.
        self.assertEqual(pair["truthAsCandidate"], ["page /painel/cupons <> page /cupons", "page /painel/estoque <> page /inventario"])
        self.assertNotIn(match_report.CALLS_NOT_DISTINGUISHING, pair["blindSpots"])

    def test_sem_chamada_que_distinga_o_casamento_sai_so_pela_rota_e_o_nome_nao_compensa(self) -> None:
        pair = self.report[_CORE]

        self.assertIn(match_report.CALLS_NOT_DISTINGUISHING, pair["blindSpots"])
        self.assertEqual((pair["byEvidence"], pair["routeOnly"]), ({"route": 4, "calls": 0, "shape": 0, "name": 2}, 4))
        self.assertEqual(pair["byKind"], {"matched": 4, "conflicting": 0, "grouped": 0, "candidate": 2})
        # O falso conhecido: rota igual, contratos diferentes, e nada que compare as chamadas. Fica dito, não escondido.
        self.assertEqual(pair["matchedFalse"], ["page /relatorios <> page /relatorios"])
        self.assertEqual(pair["truthAsCandidate"], ["page /painel/pedidos <> page /pedidos", "page /painel/pedidos <> page /pedidos/[id]"])
        self.assertEqual(pair["truthMissed"], ["page /painel/clientes <> page /compradores", "page /painel/estoque <> page /inventario"])

    def test_o_que_o_espaco_guarda_e_o_que_a_resposta_trouxe(self) -> None:
        for name, pair in self.report.items():
            self.assertTrue(pair["sameWhenRead"], name)
            self.assertGreater(pair["spaceBytes"], 0, name)


class Ruler(unittest.TestCase):
    """A própria régua: uma casada falsa derruba a precisão, um verdadeiro que falta derruba o recall, e o tipo trocado aparece."""

    PAIR = {
        "truth": [{"legacy": "page /a", "modern": "page /a"}, {"legacy": "page /b", "modern": "page /c"}, {"legacy": "page /d", "modern": "page /e"}],
        "expected": {"matched": [["page /a", "page /a"]], "conflicting": [], "grouped": [["page /b", "page /c"]], "candidate": [], "unmatchedLegacy": ["page /d"], "unmatchedModern": [], "blindSpots": ["data_not_read"]},
    }

    @staticmethod
    def _ack(found: list[tuple[str, str, str]], unmatched: tuple[str, ...] = ("/d",)) -> dict:
        def ref(path: str) -> dict:
            return {"kind": "page", "path": path}

        return {
            "correspondences": [{"kind": kind, "legacy": ref(left), "modern": ref(right)} for kind, left, right in found],
            "unmatched": {"legacy": [{"capability": ref(path)} for path in unmatched], "modern": []},
            "counts": {"byEvidence": {}, "routeOnly": 0},
            "blindSpots": [{"kind": "data_not_read"}],
        }

    def test_conta_a_casada_falsa_o_verdadeiro_que_falta_e_o_tipo_trocado(self) -> None:
        right = parity_matching.measure(self._ack([("matched", "/a", "/a"), ("grouped", "/b", "/c")]), self.PAIR)
        wrong = parity_matching.measure(self._ack([("matched", "/a", "/a"), ("matched", "/x", "/y"), ("candidate", "/b", "/c")], ()), self.PAIR)

        self.assertEqual((right["matchedPrecision"], right["matchedRecall"], right["coverage"], right["truthMissed"]), ([1, 1], [1, 3], [2, 3], ["page /d <> page /e"]))
        self.assertEqual(right["wrongKind"], {kind: {"missing": [], "unexpected": []} for kind in matcher.KINDS})
        self.assertEqual((wrong["matchedPrecision"], wrong["coverage"], wrong["matchedFalse"], wrong["truthAsCandidate"]), ([1, 2], [1, 3], ["page /x <> page /y"], ["page /b <> page /c"]))
        self.assertEqual(wrong["wrongKind"]["matched"]["unexpected"], ["page /x <> page /y"])
        self.assertEqual((wrong["wrongKind"]["grouped"]["missing"], wrong["wrongUnmatched"]["legacy"]), (["page /b <> page /c"], ["page /d"]))

    def test_o_piso_e_comparado_por_inteiros_e_razao_sem_denominador_nao_passa(self) -> None:
        self.assertTrue(parity_matching.at_least([3, 4], [3, 4]))
        self.assertTrue(parity_matching.at_least([8, 8], [3, 4]))
        self.assertFalse(parity_matching.at_least([2, 3], [3, 4]))
        self.assertFalse(parity_matching.at_least([0, 0], [1, 1]))


if __name__ == "__main__":
    unittest.main()
