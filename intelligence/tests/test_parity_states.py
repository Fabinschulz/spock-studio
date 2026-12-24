"""O classificador dos estados de paridade (entrega 5.8), caso a caso: cada linha da tabela de decisão e cada regra que a acompanha, sobre entradas montadas à mão."""

import unittest

import _paths  # noqa: F401

from contracts.parity import Declaration, Dependency, Facts, Observation, Rule
from knowledge.parity import state_report, states

NOTHING = Facts()
READ = Facts((), (), ())
GET_A, GET_B, GET_C = ({"method": "GET", "host": None, "path": path} for path in ("/api/a", "/api/b", "/api/c"))


def _ref(name: str) -> dict:
    return {"id": f"capability:{name}", "kind": "page", "method": None, "path": f"/{name}", "route": f"/{name}"}


def _evidence(finding: str, calls: tuple[dict, ...] = (), omitted: int = 0, confidence: str = "inferred") -> dict:
    return {
        "kind": finding.split("_")[0], "finding": finding, "confidence": confidence, "count": len(calls) + omitted, "verbUnknown": 0, "legacy": None, "modern": None,
        "tokens": [], "calls": list(calls), "omitted": omitted,
    }


def _found(legacy: str, modern: str, kind: str = "matched", favor: tuple[dict, ...] = (), against: tuple[dict, ...] = (), basis: tuple[str, ...] = ("route",), confidence: str | None = None) -> dict:
    return {
        "id": f"cor-{abs(hash((legacy, modern))) % 16 ** 12:012x}", "kind": kind, "confidence": confidence or ("inferred" if kind in ("matched", "conflicting") else "ambiguous"),
        "basis": list(basis), "legacy": _ref(legacy), "modern": _ref(modern), "evidence": {"for": list(favor) or [_evidence("route_equal")], "against": list(against)},
        "rivals": {"legacy": 0, "modern": 0}, "notCompared": [],
    }


def _alone(*names: str) -> list[dict]:
    return [{"capability": _ref(name), "candidates": 0, "conflicting": 0, "calls": 0} for name in names]


def _says(verdict: str, legacy: str, modern: str | None = None, at: int = 1) -> Declaration:
    return Declaration(f"pdc-{at:012x}", verdict, f"capability:{legacy}", None if modern is None else f"capability:{modern}")


def _classify(found=(), legacy=(), modern=(), declarations=(), facts: Facts = NOTHING) -> states.Classified:
    return states.classify(list(found), {"legacy": _alone(*legacy), "modern": _alone(*modern)}, list(declarations), facts)


def _state(item: dict) -> tuple:
    return (item["state"], item["validation"], item["reason"], item["sustainedBy"], item["confidence"])


def _only(classified: states.Classified, name: str = "a") -> dict:
    return next(item for item in classified.items if item["capability"]["id"] == f"capability:{name}")


def _seen(legacy: str, modern: str, passed: int, failed: int) -> Observation:
    return Observation(f"capability:{legacy}", f"capability:{modern}", passed, failed)


