"""O casamento determinístico de um par (entrega 5.7): o contrato, as regras, o que fica guardado no espaço e o que a resposta nunca pode dizer."""

import copy
import hashlib
import json
import re
import sqlite3
import tempfile
import unittest
from dataclasses import replace
from pathlib import Path
from unittest import mock

import _paths  # noqa: F401
import support_schema
from support_analysis import dump, source
from support_parity import EXPECTED_PAIR, LEGACY_PAIR, MODERN_PAIR, NEW, OLD, PAIR, match_payload

from contracts.messages import ContractError
from contracts.parity import LEGACY, MATCH_DEFAULT_LIMIT, MODERN, parse_match
from knowledge import index as rag
from knowledge.analysis import capabilities
from knowledge.analysis import slice as graph_slice
from knowledge.parity import evidence, identity, match_report, match_store, matcher, report, sides, signals, store
from knowledge.parity.identity import Call
from knowledge.parity.signals import Capability, SideSignals
from knowledge.store import index_file
from workflows.parity.match import STORE_UNAVAILABLE, run_parity_match

CONTRACTS = Path(__file__).resolve().parents[2] / "contracts"
SCHEMAS = CONTRACTS / "schemas" / "intelligence"
FIXTURES = CONTRACTS / "fixtures" / "intelligence"
EXTRA = ("lib/telas/extra.dart", "import '../nucleo/moldura.dart';\n")
# Nome de campo que carregaria probabilidade, pontuação, percentual ou estado de paridade: nenhum cabe nesta resposta.
FORBIDDEN = re.compile(r"probab|score|percent|ratio|similarity|likelihood|weight|rank|parity(?!Id)|equivalen|migrat", re.IGNORECASE)


def _schema(name: str) -> dict:
    return json.loads((SCHEMAS / f"{name}.schema.json").read_text(encoding="utf-8"))


def _sync(root: str, project: str, sources: list[tuple[str, str]]) -> None:
    rag.sync(root, project, [source(path, text) for path, text in sources])


def _both(root: str) -> None:
    _sync(root, OLD, LEGACY_PAIR)
    _sync(root, NEW, MODERN_PAIR)


def _go(root: str, action: str = "read", **changes) -> dict:
    return list(run_parity_match(match_payload(root, action, **changes)))[-1]


def _codes(ack: dict) -> list[str]:
    return [item["code"] for item in ack["limitations"]]


def _kinds(found: list[dict]) -> list[tuple[str, str, str]]:
    return [(item["kind"], item["legacy"]["path"], item["modern"]["path"]) for item in found]


def _bytes(root: str) -> dict[str, str]:
    projects = Path(root) / "projects"
    return {file.relative_to(projects).as_posix(): hashlib.sha256(file.read_bytes()).hexdigest() for file in sorted(projects.rglob("*")) if file.is_file()}


def _walk(value: object, where: str = "$"):
    yield where, value
    if isinstance(value, dict):
        for key, item in value.items():
            yield from _walk(item, f"{where}.{key}")
    elif isinstance(value, list):
        for position, item in enumerate(value):
            yield from _walk(item, f"{where}[{position}]")


def _signals(root: str) -> tuple[SideSignals, SideSignals]:
    found = []
    for role, project in ((LEGACY, OLD), (MODERN, NEW)):
        with graph_slice.open_readonly_slice(root, project) as opened:
            found.append(signals.read(role, capabilities.surveyed(opened)))
    return found[0], found[1]


def _capability(name: str, route: str | None = None, calls: tuple[Call, ...] = (), kind: str = "page", tokens: tuple[str, ...] = ()) -> Capability:
    return Capability(f"capability:{name}", kind, None, route, identity.route(route) if route else None, "extracted", frozenset(calls), "inferred" if calls else None, frozenset(tokens))


def _side(role: str, *items: Capability) -> SideSignals:
    cut = len({call for item in items for call in item.calls})
    return SideSignals(role, tuple(items), calls_cut=cut, calls_core=0, calls_unresolved=0, calls_without_verb=0, survey_spots=0, population_cut=False)


def _match(legacy: list[Capability], modern: list[Capability]) -> list[tuple[str, str, str]]:
    found = matcher.match(_side(LEGACY, *legacy), _side(MODERN, *modern))["correspondences"]
    return [(item["kind"], item["legacy"]["id"].split(":")[1], item["modern"]["id"].split(":")[1]) for item in found]


