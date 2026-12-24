"""A régua do comportamento observado: trava o que o classificador dá contra o gabarito escrito à mão (``evaluations/parity_observed.py``).

O desfecho de cada cenário e o estado esperado de cada capacidade foram fixados antes de existir o código que deriva o desfecho e antes de o
motor mandar cenário observado (roteiro da fase 5, entrega 5.11), e moram no ``observed.json`` do corpus. Travas:
* o desfecho e o motivo de cada um dos dez cenários saem como escritos, e os fatos derivados deles são os seis do arquivo;
* o estado, a validação e o "sustentado por" das catorze capacidades saem exatamente como escritos;
* nenhuma capacidade sai validada sem um cenário verde nos dois lados num par que sustenta;
* a resposta deixa de dizer que nada foi observado, passa a dizer que só os cenários foram, e traz o fato sem uso como limitação.
"""

import unittest

import _paths  # noqa: F401

from evaluations import parity_observed
from knowledge.parity import state_report, states


class Gate(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.numbers = parity_observed.run_corpus()

    def test_o_desfecho_de_cada_cenario_e_os_fatos_saem_como_escritos(self) -> None:
        self.assertEqual(self.numbers["outcomesWrong"], [])
        self.assertEqual(self.numbers["facts"], self.numbers["factsExpected"])
        # Os três cenários "Sem dado" não entram em contagem nenhuma: dez cenários viram seis fatos e sete cenários contados.
        self.assertEqual((len(self.numbers["facts"]), sum(fact["passed"] + fact["failed"] for fact in self.numbers["facts"])), (6, 7))

    def test_cada_capacidade_sai_com_o_estado_a_validacao_e_a_evidencia_do_gabarito(self) -> None:
        self.assertEqual((self.numbers["capabilities"], self.numbers["wrong"], self.numbers["observedWrong"]), (14, [], []))
        self.assertEqual(self.numbers["byState"], {
            "implemented": [5, 2, 3], "partial": [0, 0, 0], "not_implemented": [1, 0, 0], "different_behavior": [2, 0, 0], "replaced": [0, 0, 0],
            "dependency_not_migrated": [0, 0, 0], "rule_not_identified": [0, 0, 0], "needs_human_validation": [6, 0, 0], "not_applicable": [0, 0, 0],
        })
        self.assertEqual(list(self.numbers["byState"]), list(states.STATES))
        self.assertEqual(self.numbers["byEvidence"]["behavior"], 4)

    def test_nada_sai_validado_sem_cenario_verde_nos_dois_lados(self) -> None:
        self.assertEqual(self.numbers["validatedWithoutGreen"], [])
        # O cenário verde num par só candidato e num par que ninguém propôs não valida nem confirma nada.
        self.assertEqual(sum(found[1] for found in self.numbers["byState"].values()), 2)

    def test_a_resposta_diz_que_so_os_cenarios_foram_observados_e_conta_o_fato_sem_uso(self) -> None:
        self.assertIn(state_report.BEHAVIOR_BY_SCENARIO, self.numbers["blindSpots"])
        self.assertNotIn(state_report.BEHAVIOR_NOT_OBSERVED, self.numbers["blindSpots"])
        self.assertIn(state_report.FACTS_UNUSED, self.numbers["limitations"])
        self.assertEqual((self.numbers["unusedFacts"], self.numbers["unusedFactsExpected"]), (1, 1))

    def test_a_regra_do_desfecho_cobre_todo_estado_do_juiz(self) -> None:
        for legacy, modern, expected in (
            ("passed", "passed", ("agree", None)), ("passed", "failed", ("diverge", None)), ("failed", "passed", ("diverge", None)),
            ("failed", "failed", ("no_data", "both_failed")), ("passed", "inconclusive", ("no_data", "modern_not_observed")),
            ("not_run", "failed", ("no_data", "legacy_not_observed")), ("blocked", "running", ("no_data", "neither_observed")),
        ):
            with self.subTest(legacy=legacy, modern=modern):
                self.assertEqual(parity_observed.outcome_of(legacy, modern), expected)


if __name__ == "__main__":
    unittest.main()