class DecisionTableTests(unittest.TestCase):
    """As dez linhas, na ordem em que decidem."""

    def test_linha_1_nao_aplicavel_so_por_declaracao_e_sem_validacao(self) -> None:
        declared = _only(_classify([_found("a", "x", "candidate", basis=("name",))], declarations=[_says("not_applicable", "a")]))
        alone = _only(_classify(legacy=["a"]))

        self.assertEqual(_state(declared), ("not_applicable", None, "declared_not_applicable", "declaration", "approved"))
        self.assertEqual((declared["declaration"], declared["contested"]), ("pdc-000000000001", False))
        self.assertNotEqual(alone["state"], "not_applicable")

    def test_linha_2_substituido_so_por_declaracao_e_nunca_validado(self) -> None:
        facts = Facts(observations=(_seen("a", "x", 3, 0),))

        item = _only(_classify([_found("a", "x")], declarations=[_says("replaced", "a")], facts=facts))

        self.assertEqual(_state(item), ("replaced", "not_validated", "declared_replaced", "declaration", "approved"))
        # A capacidade tem uma correspondência que o contrato casa: a declaração decide, e a contradição fica dita.
        self.assertTrue(item["contested"])

    def test_linha_3_conflito_sem_declaracao_pede_a_pessoa_mesmo_com_outra_casada(self) -> None:
        conflict = _found("a", "x", "conflicting", against=(_evidence("calls_disjoint"),))

        alone = _only(_classify([conflict]))
        beside = _only(_classify([_found("a", "y"), conflict]))

        for item in (alone, beside):
            self.assertEqual(_state(item), ("needs_human_validation", None, "evidence_conflict", "contract", "inferred"))

    def test_linha_4_cenario_vermelho_num_par_que_sustenta_e_comportamento_diferente(self) -> None:
        mixed = _only(_classify([_found("a", "x")], facts=Facts(observations=(_seen("a", "x", 5, 1),))))
        elsewhere = _only(_classify([_found("a", "x"), _found("a", "y", "candidate", basis=("name",))], facts=Facts(observations=(_seen("a", "y", 0, 2),))))

        self.assertEqual(_state(mixed), ("different_behavior", None, "scenario_failed", "behavior", "inferred"))
        self.assertEqual(mixed["observed"], {"passed": 5, "failed": 1})
        # O cenário vermelho num par que não sustenta nada não decide: o par continua aberto.
        self.assertEqual((elsewhere["state"], elsewhere["observed"]), ("implemented", {"passed": 0, "failed": 0}))

    def test_linha_5_regra_aprovada_sem_correspondente_so_decide_com_quem_sustente(self) -> None:
        rule = Facts(rules=(Rule("capability:a", "kn-0000000000a1"),))

        sustained = _only(_classify([_found("a", "x")], facts=rule))
        alone = _only(_classify(legacy=["a"], facts=rule))

        self.assertEqual(_state(sustained), ("rule_not_identified", None, "rule_unmatched", "rule", "inferred"))
        self.assertEqual((alone["state"], alone["rules"]), ("not_implemented", ["kn-0000000000a1"]))

    def test_linha_6_parcial_e_a_chamada_do_legado_que_nenhum_par_que_sustenta_cobre(self) -> None:
        agrees = (_evidence("route_equal"), _evidence("calls_contained", (GET_A,)))
        one = _found("a", "x", favor=agrees, against=(_evidence("calls_only_legacy", (GET_B, GET_C)),))
        other = _found("a", "y", favor=agrees, against=(_evidence("calls_only_legacy", (GET_A, GET_C)),))
        covers = _found("a", "z", favor=agrees, against=(_evidence("calls_only_legacy", (GET_A,)),))

        alone = _only(_classify([one]))
        both = _only(_classify([one, other]))
        covered = _only(_classify([one, covers]))

        self.assertEqual(_state(alone), ("partial", "not_validated", "calls_uncovered", "contract", "inferred"))
        self.assertEqual(alone["missing"], {"calls": [GET_B, GET_C], "truncated": False})
        self.assertEqual((both["state"], both["missing"]["calls"]), ("partial", [GET_C]))
        # A tela que virou duas: o que um par não cobre o outro cobre, e nada falta.
        self.assertEqual((covered["state"], covered["missing"]["calls"]), ("implemented", []))

    def test_linha_6_so_diz_o_que_falta_onde_as_chamadas_de_todo_par_concordam(self) -> None:
        partial = _found("a", "x", favor=(_evidence("calls_contained", (GET_A,)),), against=(_evidence("calls_only_legacy", (GET_B,)),), basis=("calls",))
        by_route = _found("a", "y")
        disjoint = _found("a", "z", "candidate", favor=(_evidence("shape_equal"),), against=(_evidence("calls_disjoint"),), basis=("shape",))

        with_route = _only(_classify([partial, by_route]))
        confirmed = _only(_classify([partial, disjoint], declarations=[_says("confirm", "a", "z")]))
        cut = _only(_classify([_found("a", "x", favor=(_evidence("calls_overlap", (GET_A,)),), against=(_evidence("calls_only_legacy", (GET_B,), omitted=4),), basis=("calls",))]))

        self.assertEqual((with_route["state"], with_route["missing"]["calls"]), ("implemented", []))
        self.assertEqual((confirmed["state"], confirmed["missing"]["calls"]), ("implemented", []))
        self.assertEqual((cut["state"], cut["missing"]), ("partial", {"calls": [GET_B], "truncated": True}))

    def test_linha_7_implementado_e_validado_so_com_cenario_verde_e_nenhum_vermelho(self) -> None:
        found = [_found("a", "x")]

        unseen = _only(_classify(found))
        read_none = _only(_classify(found, facts=READ))
        green = _only(_classify(found, facts=Facts(observations=(_seen("a", "x", 2, 0),))))

        for item in (unseen, read_none):
            self.assertEqual(_state(item), ("implemented", "not_validated", "sustained", "contract", "inferred"))
        self.assertEqual(_state(green), ("implemented", "validated", "sustained", "behavior", "inferred"))

    def test_linha_8_dependencia_ausente_so_decide_sem_quem_sustente(self) -> None:
        missing = Facts(dependencies=(Dependency("capability:a", "service", "fila", "extracted"), Dependency("capability:a", "table", "pedidos", "inferred")))

        alone = _only(_classify([_found("a", "x", "candidate", basis=("name",))], facts=missing))
        sustained = _only(_classify([_found("a", "x")], facts=missing))

        self.assertEqual(_state(alone), ("dependency_not_migrated", None, "dependency_absent", "data", "inferred"))
        # Com quem sustente a dependência não rebaixa: fica listada no item.
        self.assertEqual((sustained["state"], len(sustained["dependencies"])), ("implemented", 2))

    def test_linha_9_so_grupo_ou_candidato_pede_a_pessoa_pelo_mais_forte_que_houver(self) -> None:
        name = _found("a", "x", "candidate", basis=("name",))
        shape = _found("a", "y", "candidate", basis=("shape", "name"))
        calls = _found("a", "z", "candidate", basis=("calls",))
        group = _found("a", "w", "grouped", basis=("calls",))

        for found, sustained_by in (([name], "text"), ([name, shape], "structure"), ([shape, calls], "contract"), ([name, group], "contract")):
            with self.subTest(sustained_by=sustained_by):
                self.assertEqual(_state(_only(_classify(found))), ("needs_human_validation", None, "only_ambiguous", sustained_by, "ambiguous"))

    def test_linha_10_nao_implementado_sem_correspondencia_ou_com_todas_recusadas(self) -> None:
        nothing = _only(_classify(legacy=["a"]))
        refused = _only(_classify([_found("a", "x", "candidate", basis=("name",))], declarations=[_says("refuse", "a", "x")]))

        self.assertEqual(_state(nothing), ("not_implemented", None, "no_counterpart", "none", None))
        self.assertEqual(_state(refused), ("not_implemented", None, "all_refused", "declaration", "approved"))
        self.assertFalse(refused["contested"])