class ParityMatchContractTests(unittest.TestCase):
    def test_o_pedido_valido_vira_o_objeto_do_fluxo_e_o_limite_tem_padrao(self) -> None:
        request = parse_match(match_payload("C:/dados", "run"))
        limited = parse_match(match_payload("C:/dados", "read", limit=7))

        self.assertEqual((request.pair.action, request.pair.pair_id, request.pair.legacy_project_id, request.limit), ("run", PAIR, OLD, MATCH_DEFAULT_LIMIT))
        self.assertEqual((limited.pair.action, limited.limit), ("read", 7))

    def test_o_pedido_recusa_o_que_o_schema_recusa(self) -> None:
        for field, changes in (
            ("action", {"action": "open"}), ("limit", {"limit": 0}), ("limit", {"limit": 501}), ("limit", {"limit": True}), ("limit", {"limit": "10"}),
            ("mensagem", {"projectRoot": "C:/x"}), ("schema", {"schema": "ai.parity.start.v1"}), ("sides", {"sides": {"legacy": {"projectId": OLD}, "modern": {"projectId": OLD}}}),
        ):
            payload = {**match_payload("C:/dados"), **changes}
            with self.subTest(changes=changes), self.assertRaises(ContractError) as raised:
                parse_match(payload)
            self.assertEqual(str(raised.exception), field)
            # Um projeto comparado com ele mesmo tem a forma certa: quem recusa é o parser.
            self.assertEqual(support_schema.errors(_schema("ai.parity.match.start.v1"), payload) == [], field == "sides")

    def test_as_fixtures_do_schema_passam_e_falham_onde_devem(self) -> None:
        for name in ("ai.parity.match.start.v1", "ai.parity.match.ack.v1"):
            schema = _schema(name)
            for kind, passes in (("valid", True), ("invalid", False)):
                paths = sorted((FIXTURES / kind).glob(f"{name}--*.json"))
                self.assertTrue(paths, f"{name}: sem fixture {kind}")
                for path in paths:
                    with self.subTest(fixture=path.name):
                        found = support_schema.errors(schema, json.loads(path.read_text(encoding="utf-8")))
                        self.assertEqual(found == [], passes, found)

    def test_o_pedido_das_fixtures_passa_ou_falha_no_parser_como_no_schema(self) -> None:
        for path in (FIXTURES / "valid").glob("ai.parity.match.start.v1--*.json"):
            parse_match(json.loads(path.read_text(encoding="utf-8")))
        for path in (FIXTURES / "invalid").glob("ai.parity.match.start.v1--*.json"):
            with self.subTest(fixture=path.name), self.assertRaises(ContractError):
                parse_match(json.loads(path.read_text(encoding="utf-8")))

    def test_as_fixtures_validas_sao_o_que_o_fluxo_escreve(self) -> None:
        def fixture(name: str) -> dict:
            return json.loads((FIXTURES / "valid" / f"ai.parity.match.ack.v1--{name}.json").read_text(encoding="utf-8"))

        def same(ack: dict, name: str) -> None:
            wanted = fixture(name)
            ack = copy.deepcopy(ack)
            ack["generatedAt"] = wanted["generatedAt"]
            for part, field in (("space", "createdAt"), ("matching", "computedAt")):
                if ack[part][field] is not None:
                    ack[part][field] = wanted[part][field]
            with self.subTest(fixture=name):
                self.assertEqual(ack, wanted)

        with tempfile.TemporaryDirectory() as root:
            _sync(root, OLD, LEGACY_PAIR)
            same(_go(root, "run"), "lado-sem-indice")
            _sync(root, NEW, MODERN_PAIR)
            same(_go(root), "sem-casamento")
            same(_go(root, "run"), "calculado")
            same(_go(root), "lido")
            same(_go(root, limit=1), "cortado-pelo-limite")
            _sync(root, OLD, [*LEGACY_PAIR, EXTRA])
            same(_go(root), "desatualizado")
            same(_go(root, "run"), "refeito")

    def test_pedido_fora_do_contrato_volta_recusado_com_os_ids_que_forem_validos(self) -> None:
        ack = list(run_parity_match(match_payload("C:/dados", "compare")))[-1]
        broken = list(run_parity_match({"schema": "ai.parity.match.start.v1", "parityId": "x", "pairId": 7}))[-1]

        self.assertEqual((ack["status"], ack["failure"], ack["field"]), ("rejected", "CONTRACT_INVALID", "action"))
        self.assertEqual((ack["parityId"], ack["pairId"]), ("pty-cccccccccccc", PAIR))
        self.assertEqual((broken["parityId"], broken["pairId"], broken["status"]), ("", "", "rejected"))
        for item in (ack, broken, list(run_parity_match("texto"))[-1]):
            self.assertEqual(support_schema.errors(_schema("ai.parity.match.ack.v1"), item), [])

    def test_o_schema_nao_tem_campo_nem_tipo_que_carregue_probabilidade_pontuacao_ou_percentual(self) -> None:
        schema = _schema("ai.parity.match.ack.v1")
        names = [name for _, value in _walk(schema) if isinstance(value, dict) and isinstance(value.get("properties"), dict) for name in value["properties"]]
        types = [value["type"] for _, value in _walk(schema) if isinstance(value, dict) and "type" in value]
        open_objects = [where for where, value in _walk(schema) if isinstance(value, dict) and value.get("type") == "object" and "properties" in value and value.get("additionalProperties") is not False]

        self.assertEqual([name for name in names if FORBIDDEN.search(name)], [])
        self.assertNotIn("number", [name for kind in types for name in ([kind] if isinstance(kind, str) else kind)])
        self.assertEqual(open_objects, [])
        self.assertEqual(schema["$defs"]["correspondence"]["properties"]["kind"]["enum"], list(matcher.KINDS))


