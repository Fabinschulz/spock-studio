"""Os estados de paridade de um par pelo fluxo (entrega 5.8): o contrato, o que a resposta diz em cada situação do casamento e o que ela nunca pode dizer."""

import copy
import hashlib
import json
import re
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import _paths  # noqa: F401
import support_schema
from support_analysis import source
from support_parity import LEGACY_PAIR, MODERN_PAIR, NEW, OLD, PAIR, match_payload, state_payload

from contracts.messages import ContractError
from contracts.parity import MATCH_DEFAULT_LIMIT, parse_state
from knowledge import index as rag
from knowledge.parity import match_report, match_store, report, state_report, states, store
from workflows.parity.match import run_parity_match
from workflows.parity.state import STORE_UNAVAILABLE, run_parity_state

CONTRACTS = Path(__file__).resolve().parents[2] / "contracts"
SCHEMAS = CONTRACTS / "schemas" / "intelligence"
FIXTURES = CONTRACTS / "fixtures" / "intelligence"
EXTRA = ("lib/telas/extra.dart", "import '../nucleo/moldura.dart';\n")
GONE = "capability:entry_point:lib/app_router.dart#ep:page /antiga"
# Nome de campo que carregaria probabilidade, pontuação ou percentual: nenhum cabe nesta resposta.
FORBIDDEN = re.compile(r"probab|score|percent|(?<![a-z])ratio|similarity|likelihood|weight|rank|equivalen|^migrat|progress", re.IGNORECASE)


def _schema(name: str) -> dict:
    return json.loads((SCHEMAS / f"{name}.schema.json").read_text(encoding="utf-8"))


def _sync(root: str, project: str, sources: list[tuple[str, str]]) -> None:
    rag.sync(root, project, [source(path, text) for path, text in sources])


def _match(root: str, action: str = "run") -> dict:
    return list(run_parity_match(match_payload(root, action, limit=500)))[-1]


def _go(root: str, declarations: list[dict] | None = None, **changes) -> dict:
    return list(run_parity_state(state_payload(root, declarations, **changes)))[-1]


def _ids(match: dict) -> dict[str, dict[str, str]]:
    """De cada lado, a rota de cada capacidade para o id que o casamento deu."""
    return {
        role: {ref["path"]: ref["id"] for ref in (*(item[role] for item in match["correspondences"]), *(item["capability"] for item in match["unmatched"][role]))}
        for role in ("legacy", "modern")
    }


def _says(at: int, verdict: str, legacy: str, modern: str | None = None) -> dict:
    return {"id": f"pdc-{at:012x}", "verdict": verdict, "legacy": legacy, "modern": modern}


def declared(ids: dict) -> list[dict]:
    """As declarações da fixture: uma confirma um candidato, uma tira do destino a capacidade em conflito, uma recusa o que o contrato casava, uma ficou órfã e uma ociosa."""
    old, new = ids["legacy"], ids["modern"]
    return [
        _says(1, "confirm", old["/clientes"], new["/clientes/novo"]),
        _says(2, "replaced", old["/relatorios"]),
        _says(3, "refuse", old["/pedidos"], new["/encomendas"]),
        _says(4, "confirm", GONE, new["/ajuda"]),
        _says(5, "refuse", old["/entrar"], new["/ajuda"]),
    ]


def facts(ids: dict) -> dict:
    """Os fatos da fixture: um par verde, um vermelho, uma dependência ausente e uma regra sem correspondente. Nenhum tem leitor: vêm do pedido."""
    old, new = ids["legacy"], ids["modern"]
    return {
        "declarations": [_says(1, "confirm", old["/relatorios"], new["/relatorios"])],
        "observations": [
            {"legacy": old["/entrar"], "modern": new["/entrar"], "passed": 2, "failed": 0},
            {"legacy": old["/pedidos"], "modern": new["/encomendas"], "passed": 1, "failed": 1},
        ],
        "dependencies": [{"capability": old["/clientes"], "kind": "service", "name": "fila de cadastro", "confidence": "inferred"}],
        "rules": [{"capability": old["/relatorios"], "rule": "kn-0000000000a1"}],
    }