class SustainingTests(unittest.TestCase):
    def test_classe_ambigua_nunca_sustenta_presenca(self) -> None:
        for kind, basis in (("grouped", ("calls",)), ("candidate", ("name",)), ("candidate", ("shape",)), ("candidate", ("calls",))):
            with self.subTest(kind=kind, basis=basis):
                item = _only(_classify([_found("a", "x", kind, basis=basis)], facts=Facts(observations=(_seen("a", "x", 9, 0),))))
                self.assertEqual((item["state"], item["validation"], item["counterparts"][0]["role"]), ("needs_human_validation", None, "open"))

    def test_sem_cenario_verde_nenhum_estado_sai_validado(self) -> None:
        found = [
            _found("a", "x"), _found("b", "y", "grouped", basis=("calls",)), _found("c", "z", "conflicting", against=(_evidence("calls_disjoint"),)),
            _found("d", "w", "candidate", basis=("name",)),
        ]
        declarations = [_says("confirm", "b", "y", 1), _says("confirm", "c", "z", 2), _says("replaced", "d", None, 3), _says("confirm", "e", "v", 4)]

        for facts in (NOTHING, READ, Facts(observations=(_seen("a", "x", 0, 1),))):
            classified = _classify(found, legacy=["e"], modern=["v"], declarations=declarations, facts=facts)
            self.assertEqual([item["validation"] for item in classified.items if item["validation"] == "validated"], [])

    def test_a_confirmacao_da_pessoa_sustenta_por_declaracao_com_a_classe_aprovada(self) -> None:
        item = _only(_classify([_found("a", "x", "candidate", basis=("name",))], declarations=[_says("confirm", "a", "x")]))

        self.assertEqual(_state(item), ("implemented", "not_validated", "sustained", "declaration", "approved"))
        self.assertEqual((item["counterparts"][0]["role"], item["counterparts"][0]["verdict"], item["contested"]), ("sustains", "confirm", False))

    def test_o_par_que_o_casador_nao_propos_entra_so_pela_declaracao(self) -> None:
        classified = _classify(legacy=["a"], modern=["x", "y"], declarations=[_says("confirm", "a", "x")])
        pair = _only(classified)["counterparts"][0]

        self.assertEqual(_state(_only(classified)), ("implemented", "not_validated", "sustained", "declaration", "approved"))
        self.assertEqual((pair["kind"], pair["correspondence"], pair["confidence"], pair["evidence"]), ("declared", None, "approved", {"for": [], "against": []}))
        self.assertEqual([ref["id"] for ref in classified.modern_only], ["capability:y"])

    def test_a_menor_classe_e_a_mais_fraca_entre_os_pares_que_sustentam(self) -> None:
        found = [_found("a", "x", confidence="extracted"), _found("a", "y", confidence="inferred"), _found("a", "z", "candidate", basis=("name",))]

        both = _only(_classify(found))
        with_confirmed = _only(_classify(found[:1] + found[2:], declarations=[_says("confirm", "a", "z")]))

        self.assertEqual((both["confidence"], both["sustainedBy"]), ("inferred", "contract"))
        # O candidato confirmado vale pela decisão da pessoa, não pela classe ambígua dele.
        self.assertEqual((with_confirmed["confidence"], with_confirmed["sustainedBy"]), ("extracted", "contract"))


