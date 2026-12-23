"""O espaço de comparação de um par pelos índices de verdade: contrato, os dois lados lidos somente para leitura, o armazenamento do par, a invalidação pela revisão e os estados que nunca saem calados."""

import copy
import hashlib
import json
import sqlite3
import tempfile
import unittest
from pathlib import Path

import _paths  # noqa: F401
import support_schema
from support_analysis import dump, source

from contracts.messages import ContractError
from contracts.parity import LEGACY, MODERN, ParityRequest, parse_parity
from knowledge import index as rag
from knowledge import revisions
from knowledge import store as index_store
from knowledge.analysis import slice as graph_slice
from knowledge.parity import report, sides, space, store
from knowledge.store import index_file
from workflows.parity.run import STORE_UNAVAILABLE, run_parity

CONTRACTS = Path(__file__).resolve().parents[2] / "contracts"
SCHEMAS = CONTRACTS / "schemas" / "intelligence"
FIXTURES = CONTRACTS / "fixtures" / "intelligence"
OLD, NEW = "p-aaaaaaaaaaaa", "p-bbbbbbbbbbbb"
PAIR = "pair-dddddddddddd"
LEGACY_SOURCES = [
    ("lib/telas/pedidos.dart", "import '../servicos/api.dart';\n"),
    ("lib/servicos/api.dart", "class Api {}\n"),
    ("tool/gera.go", "package main\n"),
]
MODERN_SOURCES = [
    ("src/app/pedidos/page.tsx", "import { api } from '../../lib/api';\n"),
    ("src/lib/api.ts", "export const api = 1;\n"),
]
MORE_LEGACY = ("lib/telas/clientes.dart", "import '../servicos/api.dart';\n")


def _schema(name: str) -> dict:
    return json.loads((SCHEMAS / f"{name}.schema.json").read_text(encoding="utf-8"))


def _payload(root: str, action: str = "status", **changes) -> dict:
    return {
        "schema": "ai.parity.start.v1", "parityId": "pty-cccccccccccc", "pairId": PAIR, "action": action, "knowledgeRoot": root,
        "sides": {"legacy": {"projectId": OLD}, "modern": {"projectId": NEW}}, **changes,
    }


def _sync(root: str, project: str, sources: list[tuple[str, str]]) -> None:
    rag.sync(root, project, [source(path, text) for path, text in sources])


def _both(root: str) -> None:
    _sync(root, OLD, LEGACY_SOURCES)
    _sync(root, NEW, MODERN_SOURCES)


def _go(root: str, action: str = "status") -> dict:
    return list(run_parity(_payload(root, action)))[-1]


def _codes(ack: dict) -> list[str]:
    return [item["code"] for item in ack["limitations"]]


def _bytes(root: str) -> dict[str, str]:
    """Todo arquivo das pastas dos projetos, não só o índice: um diário ou arquivo auxiliar novo do SQLite também seria gravação."""
    projects = Path(root) / "projects"
    return {file.relative_to(projects).as_posix(): hashlib.sha256(file.read_bytes()).hexdigest() for file in sorted(projects.rglob("*")) if file.is_file()}


def _tables(root: str) -> dict[str, dict]:
    return {project: dump(index_file(root, project), ignore=()) for project in (OLD, NEW)}


def _numbers(value: object, found: list[str] | None = None, where: str = "$") -> list[str]:
    """Onde a resposta carrega número que não é inteiro: percentual e nota não cabem no contrato."""
    found = [] if found is None else found
    if isinstance(value, float):
        found.append(where)
    elif isinstance(value, dict):
        for key, item in value.items():
            _numbers(item, found, f"{where}.{key}")
    elif isinstance(value, list):
        for position, item in enumerate(value):
            _numbers(item, found, f"{where}[{position}]")
    return found