def written(root: str) -> dict[str, dict]:
    """As respostas que viram as fixtures válidas, pelo fluxo de verdade, sobre o par pequeno dos testes do casamento."""
    found: dict[str, dict] = {}
    _sync(root, OLD, LEGACY_PAIR)
    _sync(root, NEW, MODERN_PAIR)
    found["sem-casamento"] = _go(root)
    ids = _ids(_match(root))
    found["sem-declaracao"] = _go(root)
    found["com-declaracoes"] = _go(root, declared(ids))
    found["com-fatos"] = _go(root, **facts(ids))
    # O único fato que o motor manda: o cenário observado, sem dependência nem regra.
    found["com-cenario-observado"] = _go(root, observations=facts(ids)["observations"])
    found["cortado-pelo-limite"] = _go(root, declared(ids), limit=1)
    _sync(root, OLD, [*LEGACY_PAIR, EXTRA])
    found["desatualizado"] = _go(root, declared(ids))
    return found


def _states(ack: dict) -> dict[str, tuple]:
    return {item["capability"]["path"]: (item["state"], item["validation"], item["sustainedBy"]) for item in ack["items"]}


def _codes(ack: dict) -> list[str]:
    return [item["code"] for item in ack["limitations"]]


def _walk(value: object, where: str = "$"):
    yield where, value
    if isinstance(value, dict):
        for key, item in value.items():
            yield from _walk(item, f"{where}.{key}")
    elif isinstance(value, list):
        for position, item in enumerate(value):
            yield from _walk(item, f"{where}[{position}]")


def _bytes(root: str) -> dict[str, str]:
    return {file.relative_to(root).as_posix(): hashlib.sha256(file.read_bytes()).hexdigest() for file in sorted(Path(root).rglob("*")) if file.is_file()}