class DeclarationTests(unittest.TestCase):
    def test_a_declaracao_vence_a_evidencia_e_o_item_sai_contestado(self) -> None:
        refused = _only(_classify([_found("a", "x")], declarations=[_says("refuse", "a", "x")]))
        confirmed = _only(_classify([_found("a", "x", "conflicting", against=(_evidence("calls_disjoint"),))], declarations=[_says("confirm", "a", "x")]))

        self.assertEqual((refused["state"], refused["sustainedBy"], refused["contested"], refused["counterparts"][0]["role"]), ("not_implemented", "declaration", True, "refused"))
        self.assertEqual((confirmed["state"], confirmed["sustainedBy"], confirmed["confidence"], confirmed["contested"]), ("implemented", "declaration", "approved", True))
        # A evidência contrária continua à vista no par confirmado.
        self.assertEqual([found["finding"] for found in confirmed["counterparts"][0]["evidence"]["against"]], ["calls_disjoint"])

    def test_declaracao_cujo_assunto_sumiu_fica_orfa_e_nao_decide(self) -> None:
        found = [_found("a", "x", "candidate", basis=("name",))]
        declarations = [_says("confirm", "a", "foi", 1), _says("replaced", "sumiu", None, 2), _says("refuse", "sumiu", "foi", 3)]

        classified = _classify(found, declarations=declarations)

        self.assertEqual(_only(classified)["state"], "needs_human_validation")
        self.assertEqual(
            list(classified.effects),
            [
                {"id": "pdc-000000000001", "effect": "orphaned", "missing": ["modern"]},
                {"id": "pdc-000000000002", "effect": "orphaned", "missing": ["legacy"]},
                {"id": "pdc-000000000003", "effect": "orphaned", "missing": ["legacy", "modern"]},
            ],
        )

    def test_a_orfa_volta_a_valer_quando_a_capacidade_volta(self) -> None:
        declarations = [_says("confirm", "a", "x")]

        gone = _classify(legacy=["a"], declarations=declarations)
        back = _classify(legacy=["a"], modern=["x"], declarations=declarations)

        self.assertEqual((_only(gone)["state"], gone.effects[0]["effect"]), ("not_implemented", "orphaned"))
        self.assertEqual((_only(back)["state"], back.effects[0]["effect"]), ("implemented", "applied"))

    def test_par_que_deixou_de_ser_proposto_a_confirmacao_vale_e_a_recusa_fica_ociosa(self) -> None:
        confirmed = _classify(legacy=["a"], modern=["x"], declarations=[_says("confirm", "a", "x")])
        refused = _classify(legacy=["a"], modern=["x"], declarations=[_says("refuse", "a", "x")])

        self.assertEqual((_only(confirmed)["state"], confirmed.effects[0]["effect"]), ("implemented", "applied"))
        self.assertEqual((_state(_only(refused)), refused.effects[0]["effect"], _only(refused)["counterparts"]), (("not_implemented", None, "no_counterpart", "none", None), "idle", []))

    def test_entre_a_declaracao_da_capacidade_e_a_confirmacao_de_um_par_vale_a_mais_nova(self) -> None:
        found = [_found("a", "x", "candidate", basis=("name",))]

        confirm_last = _classify(found, declarations=[_says("replaced", "a", None, 1), _says("confirm", "a", "x", 2)])
        capability_last = _classify(found, declarations=[_says("confirm", "a", "x", 1), _says("not_applicable", "a", None, 2)])

        self.assertEqual((_only(confirm_last)["state"], [item["effect"] for item in confirm_last.effects]), ("implemented", ["overridden", "applied"]))
        self.assertEqual((_only(capability_last)["state"], [item["effect"] for item in capability_last.effects]), ("not_applicable", ["overridden", "applied"]))
        self.assertEqual(_only(capability_last)["counterparts"][0]["role"], "open")

    def test_a_recusa_convive_com_a_declaracao_da_capacidade(self) -> None:
        classified = _classify([_found("a", "x")], declarations=[_says("refuse", "a", "x", 1), _says("replaced", "a", None, 2)])
        item = _only(classified)

        self.assertEqual((item["state"], item["counterparts"][0]["role"], [found["effect"] for found in classified.effects]), ("replaced", "refused", ["applied", "applied"]))
        # A casada já foi recusada: declarar a capacidade substituída não contradiz mais nada além da recusa.
        self.assertTrue(item["contested"])


