"""
Fato do pacote do motor (``@context/``) aparece no prompt, mas não é trecho recuperado: o motor só confere citação contra o que a
recuperação devolveu. O agente e a conferência final precisam usar a mesma regra, senão a saída paga é descartada depois.
"""

import unittest

import _paths  # noqa: F401
from support_files import TemporaryDirectory
from support_model import FakeModel, impact, plan, with_model
from test_agents import _chunk, _codes, _go
from test_judge import judgment

FACT = "@context/decision:ADR-1"
FACTS = [{"id": "decision:ADR-1", "text": "Usamos filas para a cobrança."}]
DROPPED = "CONTEXT_CITATION_NOT_EVIDENCE"


def _payload(tmp: str, **input_fields) -> dict:
    payload = with_model(tmp, **input_fields)
    payload["context"]["projectFacts"] = FACTS
    return payload


class ContextCitationTests(unittest.TestCase):
    def test_impacto_que_cita_o_fato_e_o_trecho_fica_com_o_trecho_e_nao_e_descartado_depois_de_pago(self) -> None:
        with TemporaryDirectory() as tmp:
            chunk = _chunk(tmp)
            model = FakeModel(plan(("a", "A", [chunk])), impact(["servico"], [], [FACT, chunk]))

            _, ack = _go(_payload(tmp, impact=True), model)

        self.assertNotIn("IMPACT_INVALID", _codes(ack))
        self.assertEqual(ack["output"]["impact"]["evidence"], [chunk])
        self.assertIn(DROPPED, _codes(ack))
        self.assertEqual(ack["usage"]["modelCalls"], 2)

    def test_impacto_que_cita_so_o_fato_havendo_trechos_e_recusado_pelo_agente_e_cai_nas_regras(self) -> None:
        with TemporaryDirectory() as tmp:
            chunk = _chunk(tmp)
            only_fact = impact(["servico"], [], [FACT])
            model = FakeModel(plan(("a", "A", [chunk])), only_fact, only_fact)

            _, ack = _go(_payload(tmp, impact=True), model)

        self.assertNotIn("IMPACT_INVALID", _codes(ack))
        self.assertIn("IMPACT_MODEL_FALLBACK", _codes(ack))
        self.assertEqual(ack["output"]["impact"]["evidence"], [chunk])

    def test_plano_que_cita_o_fato_e_o_trecho_sai_so_com_o_trecho(self) -> None:
        with TemporaryDirectory() as tmp:
            chunk = _chunk(tmp)
            model = FakeModel(plan(("a", "A", [FACT, chunk])))

            _, ack = _go(_payload(tmp), model)

        self.assertEqual(ack["output"]["plan"]["steps"][0]["evidence"], [chunk])
        self.assertIn(DROPPED, _codes(ack))
        self.assertNotIn("PLAN_MODEL_FALLBACK", _codes(ack))

    def test_opiniao_do_juiz_que_cita_o_fato_e_o_trecho_continua_publica_so_com_o_trecho(self) -> None:
        with TemporaryDirectory() as tmp:
            chunk = _chunk(tmp)
            opinion = judgment(chunk, evidence=[FACT, chunk])
            model = FakeModel(plan(("a", "A", [chunk])), opinion)

            _, ack = _go(_payload(tmp), model)

        evaluation = ack["output"]["evaluation"]
        self.assertEqual(evaluation["judge"], "passed")
        self.assertEqual(evaluation["judgment"]["evidence"], [chunk])

    def test_sem_trechos_o_impacto_que_cita_o_fato_vale_sem_evidencia_e_exige_o_risco(self) -> None:
        with TemporaryDirectory() as tmp:
            payload = _payload(tmp, impact=True)
            payload["context"]["sources"] = []
            model = FakeModel(plan(("a", "A")), impact(["servico"], ["sem-evidencia"], [FACT]))

            _, ack = _go(payload, model)

        self.assertNotIn("IMPACT_INVALID", _codes(ack))
        self.assertEqual(ack["output"]["impact"]["evidence"], [])
        self.assertEqual(ack["output"]["impact"]["risks"], ["sem-evidencia"])


if __name__ == "__main__":
    unittest.main()