class ParityMatchingTests(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = temp.name

    def ack(self, action: str = "read", **changes) -> dict:
        ack = _go(self.root, action, **changes)
        self.assertEqual(support_schema.errors(_schema("ai.parity.match.ack.v1"), ack), [], ack)
        return ack

    def test_sem_espaco_ler_diz_que_nada_foi_calculado_e_nao_cria_nada(self) -> None:
        _both(self.root)

        ack = self.ack()

        self.assertEqual((ack["status"], ack["space"]["state"], ack["matching"]["state"], ack["matching"]["change"]), ("completed_with_limitations", "absent", "absent", "none"))
        self.assertEqual(_codes(ack), [report.SPACE_ABSENT, match_report.MATCH_ABSENT])
        self.assertEqual((ack["correspondences"], ack["unmatched"], ack["counts"], ack["capabilities"]), ([], {"legacy": [], "modern": []}, None, None))
        self.assertFalse((Path(self.root) / "parity").exists())

    def test_calcular_abre_o_espaco_casa_pelo_contrato_e_guarda(self) -> None:
        _both(self.root)

        ack = self.ack("run")

        self.assertEqual((ack["status"], ack["space"]["change"], ack["matching"]["state"], ack["matching"]["change"]), ("completed", "created", "ready", "computed"))
        self.assertEqual(_kinds(ack["correspondences"]), EXPECTED_PAIR)
        self.assertEqual(ack["counts"], {"correspondences": 4, "byKind": {"matched": 2, "conflicting": 1, "grouped": 0, "candidate": 1}, "byEvidence": {"route": 2, "calls": 2, "shape": 0, "name": 1}, "routeOnly": 0})
        self.assertEqual({role: [(item["capability"]["path"], item["candidates"], item["conflicting"]) for item in ack["unmatched"][role]] for role in (LEGACY, MODERN)}, {
            "legacy": [("/clientes", 1, 0), ("/relatorios", 0, 1)],
            "modern": [("/ajuda", 0, 0), ("/clientes/novo", 1, 0), ("/relatorios", 0, 1)],
        })
        stored = match_store.read(self.root, PAIR)
        self.assertEqual((list(stored.correspondences), stored.computed_at), (ack["correspondences"], ack["matching"]["computedAt"]))

    def test_cada_correspondencia_traz_as_evidencias_a_favor_as_contrarias_e_a_menor_classe(self) -> None:
        _both(self.root)

        by_route, by_calls, conflict, candidate = self.ack("run")["correspondences"]

        self.assertEqual((by_route["basis"], by_route["confidence"], [item["finding"] for item in by_route["evidence"]["for"]]), (["route", "calls"], "inferred", ["route_equal", "calls_same", "name_similar"]))
        self.assertEqual(by_route["evidence"]["against"], [])
        # Rota renomeada: as chamadas sustentam, a rota diferente fica dita como contrária, e o método sem nome de verbo casa só pelo caminho.
        self.assertEqual((by_calls["basis"], [(item["finding"], item["count"], item["verbUnknown"]) for item in by_calls["evidence"]["for"]]), (["calls"], [("calls_same", 3, 1)]))
        self.assertEqual([(item["finding"], item["legacy"], item["modern"]) for item in by_calls["evidence"]["against"]], [("route_differs", "/pedidos", "/encomendas")])
        self.assertEqual((conflict["basis"], [item["finding"] for item in conflict["evidence"]["against"]]), (["route"], ["calls_disjoint"]))
        self.assertEqual((candidate["basis"], candidate["confidence"], candidate["notCompared"]), (["name"], "ambiguous", ["calls_modern_empty"]))
        self.assertEqual(candidate["evidence"]["for"][0]["tokens"], ["cliente"])

    def test_calcular_de_novo_nao_refaz_e_ler_devolve_o_mesmo(self) -> None:
        _both(self.root)
        first = self.ack("run")

        again = self.ack("run")
        read = self.ack()

        self.assertEqual((again["space"]["change"], again["matching"]["change"], again["matching"]["computedAt"]), ("none", "none", first["matching"]["computedAt"]))
        for item in (again, read):
            self.assertEqual((item["correspondences"], item["unmatched"], item["counts"], item["capabilities"], item["blindSpots"]), (first["correspondences"], first["unmatched"], first["counts"], first["capabilities"], first["blindSpots"]))

    def test_a_revisao_de_um_lado_mudando_invalida_o_casamento_e_calcular_o_refaz(self) -> None:
        _both(self.root)
        first = self.ack("run")

        _sync(self.root, NEW, [*MODERN_PAIR, ("src/app/clientes/page.tsx", "import { api } from '../../shared/http';\n\nexport default function ClientesPage() {\n  return api.get('/api/clientes');\n}\n")])
        stale = self.ack()
        redone = self.ack("run")

        self.assertEqual((stale["space"]["state"], stale["matching"]["state"], stale["correspondences"], stale["counts"]), ("stale", "stale", [], None))
        self.assertEqual(_codes(stale), [report.SPACE_STALE, match_report.MATCH_STALE])
        self.assertEqual(stale["matching"]["computedAt"], first["matching"]["computedAt"])
        self.assertEqual((redone["space"]["change"], redone["matching"]["state"], redone["matching"]["change"]), ("rebuilt", "ready", "recomputed"))
        self.assertIn(("matched", "/clientes", "/clientes"), _kinds(redone["correspondences"]))
        self.assertEqual(redone["space"]["recorded"], {"legacy": 1, "modern": 2})

    def test_o_casamento_nunca_grava_em_nenhum_dos_dois_indices(self) -> None:
        _both(self.root)
        tables = {project: dump(index_file(self.root, project), ignore=()) for project in (OLD, NEW)}
        raw = _bytes(self.root)

        for action in ("read", "run", "run", "read"):
            self.ack(action)

        self.assertEqual({project: dump(index_file(self.root, project), ignore=()) for project in (OLD, NEW)}, tables)
        self.assertEqual(_bytes(self.root), raw)
        self.assertTrue(store.space_file(self.root, PAIR).exists())

    def test_lado_sem_indice_recusa_o_calculo_e_nada_e_guardado(self) -> None:
        _sync(self.root, OLD, LEGACY_PAIR)

        ack = self.ack("run")

        self.assertEqual((ack["status"], ack["matching"]["state"], ack["sides"]["modern"]["index"]), ("completed_with_limitations", "absent", "missing"))
        self.assertEqual(_codes(ack), [report.SIDE_NOT_INDEXED, report.SPACE_NOT_OPENED, report.SPACE_ABSENT, match_report.MATCH_NOT_RUN, match_report.MATCH_ABSENT])
        self.assertFalse((Path(self.root) / "parity").exists())
        self.assertFalse(index_file(self.root, NEW).exists())

    def test_indice_que_muda_no_meio_do_calculo_nao_deixa_casamento_guardado(self) -> None:
        _both(self.root)

        with mock.patch.object(sides, "survey", return_value=None):
            ack = self.ack("run")

        self.assertEqual((ack["matching"]["state"], _codes(ack)), ("absent", [match_report.MATCH_INDEX_CHANGED, match_report.MATCH_ABSENT]))
        self.assertIsNone(match_store.read(self.root, PAIR))

    def test_o_levantamento_de_outra_revisao_nao_e_usado(self) -> None:
        _both(self.root)
        side = sides.read(self.root, LEGACY, OLD)

        self.assertIsNotNone(sides.survey(self.root, side))
        self.assertIsNone(sides.survey(self.root, replace(side, graph_revision=side.graph_revision + 1)))
        self.assertIsNone(sides.survey(self.root, replace(side, project_id="p-cccccccccccc")))

    def test_gravar_recusa_quando_o_espaco_ja_e_de_outra_revisao(self) -> None:
        _both(self.root)
        self.ack("run")
        held = store.read(self.root, PAIR)
        other = store.Recorded(store.RecordedSide(OLD, held.legacy.graph_revision + 1), held.modern, held.created_at)

        with self.assertRaises(store.ParityError):
            match_store.write(self.root, PAIR, other, {"correspondences": [], "unmatched": {"legacy": [], "modern": []}, "summary": {}}, "2026-12-24T00:00:00.000+00:00")

        self.assertEqual(len(match_store.read(self.root, PAIR).correspondences), 4)

    def test_casamento_de_outra_versao_das_regras_conta_como_desatualizado_e_e_refeito(self) -> None:
        _both(self.root)
        first = self.ack("run")

        with mock.patch.object(matcher, "RULES", matcher.RULES + 1):
            stale = _go(self.root)
            redone = _go(self.root, "run")

        self.assertEqual((stale["matching"]["state"], stale["correspondences"], _codes(stale)), ("stale", [], [match_report.MATCH_STALE]))
        self.assertEqual((redone["space"]["change"], redone["matching"]["state"], redone["matching"]["change"]), ("none", "ready", "recomputed"))
        self.assertEqual(redone["correspondences"], first["correspondences"])

    def test_o_limite_corta_a_resposta_e_diz_quanto_ficou_de_fora(self) -> None:
        _both(self.root)
        self.ack("run")

        ack = self.ack(limit=1)

        self.assertEqual((len(ack["correspondences"]), [len(ack["unmatched"][role]) for role in (LEGACY, MODERN)]), (1, [1, 1]))
        self.assertEqual(ack["cut"], {"limit": 1, "correspondences": 3, "unmatched": {"legacy": 1, "modern": 2}, "ceiling": matcher.MAX_CORRESPONDENCES, "beyondCeiling": 0})
        self.assertEqual((ack["counts"]["correspondences"], _codes(ack)), (4, [match_report.MATCH_TRUNCATED]))

    def test_espaco_ilegivel_ou_do_esquema_antigo_vira_falha_dita_e_calcular_o_refaz(self) -> None:
        _both(self.root)
        file = store.space_file(self.root, PAIR)
        file.parent.mkdir(parents=True)
        conn = sqlite3.connect(file)
        conn.executescript("CREATE TABLE space_sides (role TEXT PRIMARY KEY, project_id TEXT NOT NULL, graph_revision INTEGER NOT NULL); CREATE TABLE space_meta (key TEXT PRIMARY KEY, value TEXT NOT NULL); PRAGMA user_version = 1;")
        conn.close()

        failed = self.ack()
        redone = self.ack("run")

        self.assertEqual((failed["status"], failed["failure"]), ("failed", STORE_UNAVAILABLE))
        self.assertEqual((redone["space"]["change"], redone["matching"]["change"], len(redone["correspondences"])), ("rebuilt", "recomputed", 4))

    def test_os_pontos_cegos_fixos_saem_em_todo_estado_e_os_observados_so_com_casamento(self) -> None:
        _both(self.root)
        fixed = [match_report.DATA_NOT_READ, match_report.NOT_EQUIVALENCE, match_report.CALLS_OUTSIDE_CORE, match_report.SHAPE_NOT_FINGERPRINT]

        absent = self.ack()
        ready = self.ack("run")
        _sync(self.root, OLD, [*LEGACY_PAIR, EXTRA])
        stale = self.ack()

        for ack in (absent, ready, stale):
            self.assertEqual([spot["kind"] for spot in ack["blindSpots"]][:4], fixed)
            self.assertNotIn(report.NO_MATCHING, [spot["kind"] for spot in ack["blindSpots"]])
            self.assertIn(report.REVISION_GRANULARITY, [spot["kind"] for spot in ack["blindSpots"]])
        observed = [(spot["kind"], spot["where"]) for spot in ready["blindSpots"][4:-1]]
        self.assertEqual(observed, [
            (match_report.CALLS_UNRESOLVED, "legacy"), (match_report.CALLS_WITHOUT_VERB, "legacy"), (match_report.SURVEY_BLIND_SPOTS, "legacy"), (match_report.SURVEY_BLIND_SPOTS, "modern"),
        ])
        self.assertEqual(len(absent["blindSpots"]), 5)

    def test_a_resposta_nao_traz_probabilidade_pontuacao_percentual_nem_estado_de_paridade(self) -> None:
        _both(self.root)

        ack = self.ack("run")

        self.assertEqual([where for where, value in _walk(ack) if isinstance(value, float)], [])
        keys = {where.rsplit(".", 1)[-1].split("[")[0] for where, _ in _walk(ack)}
        self.assertEqual(sorted(key for key in keys if FORBIDDEN.search(key)), [])
        # A prosa dos pontos cegos diz que nada sai como equivalente: o que não pode dizer isso são os dados.
        text = json.dumps({key: ack[key] for key in ("matching", "capabilities", "counts", "correspondences", "unmatched", "cut")}, ensure_ascii=False).lower()
        self.assertEqual([word for word in ("equivalent", "implemented", "migrated", "%") if word in text], [])
        self.assertEqual({item["kind"] for item in ack["correspondences"]} - set(matcher.KINDS), set())

    def test_o_corpo_e_o_mesmo_pela_operacao_direta_e_falha_do_arquivo_vira_falha_dita(self) -> None:
        _both(self.root)
        ack = self.ack("run")

        with mock.patch.object(match_store, "read", side_effect=store.ParityError("x")):
            failed = self.ack()

        self.assertEqual((failed["status"], failed["failure"], "correspondences" in failed), ("failed", STORE_UNAVAILABLE, False))
        self.assertEqual(self.ack()["correspondences"], ack["correspondences"])


class ParityMatcherRuleTests(unittest.TestCase):
    """As regras, sobre lados montados à mão: o que sustenta cada tipo e o que nunca sustenta."""

    GET_A, POST_A, GET_B, GET_C, GET_D = (identity.call(*parts) for parts in (("GET", None, "/api/a"), ("POST", None, "/api/a"), ("GET", None, "/api/b"), ("GET", None, "/api/c"), ("GET", None, "/api/d")))

    def test_nome_igual_so_abre_candidato_e_nunca_confirma(self) -> None:
        legacy = [_capability("l1", "/antigo/pedidos", tokens=("pedido",))]
        modern = [_capability("m1", "/novo/pedidos", tokens=("pedido",))]

        found = matcher.match(_side(LEGACY, *legacy), _side(MODERN, *modern))["correspondences"]

        self.assertEqual([(item["kind"], item["confidence"], item["basis"]) for item in found], [("candidate", "ambiguous", ["name"])])

    def test_nome_e_forma_nunca_mudam_o_tipo_que_o_contrato_deu(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            _both(root)
            legacy, modern = _signals(root)
        bare = [replace(side, capabilities=tuple(replace(item, tokens=frozenset()) for item in side.capabilities)) for side in (legacy, modern)]

        named = [item for item in _kinds(matcher.match(legacy, modern)["correspondences"]) if item[0] != "candidate"]
        unnamed = _kinds(matcher.match(*bare)["correspondences"])

        self.assertEqual(named, unnamed)
        for item in matcher.match(legacy, modern)["correspondences"]:
            if item["kind"] != "candidate":
                self.assertTrue(set(item["basis"]) <= {"route", "calls"}, item)

    def test_rota_igual_casa_e_rota_igual_com_chamadas_sem_nada_em_comum_vira_conflito(self) -> None:
        same = _match([_capability("l1", "/a/:id", (self.GET_A,))], [_capability("m1", "/A/[codigo]/", (self.GET_A, self.GET_B))])
        other = _match([_capability("l1", "/a", (self.GET_A,))], [_capability("m1", "/a", (self.GET_B,))])
        silent = _match([_capability("l1", "/a"), _capability("l2", "/z", (self.GET_A,))], [_capability("m1", "/a"), _capability("m2", "/y", (self.GET_B,))])

        self.assertEqual((same, other, silent), ([("matched", "l1", "m1")], [("conflicting", "l1", "m1")], [("matched", "l1", "m1")]))

    def test_chamadas_que_concordam_sem_rival_casam_e_com_rival_apontam_um_grupo(self) -> None:
        alone = _match([_capability("l1", "/x", (self.GET_A, self.POST_A))], [_capability("m1", "/y", (self.GET_A, self.POST_A))])
        rival = matcher.match(
            _side(LEGACY, _capability("l1", "/x", (self.GET_A, self.POST_A)), _capability("l2", "/w", (self.GET_A, self.POST_A, self.GET_B))),
            _side(MODERN, _capability("m1", "/y", (self.GET_A, self.POST_A))),
        )["correspondences"]

        self.assertEqual(alone, [("matched", "l1", "m1")])
        self.assertEqual([(item["kind"], item["confidence"], item["rivals"]) for item in rival], [("grouped", "ambiguous", {"legacy": 1, "modern": 0})] * 2)

    def test_chamadas_em_comum_abaixo_da_metade_do_menor_conjunto_so_abrem_candidato(self) -> None:
        legacy = [_capability("l1", "/x", (self.GET_A, self.GET_B, self.GET_C))]
        half = _match(legacy, [_capability("m1", "/y", (self.GET_A, self.GET_B, self.GET_D, self.POST_A))])
        thin = _match(legacy, [_capability("m1", "/y", (self.GET_A, self.GET_D, self.POST_A))])

        self.assertEqual((half, thin), ([("matched", "l1", "m1")], [("candidate", "l1", "m1")]))

    def test_metodo_sem_nome_de_verbo_casa_so_pelo_caminho_uma_chamada_com_uma(self) -> None:
        unknown = identity.call(None, None, "/api/a/{id}")
        found = evidence.shared(frozenset({unknown, self.GET_B}), frozenset({identity.call("DELETE", None, "/api/a/{codigo}"), identity.call("PUT", None, "/api/a/{codigo}"), self.GET_B}))

        self.assertEqual((len(found.exact), [(left.verb, right.verb) for left, right in found.by_path], [item.verb for item in found.only_modern]), (1, [("", "DELETE")], ["PUT"]))
        self.assertEqual(found.relation, evidence.CALLS_CONTAINED)

    def test_lado_sem_chamada_fora_do_nucleo_casa_so_pela_rota_e_nome_nao_compensa(self) -> None:
        legacy = _side(LEGACY, _capability("l1", "/pedidos", tokens=("pedido",)), _capability("l2", "/clientes", tokens=("cliente",)))
        modern = _side(MODERN, _capability("m1", "/pedidos", (self.GET_A,), tokens=("pedido",)), _capability("m2", "/compradores", (self.GET_B,)), _capability("m3", "/clientes/novo", (self.GET_C,), tokens=("cliente",)))

        result = matcher.match(legacy, modern)

        self.assertFalse(legacy.has_calls)
        self.assertEqual([(item["kind"], item["basis"], item["notCompared"]) for item in result["correspondences"]], [("matched", ["route"], ["calls_legacy_side"]), ("candidate", ["name"], ["calls_legacy_side"])])
        self.assertEqual((result["summary"]["counts"]["routeOnly"], [item["capability"]["id"] for item in result["unmatched"][LEGACY]]), (1, ["capability:l2"]))

    def test_layout_nao_casa_por_rota_e_endpoint_so_casa_com_endpoint_de_mesmo_verbo(self) -> None:
        layout = _match([_capability("l1", "/", (self.GET_A,))], [_capability("m1", "/", (self.GET_B,), kind="layout")])
        endpoint = _match(
            [replace(_capability("l1", "/api/x", kind="endpoint"), method="GET"), _capability("l2", "/api/x")],
            [replace(_capability("m1", "/api/x", kind="endpoint"), method="POST"), replace(_capability("m2", "/api/x", kind="endpoint"), method="get")],
        )

        self.assertEqual((layout, endpoint), ([], [("matched", "l1", "m2")]))

    def test_a_forma_so_abre_candidato_quando_e_de_uma_capacidade_so_em_cada_lado(self) -> None:
        shaped = (identity.call("GET", None, "/api/estoque"), identity.call("POST", None, "/api/estoque/ajuste"))
        renamed = (identity.call("GET", None, "/api/inventario"), identity.call("POST", None, "/api/inventario/ajuste"))
        twin = (identity.call("GET", None, "/api/deposito"), identity.call("POST", None, "/api/deposito/ajuste"))

        unique = _match([_capability("l1", "/x", shaped)], [_capability("m1", "/y", renamed)])
        repeated = _match([_capability("l1", "/x", shaped)], [_capability("m1", "/y", renamed), _capability("m2", "/z", twin)])
        single = _match([_capability("l1", "/x", shaped[:1])], [_capability("m1", "/y", renamed[:1])])

        self.assertEqual((unique, repeated, single), ([("candidate", "l1", "m1")], [], []))

    def test_o_mesmo_par_de_lados_da_sempre_o_mesmo_resultado_e_o_id_nao_depende_da_ordem(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            _both(root)
            legacy, modern = _signals(root)
        flipped = [replace(side, capabilities=tuple(reversed(side.capabilities))) for side in (legacy, modern)]

        first, second, reordered = matcher.match(legacy, modern), matcher.match(legacy, modern), matcher.match(*flipped)

        self.assertEqual(first, second)
        self.assertEqual([item["id"] for item in first["correspondences"]], [item["id"] for item in reordered["correspondences"]])
        self.assertTrue(all(re.fullmatch(r"cor-[0-9a-f]{12}", item["id"]) for item in first["correspondences"]))


class ParityIdentityTests(unittest.TestCase):
    def test_a_rota_ignora_o_jeito_de_escrever_o_parametro_a_caixa_a_barra_final_e_a_query(self) -> None:
        for written in ("/Pedidos/:id", "/pedidos/[id]/", "pedidos/{codigo}?aba=1", "/pedidos/{id}#topo"):
            self.assertEqual(identity.route(written), "/pedidos/{}", written)
        self.assertEqual((identity.route("/docs/[...slug]"), identity.route("/docs/[[...slug]]"), identity.route("/docs/*"), identity.route("/")), ("/docs/{*}", "/docs/{*}", "/docs/{*}", "/"))
        self.assertEqual(identity.route("/itens/item-{id}/ver"), "/itens/item-{}/ver")

    def test_a_chamada_guarda_o_verbo_como_escrito_e_nao_adivinha_o_que_falta(self) -> None:
        self.assertEqual(identity.call("get", "API.exemplo.com", "/a/{id}"), Call("/a/{}", "GET", "api.exemplo.com"))
        self.assertEqual(identity.call(None, None, "/a"), Call("/a", "", ""))
        self.assertEqual((identity.call("GET", None, "/a/{id}/b").shape, identity.call(None, None, "/a").shape), (("GET", 3, 1), ("?", 1, 0)))

    def test_as_palavras_do_nome_saem_sem_acento_plural_moldura_nem_parametro(self) -> None:
        self.assertEqual(identity.tokens("/painel/pedidos/[id]", "PedidosPage", "pedidos_page"), frozenset({"painel", "pedido"}))
        self.assertEqual(identity.tokens("/relatórios/novo", None, "page"), frozenset({"relatorio"}))
        self.assertEqual(identity.tokens("/:id", "", None), frozenset())

    def test_palavra_que_metade_do_lado_carrega_nao_conta_como_nome(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            _sync(root, OLD, [(path, text.replace("path: '/", "path: '/painel/")) for path, text in LEGACY_PAIR])
            with graph_slice.open_readonly_slice(root, OLD) as opened:
                found = signals.read(LEGACY, capabilities.surveyed(opened))

        self.assertEqual([(item.path, sorted(item.tokens)) for item in found.capabilities], [
            ("/painel/clientes", ["cliente"]), ("/painel/entrar", ["entrar"]), ("/painel/pedidos", ["pedido"]), ("/painel/relatorios", ["relatorio"]),
        ])

    def test_o_recorte_deixa_de_fora_a_chamada_do_nucleo_comum_e_a_sem_caminho_e_conta_as_duas(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            _both(root)
            legacy, modern = _signals(root)

        self.assertEqual((legacy.calls_cut, legacy.calls_core, legacy.calls_unresolved, legacy.calls_without_verb), (6, 0, 3, 1))
        self.assertEqual((modern.calls_cut, modern.calls_unresolved, [len(item.calls) for item in modern.capabilities]), (5, 0, [0, 0, 3, 1, 1]))
        self.assertTrue(all(item.calls_confidence == "inferred" for item in legacy.capabilities))


if __name__ == "__main__":
    unittest.main()