class OutputTests(unittest.TestCase):
    def test_a_mesma_entrada_da_a_mesma_saida_e_a_ordem_das_correspondencias_nao_muda_o_estado(self) -> None:
        found = [_found("b", "y"), _found("a", "x", "candidate", basis=("name",)), _found("a", "z")]
        declarations = [_says("refuse", "b", "y")]

        first = _classify(found, legacy=["c"], modern=["w"], declarations=declarations)
        again = _classify(found, legacy=["c"], modern=["w"], declarations=declarations)
        reversed_ = _classify(found[::-1], legacy=["c"], modern=["w"], declarations=declarations)

        self.assertEqual(first, again)
        self.assertEqual([item["capability"]["id"] for item in first.items], ["capability:a", "capability:b", "capability:c"])
        self.assertEqual([_state(item) for item in reversed_.items], [_state(item) for item in first.items])

    def test_so_no_moderno_e_o_que_nenhum_par_em_pe_aponta(self) -> None:
        classified = _classify([_found("a", "x"), _found("a", "y", "candidate", basis=("name",)), _found("b", "z")], modern=["w"], declarations=[_says("refuse", "b", "z")])

        self.assertEqual([ref["id"] for ref in classified.modern_only], ["capability:w", "capability:z"])

    def test_fato_sobre_capacidade_ou_par_que_nao_existe_e_contado_e_nao_decide(self) -> None:
        facts = Facts(
            observations=(_seen("a", "foi", 1, 0), _seen("a", "x", 1, 0)),
            dependencies=(Dependency("capability:sumiu", "queue", "fila", "inferred"),),
            rules=(Rule("capability:sumiu", "kn-1"),),
        )

        classified = _classify([_found("a", "x")], facts=facts)

        self.assertEqual((classified.unused_facts, _only(classified)["validation"]), (3, "validated"))

    def test_nenhuma_saida_e_fracao_nota_ou_percentual(self) -> None:
        classified = _classify([_found("a", "x"), _found("b", "y", "candidate", basis=("name",))], legacy=["c"], facts=Facts(observations=(_seen("a", "x", 1, 0),)))
        body = state_report.build(_base(), classified, NOTHING, 10)

        def walk(value):
            yield value
            for inner in value.values() if isinstance(value, dict) else value if isinstance(value, list) else ():
                yield from walk(inner)

        self.assertEqual([value for value in walk(body) if isinstance(value, float)], [])
        self.assertNotIn("%", str(body["summary"]))


def _base(limitations: list[dict] | None = None) -> dict:
    return {"sides": {}, "space": {}, "matching": {"state": "ready"}, "blindSpots": [{"kind": "data_not_read", "detail": "x", "where": None}], "limitations": limitations or []}