class ParityContractTests(unittest.TestCase):
    def test_o_pedido_valido_vira_o_objeto_do_fluxo(self) -> None:
        request = parse_parity(_payload("C:/dados", "open"))

        self.assertEqual(request, ParityRequest("pty-cccccccccccc", PAIR, "open", "C:/dados", OLD, NEW))
        self.assertEqual((request.project_of(LEGACY), request.project_of(MODERN)), (OLD, NEW))

    def test_o_pedido_recusa_o_que_o_schema_recusa(self) -> None:
        schema = _schema("ai.parity.start.v1")
        cases = {
            "schema": {"schema": "ai.parity.start.v2"},
            "action": {"action": "compare"},
            "mensagem": {"projectRoot": "C:/projetos/legado"},
            "parityId": {"parityId": "pty-1"},
            "pairId": {"pairId": OLD},
            "knowledgeRoot": {"knowledgeRoot": ""},
            "sides": {"sides": {"legacy": {"projectId": OLD}}},
            "sides.legacy": {"sides": {"legacy": {"projectId": OLD, "root": "C:/x"}, "modern": {"projectId": NEW}}},
            "projectId": {"sides": {"legacy": {"projectId": "legado"}, "modern": {"projectId": NEW}}},
        }
        for field, change in cases.items():
            with self.subTest(field=field):
                with self.assertRaises(ContractError) as raised:
                    parse_parity(_payload("C:/dados", **change))
                self.assertEqual(str(raised.exception), field)
                self.assertTrue(support_schema.errors(schema, _payload("C:/dados", **change)))

    def test_um_projeto_comparado_com_ele_mesmo_nao_e_um_par(self) -> None:
        with self.assertRaises(ContractError) as raised:
            parse_parity(_payload("C:/dados", sides={"legacy": {"projectId": OLD}, "modern": {"projectId": OLD}}))

        self.assertEqual(str(raised.exception), "sides")

    def test_as_fixtures_do_schema_passam_e_falham_onde_devem(self) -> None:
        for name in ("ai.parity.start.v1", "ai.parity.ack.v1"):
            schema = _schema(name)
            for kind, passes in (("valid", True), ("invalid", False)):
                paths = sorted((FIXTURES / kind).glob(f"{name}--*.json"))
                self.assertTrue(paths, f"{name}: sem fixture {kind}")
                for path in paths:
                    with self.subTest(fixture=path.name):
                        found = support_schema.errors(schema, json.loads(path.read_text(encoding="utf-8")))
                        self.assertEqual(found == [], passes, found)

    def test_o_pedido_das_fixtures_passa_ou_falha_no_parser_como_no_schema(self) -> None:
        for path in (FIXTURES / "valid").glob("ai.parity.start.v1--*.json"):
            parse_parity(json.loads(path.read_text(encoding="utf-8")))
        for path in (FIXTURES / "invalid").glob("ai.parity.start.v1--*.json"):
            with self.subTest(fixture=path.name), self.assertRaises(ContractError):
                parse_parity(json.loads(path.read_text(encoding="utf-8")))

    def test_a_fixture_do_espaco_aberto_e_o_que_o_fluxo_escreve(self) -> None:
        fixture = json.loads((FIXTURES / "valid" / "ai.parity.ack.v1--aberto.json").read_text(encoding="utf-8"))
        with tempfile.TemporaryDirectory() as root:
            _both(root)
            ack = _go(root, "open")

        ack["generatedAt"] = fixture["generatedAt"]
        ack["space"]["createdAt"] = fixture["space"]["createdAt"]
        self.assertEqual(ack, fixture)

    def test_pedido_fora_do_contrato_volta_recusado_com_os_ids_que_forem_validos(self) -> None:
        ack = list(run_parity(_payload("C:/dados", action="compare")))[-1]
        broken = list(run_parity({"schema": "ai.parity.start.v1", "parityId": "x", "pairId": 7}))[-1]

        self.assertEqual((ack["status"], ack["failure"], ack["field"]), ("rejected", "CONTRACT_INVALID", "action"))
        self.assertEqual((ack["parityId"], ack["pairId"]), ("pty-cccccccccccc", PAIR))
        self.assertEqual((broken["parityId"], broken["pairId"], broken["status"]), ("", "", "rejected"))
        for item in (ack, broken, list(run_parity("texto"))[-1]):
            self.assertEqual(support_schema.errors(_schema("ai.parity.ack.v1"), item), [])


class ParitySpaceTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.root = self._tmp.name
        self.addCleanup(self._tmp.cleanup)
        self.schema = _schema("ai.parity.ack.v1")

    def ack(self, action: str = "status") -> dict:
        found = _go(self.root, action)
        self.assertEqual(support_schema.errors(self.schema, found), [])
        self.assertEqual(_numbers(found), [])
        return found

    def test_sem_espaco_o_estado_e_dito_e_as_revisoes_dos_dois_lados_vem_lidas(self) -> None:
        _both(self.root)

        ack = self.ack()

        self.assertEqual(ack["status"], "completed_with_limitations")
        self.assertEqual(ack["space"], {"state": "absent", "change": "none", "createdAt": None, "recorded": None, "stale": {"checked": False, "sides": []}})
        self.assertEqual(ack["sides"]["legacy"], {"projectId": OLD, "index": "read", "graphRevision": 1, "schemaVersion": index_store.SCHEMA_VERSION, "files": 3})
        self.assertEqual(ack["sides"]["modern"], {"projectId": NEW, "index": "read", "graphRevision": 1, "schemaVersion": index_store.SCHEMA_VERSION, "files": 2})
        self.assertEqual(_codes(ack), [report.SPACE_ABSENT])
        self.assertFalse(store.space_file(self.root, PAIR).exists())

    def test_abrir_grava_a_revisao_de_cada_lado_e_o_estado_passa_a_pronto(self) -> None:
        _both(self.root)

        opened = self.ack("open")
        again = self.ack("open")
        status = self.ack()

        self.assertEqual((opened["status"], opened["space"]["state"], opened["space"]["change"]), ("completed", "ready", "created"))
        self.assertEqual(opened["space"]["recorded"], {"legacy": 1, "modern": 1})
        self.assertEqual(opened["space"]["stale"], {"checked": True, "sides": []})
        self.assertEqual((again["space"]["change"], again["space"]["createdAt"]), ("none", opened["space"]["createdAt"]))
        self.assertEqual((status["status"], status["space"]), ("completed", again["space"]))
        self.assertEqual(store.read(self.root, PAIR), store.Recorded(store.RecordedSide(OLD, 1), store.RecordedSide(NEW, 1), opened["space"]["createdAt"]))

    def test_a_revisao_de_qualquer_lado_mudando_desatualiza_o_espaco_e_abrir_de_novo_o_refaz(self) -> None:
        _both(self.root)
        first = self.ack("open")

        _sync(self.root, OLD, [MORE_LEGACY])
        stale = self.ack()
        rebuilt = self.ack("open")
        _sync(self.root, NEW, [("src/app/clientes/page.tsx", "import { api } from '../../lib/api';\n")])
        other = self.ack()

        self.assertEqual((stale["status"], stale["space"]["state"], stale["space"]["change"]), ("completed_with_limitations", "stale", "none"))
        self.assertEqual(stale["space"]["stale"], {"checked": True, "sides": ["legacy"]})
        self.assertEqual((stale["space"]["recorded"], stale["sides"]["legacy"]["graphRevision"]), ({"legacy": 1, "modern": 1}, 2))
        self.assertEqual(_codes(stale), [report.SPACE_STALE])
        self.assertIn("legado", stale["limitations"][0]["message"])
        self.assertEqual((rebuilt["status"], rebuilt["space"]["state"], rebuilt["space"]["change"]), ("completed", "ready", "rebuilt"))
        self.assertEqual(rebuilt["space"]["recorded"], {"legacy": 2, "modern": 1})
        self.assertNotEqual(rebuilt["space"]["createdAt"], first["space"]["createdAt"])
        self.assertEqual(other["space"]["stale"]["sides"], ["modern"])

    def test_a_comparacao_nunca_grava_em_nenhum_dos_dois_indices(self) -> None:
        _both(self.root)
        tables, raw = _tables(self.root), _bytes(self.root)

        for action in ("status", "open", "status", "open", "drop", "open"):
            self.ack(action)

        self.assertEqual(_tables(self.root), tables)
        self.assertEqual(_bytes(self.root), raw)

    def test_a_fatia_somente_leitura_recusa_gravacao_e_nao_cria_indice(self) -> None:
        _sync(self.root, OLD, LEGACY_SOURCES)

        with graph_slice.open_readonly_slice(self.root, OLD) as found:
            self.assertEqual(found.revision, 1)
            with self.assertRaises(sqlite3.OperationalError):
                found._conn.execute("INSERT INTO index_meta(key, value) VALUES ('x', 'y')")
        with graph_slice.open_readonly_slice(self.root, NEW) as missing:
            self.assertIsNone(missing)

        self.assertFalse(index_file(self.root, NEW).exists())

    def test_apagar_o_espaco_nao_altera_o_conhecimento_de_nenhum_projeto(self) -> None:
        _both(self.root)
        self.ack("open")
        tables, raw = _tables(self.root), _bytes(self.root)
        file = store.space_file(self.root, PAIR)
        self.assertTrue(file.exists())
        self.assertNotIn("projects", file.relative_to(Path(self.root).resolve()).parts)

        dropped = self.ack("drop")
        again = self.ack("drop")

        self.assertEqual((dropped["status"], dropped["space"]["state"], dropped["space"]["change"]), ("completed", "absent", "dropped"))
        self.assertEqual({side["index"] for side in dropped["sides"].values()}, {"skipped"})
        self.assertEqual((again["space"]["change"], _codes(again)), ("none", [report.SPACE_ABSENT]))
        self.assertFalse(file.parent.exists())
        self.assertEqual(_tables(self.root), tables)
        self.assertEqual(_bytes(self.root), raw)
        for project, path in ((OLD, "lib/servicos/api.dart"), (NEW, "src/lib/api.ts")):
            self.assertIn(path, [item["path"] for item in rag.manifest(self.root, project)])
        self.assertEqual(revisions.current(self.root, OLD)["revision"], 1)

    def test_apagar_nao_abre_indice_nenhum(self) -> None:
        _both(self.root)
        self.ack("open")
        opened: list[str] = []
        original = sides.read
        sides.read = lambda *args: opened.append(args[1]) or original(*args)
        self.addCleanup(setattr, sides, "read", original)

        self.ack("drop")

        self.assertEqual(opened, [])

    def test_lado_sem_indice_vira_limitacao_e_o_espaco_nao_e_aberto(self) -> None:
        _sync(self.root, OLD, LEGACY_SOURCES)

        status = self.ack()
        opened = self.ack("open")

        self.assertEqual(status["sides"]["modern"], {"projectId": NEW, "index": "missing", "graphRevision": None, "schemaVersion": None, "files": 0})
        self.assertEqual(_codes(status), [report.SIDE_NOT_INDEXED, report.SPACE_ABSENT])
        self.assertEqual(status["limitations"][0]["side"], "modern")
        self.assertEqual((opened["status"], opened["space"]["state"], opened["space"]["change"]), ("completed_with_limitations", "absent", "none"))
        self.assertEqual(_codes(opened), [report.SIDE_NOT_INDEXED, report.SPACE_NOT_OPENED, report.SPACE_ABSENT])
        self.assertFalse(store.space_file(self.root, PAIR).exists())
        self.assertFalse(index_file(self.root, NEW).exists())

    def test_indice_de_outra_versao_do_esquema_e_dito_e_nao_e_refeito(self) -> None:
        _both(self.root)
        self.ack("open")
        file = index_file(self.root, OLD)
        conn = sqlite3.connect(file)
        conn.execute("PRAGMA user_version = 11")
        conn.commit()
        conn.close()
        raw = file.read_bytes()

        status = self.ack()
        opened = self.ack("open")

        self.assertEqual(status["sides"]["legacy"], {"projectId": OLD, "index": "schema_mismatch", "graphRevision": None, "schemaVersion": 11, "files": 0})
        self.assertEqual(_codes(status), [report.SIDE_INDEX_SCHEMA, report.SPACE_UNVERIFIED])
        self.assertEqual((status["space"]["state"], status["space"]["stale"]), ("unverified", {"checked": False, "sides": []}))
        self.assertIn("versão 11", status["limitations"][0]["message"])
        self.assertEqual((opened["space"]["change"], _codes(opened)), ("none", [report.SIDE_INDEX_SCHEMA, report.SPACE_NOT_OPENED, report.SPACE_UNVERIFIED]))
        # ``store.session`` refaria o índice de outra versão: a leitura da comparação não pode passar por ela.
        self.assertEqual(file.read_bytes(), raw)

    def test_indice_que_nao_abre_e_indice_sem_revisao_viram_limitacao(self) -> None:
        _sync(self.root, OLD, LEGACY_SOURCES)
        broken = index_file(self.root, NEW)
        broken.parent.mkdir(parents=True)
        broken.write_bytes(b"isto nao e um banco")

        unavailable = self.ack()
        broken.unlink()
        with index_store.session(broken):
            pass
        empty = self.ack("open")

        self.assertEqual((unavailable["sides"]["modern"]["index"], _codes(unavailable)), ("unavailable", [report.SIDE_INDEX_UNAVAILABLE, report.SPACE_ABSENT]))
        self.assertEqual((empty["sides"]["modern"]["index"], empty["sides"]["modern"]["graphRevision"]), ("read", None))
        self.assertEqual(_codes(empty), [report.SIDE_NO_REVISION, report.SPACE_NOT_OPENED, report.SPACE_ABSENT])
        self.assertFalse(store.space_file(self.root, PAIR).exists())

    def test_espaco_ilegivel_vira_falha_dita_no_estado_e_e_refeito_ao_abrir(self) -> None:
        _both(self.root)
        file = store.space_file(self.root, PAIR)
        file.parent.mkdir(parents=True)
        file.write_bytes(b"isto nao e um banco")

        failed = _go(self.root)
        opened = self.ack("open")

        self.assertEqual((failed["status"], failed["failure"]), ("failed", STORE_UNAVAILABLE))
        self.assertEqual(support_schema.errors(self.schema, failed), [])
        self.assertNotIn("space", failed)
        self.assertEqual((opened["space"]["state"], opened["space"]["change"]), ("ready", "rebuilt"))

    def test_o_espaco_de_outro_par_de_projetos_no_mesmo_id_conta_como_desatualizado(self) -> None:
        _both(self.root)
        store.create(self.root, PAIR, store.RecordedSide("p-eeeeeeeeeeee", 1), store.RecordedSide(NEW, 1), "2026-12-23T11:00:00.000+00:00")

        self.assertEqual(self.ack()["space"]["stale"], {"checked": True, "sides": ["legacy"]})

    def test_pontos_cegos_saem_sempre_e_trazem_o_que_o_indice_de_cada_lado_nao_le(self) -> None:
        _both(self.root)

        ack = self.ack("open")
        dropped = self.ack("drop")

        kinds = [(item["kind"], item["where"]) for item in ack["blindSpots"]]
        self.assertEqual(kinds, [(report.NO_MATCHING, None), (report.REVISION_GRANULARITY, None), ("unmapped_languages", "legacy")])
        self.assertIn("go: 1", ack["blindSpots"][2]["detail"])
        self.assertEqual([item["kind"] for item in dropped["blindSpots"]], [report.NO_MATCHING, report.REVISION_GRANULARITY])

    def test_a_resposta_nao_traz_correspondencia_percentual_nem_caminho_de_arquivo(self) -> None:
        _both(self.root)

        text = json.dumps(self.ack("open"), ensure_ascii=False)

        for word in ("equivalent", "percent", "score", "matches", "lib/", "src/", ".dart", ".tsx", self.root):
            self.assertNotIn(word, text)

    def test_o_arquivo_do_par_fica_fora_das_pastas_dos_indices_e_o_id_e_conferido(self) -> None:
        file = store.space_file(self.root, PAIR)

        self.assertEqual(file, Path(self.root).resolve() / "parity" / PAIR / "space.sqlite")
        for bad in ("../projects/" + OLD, OLD, "pair-1", "", None):
            with self.subTest(pair=bad), self.assertRaises(store.ParityError):
                store.space_file(self.root, bad)

    def test_o_corpo_de_status_e_o_mesmo_pela_operacao_direta(self) -> None:
        _both(self.root)
        request = parse_parity(_payload(self.root))

        body = space.run(request, "2026-12-23T12:00:00.000+00:00")
        ack = copy.deepcopy(self.ack())

        self.assertEqual({name: ack[name] for name in body}, body)


if __name__ == "__main__":
    unittest.main()