class ParityStateContractTests(unittest.TestCase):
    def test_o_pedido_valido_vira_o_objeto_do_fluxo_e_fato_ausente_e_fato_nao_lido(self) -> None:
        bare = parse_state(state_payload("C:/dados"))
        full = parse_state(state_payload("C:/dados", [_says(1, "confirm", "capability:a", "capability:x"), _says(2, "replaced", "capability:b")], limit=7, observations=[], rules=[{"capability": "capability:a", "rule": "kn-1"}]))

        self.assertEqual((bare.pair.action, bare.pair.pair_id, bare.limit, bare.declarations), ("read", PAIR, MATCH_DEFAULT_LIMIT, ()))
        self.assertEqual((bare.facts.observations, bare.facts.dependencies, bare.facts.rules), (None, None, None))
        self.assertEqual((full.limit, [item.verdict for item in full.declarations], full.declarations[1].modern), (7, ["confirm", "replaced"], None))
        self.assertEqual((full.facts.observations, full.facts.dependencies, full.facts.rules[0].rule), ((), None, "kn-1"))

    def test_o_pedido_recusa_o_que_o_schema_recusa(self) -> None:
        pair, alone = _says(1, "confirm", "capability:a", "capability:x"), _says(1, "replaced", "capability:a")
        for field, changes in (
            ("action", {"action": "run"}), ("limit", {"limit": 0}), ("mensagem", {"projectRoot": "C:/x"}), ("schema", {"schema": "ai.parity.match.start.v1"}),
            ("declarations", {"declarations": None}), ("declarations", {"declarations": [{**pair, "modern": None}]}), ("declarations", {"declarations": [{**alone, "modern": "capability:x"}]}),
            ("declarations", {"declarations": [{**pair, "verdict": "approve"}]}), ("declarations", {"declarations": [{**pair, "reason": "texto livre"}]}),
            ("declarations", {"declarations": [{**pair, "id": "pdc-1"}]}), ("declarations", {"declarations": [{**pair, "legacy": ""}]}),
            ("observations", {"observations": [{"legacy": "capability:a", "modern": "capability:x", "passed": 0, "failed": 0}]}),
            ("observations", {"observations": [{"legacy": "capability:a", "modern": "capability:x", "passed": 1}]}),
            ("dependencies", {"dependencies": [{"capability": "capability:a", "kind": "library", "name": "x", "confidence": "inferred"}]}),
            ("dependencies", {"dependencies": [{"capability": "capability:a", "kind": "table", "name": "x", "confidence": "certain"}]}),
            ("rules", {"rules": [{"capability": "capability:a", "rule": ""}]}),
        ):
            payload = {**state_payload("C:/dados"), **changes}
            with self.subTest(changes=changes), self.assertRaises(ContractError) as raised:
                parse_state(payload)
            self.assertEqual(str(raised.exception), field)
            self.assertNotEqual(support_schema.errors(_schema("ai.parity.state.start.v1"), payload), [])

    def test_duas_declaracoes_do_mesmo_assunto_ou_do_mesmo_id_so_o_parser_recusa(self) -> None:
        pair = _says(1, "confirm", "capability:a", "capability:x")
        for repeated in ([pair, {**pair, "verdict": "refuse", "id": "pdc-000000000002"}], [pair, _says(1, "replaced", "capability:b")]):
            payload = state_payload("C:/dados", repeated)
            with self.subTest(repeated=repeated), self.assertRaises(ContractError):
                parse_state(payload)
            # Só uma declaração vale por assunto: a forma de cada item está certa, e quem recusa é quem lê o pedido.
            self.assertEqual(support_schema.errors(_schema("ai.parity.state.start.v1"), payload), [])

    def test_as_fixtures_do_schema_passam_e_falham_onde_devem(self) -> None:
        for name in ("ai.parity.state.start.v1", "ai.parity.state.ack.v1"):
            schema = _schema(name)
            for kind, passes in (("valid", True), ("invalid", False)):
                paths = sorted((FIXTURES / kind).glob(f"{name}--*.json"))
                self.assertTrue(paths, f"{name}: sem fixture {kind}")
                for path in paths:
                    with self.subTest(fixture=path.name):
                        found = support_schema.errors(schema, json.loads(path.read_text(encoding="utf-8")))
                        self.assertEqual(found == [], passes, found)

    def test_o_pedido_das_fixtures_passa_ou_falha_no_parser_como_no_schema(self) -> None:
        for path in (FIXTURES / "valid").glob("ai.parity.state.start.v1--*.json"):
            parse_state(json.loads(path.read_text(encoding="utf-8")))
        for path in (FIXTURES / "invalid").glob("ai.parity.state.start.v1--*.json"):
            with self.subTest(fixture=path.name), self.assertRaises(ContractError):
                parse_state(json.loads(path.read_text(encoding="utf-8")))

    def test_as_fixtures_validas_sao_o_que_o_fluxo_escreve(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            for name, ack in written(root).items():
                wanted = json.loads((FIXTURES / "valid" / f"ai.parity.state.ack.v1--{name}.json").read_text(encoding="utf-8"))
                ack = copy.deepcopy(ack)
                ack["generatedAt"] = wanted["generatedAt"]
                for part, field in (("space", "createdAt"), ("matching", "computedAt")):
                    if ack[part][field] is not None:
                        ack[part][field] = wanted[part][field]
                with self.subTest(fixture=name):
                    self.assertEqual(ack, wanted)

    def test_pedido_fora_do_contrato_volta_recusado_com_os_ids_que_forem_validos(self) -> None:
        ack = list(run_parity_state({**state_payload("C:/dados"), "action": "run"}))[-1]
        broken = list(run_parity_state({"schema": "ai.parity.state.start.v1", "parityId": "x", "pairId": 7}))[-1]

        self.assertEqual((ack["status"], ack["failure"], ack["field"]), ("rejected", "CONTRACT_INVALID", "action"))
        self.assertEqual((ack["parityId"], ack["pairId"]), ("pty-cccccccccccc", PAIR))
        self.assertEqual((broken["parityId"], broken["pairId"], broken["status"]), ("", "", "rejected"))
        for item in (ack, broken, list(run_parity_state("texto"))[-1]):
            self.assertEqual(support_schema.errors(_schema("ai.parity.state.ack.v1"), item), [])

    def test_o_schema_nao_tem_campo_nem_tipo_que_carregue_probabilidade_pontuacao_ou_percentual(self) -> None:
        schema = _schema("ai.parity.state.ack.v1")
        names = [name for _, value in _walk(schema) if isinstance(value, dict) and isinstance(value.get("properties"), dict) for name in value["properties"]]
        types = [value["type"] for _, value in _walk(schema) if isinstance(value, dict) and "type" in value]
        open_objects = [where for where, value in _walk(schema) if isinstance(value, dict) and value.get("type") == "object" and "properties" in value and value.get("additionalProperties") is not False]

        self.assertEqual([name for name in names if FORBIDDEN.search(name)], [])
        self.assertNotIn("number", [name for kind in types for name in ([kind] if isinstance(kind, str) else kind)])
        self.assertEqual(open_objects, [])

    def test_o_vocabulario_do_schema_e_o_do_classificador(self) -> None:
        item = _schema("ai.parity.state.ack.v1")["$defs"]["item"]["properties"]
        pair = _schema("ai.parity.state.ack.v1")["$defs"]["counterpart"]["properties"]
        summary = _schema("ai.parity.state.ack.v1")["$defs"]["summary"]["properties"]

        # Os estados são nove: "implementado, não validado" é o estado com a validação ao lado, não um décimo.
        self.assertEqual((item["state"]["enum"], len(states.STATES)), (list(states.STATES), 9))
        self.assertEqual(item["validation"]["enum"], [*states.VALIDATIONS, None])
        self.assertEqual((item["reason"]["enum"], item["sustainedBy"]["enum"]), (list(states.REASONS), list(states.SUSTAINED_BY)))
        self.assertEqual((pair["kind"]["enum"], pair["role"]["enum"]), (list(states.KINDS), list(states.ROLES)))
        self.assertEqual((list(summary["byState"]["properties"]), list(summary["byEvidence"]["properties"])), (list(states.STATES), list(states.SUSTAINED_BY)))
        self.assertEqual(list(summary["declarations"]["properties"]), ["received", *states.EFFECTS])


class ParityStateFlowTests(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = temp.name
        _sync(self.root, OLD, LEGACY_PAIR)
        _sync(self.root, NEW, MODERN_PAIR)

    def ack(self, declarations: list[dict] | None = None, **changes) -> dict:
        ack = _go(self.root, declarations, **changes)
        self.assertEqual(support_schema.errors(_schema("ai.parity.state.ack.v1"), ack), [], ack)
        return ack

    def test_sem_casamento_nada_e_classificado_e_isso_nao_quer_dizer_nao_migrado(self) -> None:
        ack = self.ack()

        self.assertEqual((ack["status"], ack["matching"]["state"], ack["summary"], ack["items"]), ("completed_with_limitations", "absent", None, []))
        self.assertEqual(_codes(ack), [report.SPACE_ABSENT, match_report.MATCH_ABSENT, state_report.STATES_NOT_CLASSIFIED])
        self.assertFalse(store.space_file(self.root, PAIR).exists())

    def test_com_o_casamento_cada_capacidade_do_legado_tem_um_estado_e_nenhum_sai_validado(self) -> None:
        _match(self.root)

        ack = self.ack()

        self.assertEqual(_states(ack), {
            "/entrar": ("implemented", "not_validated", "contract"), "/pedidos": ("implemented", "not_validated", "contract"),
            "/clientes": ("needs_human_validation", None, "text"), "/relatorios": ("needs_human_validation", None, "contract"),
        })
        self.assertEqual((ack["status"], ack["summary"]["capabilities"], ack["summary"]["byState"]["implemented"]), ("completed", 4, {"total": 2, "validated": 0, "notValidated": 2}))
        self.assertEqual([ref["path"] for ref in ack["modernOnly"]], ["/ajuda"])
        kinds = [spot["kind"] for spot in ack["blindSpots"]]
        self.assertEqual(kinds[:4], [state_report.BEHAVIOR_NOT_OBSERVED, state_report.DEPENDENCIES_NOT_READ, state_report.RULES_NOT_READ, state_report.MISSING_BY_CALLS])
        self.assertIn(match_report.NOT_EQUIVALENCE, kinds)

    def test_cada_item_traz_a_evidencia_que_o_sustenta_e_a_menor_classe(self) -> None:
        match = _match(self.root)

        items = {item["capability"]["path"]: item for item in self.ack()["items"]}

        by_pair = {(item["legacy"]["path"], item["modern"]["path"]): item for item in match["correspondences"]}
        for path, item in items.items():
            for pair in item["counterparts"]:
                found = by_pair[(path, pair["modern"]["path"])]
                self.assertEqual((pair["correspondence"], pair["kind"], pair["evidence"], pair["basis"]), (found["id"], found["kind"], found["evidence"], found["basis"]))
        self.assertEqual((items["/pedidos"]["confidence"], items["/pedidos"]["reason"], items["/pedidos"]["counterparts"][0]["role"]), ("inferred", "sustained", "sustains"))
        self.assertEqual((items["/relatorios"]["reason"], items["/relatorios"]["counterparts"][0]["role"]), ("evidence_conflict", "open"))
        self.assertEqual((items["/clientes"]["confidence"], items["/clientes"]["reason"]), ("ambiguous", "only_ambiguous"))

    def test_as_declaracoes_do_pedido_decidem_e_a_orfa_e_a_ociosa_sao_ditas(self) -> None:
        ids = _ids(_match(self.root))

        ack = self.ack(declared(ids))

        self.assertEqual(_states(ack), {
            "/entrar": ("implemented", "not_validated", "contract"), "/clientes": ("implemented", "not_validated", "declaration"),
            "/pedidos": ("not_implemented", None, "declaration"), "/relatorios": ("replaced", "not_validated", "declaration"),
        })
        self.assertEqual([item["effect"] for item in ack["declarations"]], ["applied", "applied", "applied", "orphaned", "idle"])
        self.assertEqual((ack["declarations"][3]["missing"], ack["summary"]["contested"], _codes(ack)), (["legacy"], 1, [state_report.DECLARATIONS_ORPHANED]))
        self.assertEqual(ack["summary"]["declarations"], {"received": 5, "applied": 3, "idle": 1, "overridden": 0, "orphaned": 1})

    def test_os_fatos_do_pedido_dao_validado_comportamento_diferente_dependencia_e_regra(self) -> None:
        ids = _ids(_match(self.root))

        ack = self.ack(**facts(ids))

        self.assertEqual(_states(ack), {
            "/entrar": ("implemented", "validated", "behavior"), "/pedidos": ("different_behavior", None, "behavior"),
            "/clientes": ("dependency_not_migrated", None, "data"), "/relatorios": ("rule_not_identified", None, "rule"),
        })
        kinds = [spot["kind"] for spot in ack["blindSpots"]]
        self.assertEqual([kind for kind in (state_report.BEHAVIOR_NOT_OBSERVED, state_report.DEPENDENCIES_NOT_READ, state_report.RULES_NOT_READ) if kind in kinds], [])

    def test_ler_os_estados_nao_grava_em_lugar_nenhum(self) -> None:
        ids = _ids(_match(self.root))
        before = _bytes(self.root)

        self.ack(declared(ids), **{name: value for name, value in facts(ids).items() if name != "declarations"})

        self.assertEqual(_bytes(self.root), before)

    def test_a_declaracao_sobrevive_ao_casamento_refeito_por_mudanca_de_revisao(self) -> None:
        ids = _ids(_match(self.root))
        declarations = declared(ids)
        before = self.ack(declarations)
        _sync(self.root, OLD, [*LEGACY_PAIR, EXTRA])

        stale = self.ack(declarations)
        rebuilt = _match(self.root)
        after = self.ack(declarations)

        self.assertEqual((stale["matching"]["state"], stale["summary"], stale["declarations"]), ("stale", None, []))
        self.assertEqual(_codes(stale), [report.SPACE_STALE, match_report.MATCH_STALE, state_report.STATES_NOT_CLASSIFIED])
        # O espaço foi refeito do zero e o casamento recalculado: as declarações, que vêm do pedido, decidem os mesmos estados.
        self.assertEqual((rebuilt["space"]["change"], rebuilt["matching"]["change"]), ("rebuilt", "recomputed"))
        self.assertEqual((_states(after), after["declarations"]), (_states(before), before["declarations"]))

    def test_a_capacidade_que_some_do_indice_deixa_a_declaracao_orfa_e_ela_volta_com_a_capacidade(self) -> None:
        ids = _ids(_match(self.root))
        declarations = [_says(1, "confirm", ids["legacy"]["/clientes"], ids["modern"]["/clientes/novo"])]
        _sync(self.root, NEW, [item for item in MODERN_PAIR if item[0] != "src/app/clientes/novo/page.tsx"])
        _match(self.root)

        gone = self.ack(declarations)
        _sync(self.root, NEW, MODERN_PAIR)
        _match(self.root)
        back = self.ack(declarations)

        self.assertEqual((_states(gone)["/clientes"], gone["declarations"]), (("not_implemented", None, "none"), [{"id": "pdc-000000000001", "effect": "orphaned", "missing": ["modern"]}]))
        self.assertEqual((_states(back)["/clientes"], back["declarations"][0]["effect"]), (("implemented", "not_validated", "declaration"), "applied"))

    def test_o_limite_corta_as_listas_e_a_distribuicao_conta_tudo(self) -> None:
        _match(self.root)

        whole, cut = self.ack(), self.ack(limit=1)

        self.assertEqual((len(cut["items"]), cut["cut"], cut["summary"]), (1, {"limit": 1, "items": 3, "modernOnly": 0}, whole["summary"]))
        self.assertEqual(_codes(cut), [state_report.STATES_TRUNCATED])

    def test_falha_do_arquivo_do_par_vira_falha_dita(self) -> None:
        _match(self.root)

        with mock.patch.object(match_store, "read", side_effect=store.ParityError("x")):
            failed = self.ack()

        self.assertEqual((failed["status"], failed["failure"], "items" in failed), ("failed", STORE_UNAVAILABLE, False))

    def test_a_resposta_nao_traz_probabilidade_pontuacao_nem_percentual(self) -> None:
        ids = _ids(_match(self.root))

        ack = self.ack(declared(ids))

        self.assertEqual([where for where, value in _walk(ack) if isinstance(value, float)], [])
        keys = {where.rsplit(".", 1)[-1].split("[")[0] for where, _ in _walk(ack)}
        self.assertEqual(sorted(key for key in keys if FORBIDDEN.search(key)), [])
        text = json.dumps({key: ack[key] for key in ("summary", "items", "modernOnly", "declarations", "cut")}, ensure_ascii=False).lower()
        self.assertEqual([word for word in ("equivalent", "%") if word in text], [])


if __name__ == "__main__":
    unittest.main()