class ReportTests(unittest.TestCase):
    def setUp(self) -> None:
        found = [
            _found("a", "x"), _found("b", "y", "candidate", basis=("name",)), _found("c", "z"),
            _found("d", "w", favor=(_evidence("calls_contained", (GET_A,)),), against=(_evidence("calls_only_legacy", (GET_B,)),), basis=("calls",)),
        ]
        declarations = [_says("refuse", "c", "z", 1), _says("replaced", "e", None, 2), _says("confirm", "foi", "x", 3)]
        self.classified = _classify(found, legacy=["e", "f"], modern=["v"], declarations=declarations, facts=Facts(observations=(_seen("a", "x", 1, 0),)))

    def test_a_distribuicao_conta_por_estado_com_a_validacao_por_evidencia_e_por_menor_classe(self) -> None:
        summary = state_report.build(_base(), self.classified, NOTHING, 10)["summary"]

        self.assertEqual(summary["capabilities"], 6)
        self.assertEqual({state: found for state, found in summary["byState"].items() if found["total"]}, {
            "implemented": {"total": 1, "validated": 1, "notValidated": 0},
            "partial": {"total": 1, "validated": 0, "notValidated": 1},
            "not_implemented": {"total": 2, "validated": 0, "notValidated": 0},
            "replaced": {"total": 1, "validated": 0, "notValidated": 1},
            "needs_human_validation": {"total": 1, "validated": 0, "notValidated": 0},
        })
        self.assertEqual(list(summary["byState"]), list(states.STATES))
        self.assertEqual({kind: found for kind, found in summary["byEvidence"].items() if found}, {"behavior": 1, "contract": 1, "text": 1, "declaration": 2, "none": 1})
        self.assertEqual({name: found for name, found in summary["byConfidence"].items() if found}, {"approved": 2, "inferred": 2, "ambiguous": 1, "none": 1})
        self.assertEqual((summary["contested"], summary["modernOnly"]), (1, 2))
        self.assertEqual(summary["declarations"], {"received": 3, "applied": 2, "idle": 0, "overridden": 0, "orphaned": 1})
        # Somar as contagens dá o número de capacidades: não há total "migrado" nem razão.
        for name in ("byEvidence", "byConfidence"):
            self.assertEqual(sum(summary[name].values()), 6)
        self.assertEqual(sum(found["total"] for found in summary["byState"].values()), 6)
        self.assertEqual(sorted(summary), ["byConfidence", "byEvidence", "byState", "capabilities", "contested", "declarations", "modernOnly"])

    def test_a_lista_sai_na_ordem_dos_estados_e_o_limite_corta_sem_mudar_a_distribuicao(self) -> None:
        whole = state_report.build(_base(), self.classified, NOTHING, 10)
        cut = state_report.build(_base(), self.classified, NOTHING, 1)

        order = [states.STATES.index(item["state"]) for item in whole["items"]]
        self.assertEqual(order, sorted(order))
        self.assertEqual((len(cut["items"]), cut["cut"], cut["summary"]), (1, {"limit": 1, "items": 5, "modernOnly": 1}, whole["summary"]))
        self.assertIn(state_report.STATES_TRUNCATED, [item["code"] for item in cut["limitations"]])
        self.assertNotIn(state_report.STATES_TRUNCATED, [item["code"] for item in whole["limitations"]])

    def test_fato_nao_lido_vira_ponto_cego_e_fato_lido_nao(self) -> None:
        unread = [spot["kind"] for spot in state_report.build(_base(), self.classified, NOTHING, 10)["blindSpots"]]
        read = [spot["kind"] for spot in state_report.build(_base(), self.classified, READ, 10)["blindSpots"]]

        self.assertEqual(unread, ["behavior_not_observed", "dependencies_not_read", "rules_not_read", "missing_by_calls", "declared_not_read", "data_not_read"])
        # O comportamento lido não deixa de ter ponto cego: troca "nada foi observado" por "só o que os cenários exercitam".
        self.assertEqual(read, ["behavior_by_scenario", "missing_by_calls", "declared_not_read", "data_not_read"])

    def test_orfa_e_fato_sem_uso_viram_limitacao_e_o_corte_do_casamento_nao_e_herdado(self) -> None:
        inherited = [{"code": "MATCH_TRUNCATED", "message": "x", "side": None}, {"code": "MATCH_CEILING", "message": "x", "side": None}]
        classified = _classify([_found("a", "x")], declarations=[_says("confirm", "foi", "x")], facts=Facts(rules=(Rule("capability:foi", "kn-1"),)))

        codes = [item["code"] for item in state_report.build(_base(inherited), classified, NOTHING, 10)["limitations"]]

        self.assertEqual(codes, ["MATCH_CEILING", state_report.DECLARATIONS_ORPHANED, state_report.FACTS_UNUSED])

    def test_sem_casamento_valido_nada_e_classificado_e_a_limitacao_diz(self) -> None:
        body = state_report.build({**_base(), "matching": {"state": "stale"}}, None, NOTHING, 10)

        self.assertEqual((body["summary"], body["items"], body["modernOnly"], body["declarations"]), (None, [], [], []))
        self.assertEqual([item["code"] for item in body["limitations"]], [state_report.STATES_NOT_CLASSIFIED])
        self.assertIn("behavior_not_observed", [spot["kind"] for spot in body["blindSpots"]])


if __name__ == "__main__":
    unittest.main()
