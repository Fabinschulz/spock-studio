"""O histórico do git no índice: os commits entram por um escopo próprio, não se misturam com os arquivos e só aparecem para quem
pergunta por um arquivo."""

import sqlite3
import tempfile
import unittest
from pathlib import Path

import _paths  # noqa: F401

from contracts.messages import ContractError, parse_search, parse_sync
from knowledge import activity, index, retrieval
from knowledge.lookup import lookup

PROJECT = "p-aaaaaaaaaaaa"


def _hash(seed: int) -> str:
    return f"{seed:x}".rjust(64, "0")


def _commit(sha: str, day: str, subject: str, files: list[str], seed: int) -> dict:
    text = f"# Commit {sha}: {subject}\nData: {day}\nCorpo do commit {sha}.\nArquivos tocados ({len(files)}):\n" + "\n".join(f"- {f}" for f in files)
    return {"path": f"@activity/{sha}.md", "hash": _hash(seed), "text": text, "touches": files}


def _file(path: str, text: str, seed: int) -> dict:
    return {"path": path, "hash": _hash(1000 + seed), "text": text}


def _paths_in(root: str) -> list[str]:
    conn = sqlite3.connect(Path(root) / "projects" / PROJECT / "knowledge" / "index.sqlite")
    try:
        return [row[0] for row in conn.execute("SELECT path FROM documents ORDER BY path")]
    finally:
        conn.close()


class ActivityScopeTests(unittest.TestCase):
    def setUp(self) -> None:
        self._temp = tempfile.TemporaryDirectory()
        self.root = self._temp.name
        self.addCleanup(self._temp.cleanup)

    def _activity(self, sources: list[dict], **extra) -> dict:
        return index.sync(self.root, PROJECT, sources, "activity", **extra)

    def test_a_lista_de_arquivos_nao_apaga_commits_e_os_commits_nao_apagam_arquivos(self) -> None:
        index.sync(self.root, PROJECT, [_file("src/frete.py", "def calcular_frete():\n    return 1\n", 1)])
        self._activity([_commit("aaa1111111", "2026-12-01", "Corrige o frete", ["src/frete.py"], 1)])
        self.assertEqual(["@activity/aaa1111111.md", "src/frete.py"], _paths_in(self.root))

        index.sync(self.root, PROJECT, [_file("src/frete.py", "def calcular_frete():\n    return 2\n", 2)])
        self.assertIn("@activity/aaa1111111.md", _paths_in(self.root))

        self._activity([_commit("bbb2222222", "2026-12-02", "Outro", ["src/outro.py"], 2)])
        self.assertEqual(["@activity/aaa1111111.md", "@activity/bbb2222222.md", "src/frete.py"], _paths_in(self.root))

    def test_commit_na_lista_de_arquivos_e_ignorado(self) -> None:
        index.sync(self.root, PROJECT, [_commit("ccc3333333", "2026-12-01", "x", ["a.py"], 3)])
        self.assertEqual([], _paths_in(self.root))

    def test_o_acrescimo_nao_apaga_commit_nenhum(self) -> None:
        self._activity([_commit("aaa1111111", "2026-12-01", "Primeiro", ["a.py"], 1)])
        stats = self._activity([_commit("bbb2222222", "2026-12-02", "Segundo", ["a.py"], 2)])
        self.assertEqual(2, len(_paths_in(self.root)))
        self.assertEqual(0, stats["removed"])

    def test_remove_apaga_so_o_pedido_e_keep_fica_com_os_mais_recentes(self) -> None:
        self._activity([_commit(f"d{n}00000000", f"2026-12-0{n}", f"Commit {n}", ["a.py"], n) for n in range(1, 6)])
        self._activity([], remove=("@activity/d100000000.md",))
        self.assertNotIn("@activity/d100000000.md", _paths_in(self.root))
        self._activity([], keep=2)
        self.assertEqual(["@activity/d400000000.md", "@activity/d500000000.md"], _paths_in(self.root))

    def test_commit_igual_nao_e_regravado(self) -> None:
        commit = _commit("aaa1111111", "2026-12-01", "Corrige", ["a.py"], 1)
        self.assertEqual(1, self._activity([commit])["updated"])
        again = self._activity([{"path": commit["path"], "hash": commit["hash"]}])
        self.assertEqual((0, 1), (again["updated"], again["unchanged"]))


class ActivityQueryTests(unittest.TestCase):
    def setUp(self) -> None:
        self._temp = tempfile.TemporaryDirectory()
        self.root = self._temp.name
        self.addCleanup(self._temp.cleanup)
        index.sync(self.root, PROJECT, [_file("src/frete.py", "def calcular_frete():\n    return 1\n", 1), _file("src/outro.py", "x = 1\n", 2)])
        index.sync(self.root, PROJECT, [
            _commit("aaa1111111", "2026-11-20", "Cria o cálculo de frete", ["src/frete.py"], 1),
            _commit("bbb2222222", "2026-12-02", "Frete passa a considerar o peso", ["src/frete.py", "src/outro.py"], 2),
            _commit("ccc3333333", "2026-12-01", "Ajusta outro", ["src/outro.py"], 3),
        ], "activity")

    def _search(self, **extra) -> dict:
        return lookup(parse_search({
            "schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "src/frete.py", "knowledgeRoot": self.root, "limit": 5, **extra,
        }))

    def test_por_que_o_arquivo_mudou_volta_com_os_commits_do_mais_novo_ao_mais_antigo(self) -> None:
        found = self._search(touching="src/frete.py")
        self.assertEqual(["@activity/bbb2222222.md", "@activity/aaa1111111.md"], [hit["filePath"] for hit in found["hits"]])
        self.assertIn("Frete passa a considerar o peso", found["hits"][0]["body"])
        self.assertTrue(found["indexed"])

    def test_arquivo_sem_commit_volta_vazio_e_o_limite_vale(self) -> None:
        self.assertEqual([], self._search(touching="src/nunca.py")["hits"])
        self.assertEqual(1, len(self._search(touching="src/outro.py", limit=1)["hits"]))

    def test_a_busca_comum_nao_traz_commit_nem_o_mapa_de_arquivos_os_enxerga(self) -> None:
        hits = retrieval.search(self.root, PROJECT, "frete peso cálculo", 10)
        self.assertTrue(hits)
        self.assertFalse([hit for hit in hits if hit["filePath"].startswith("@activity/")])
        self.assertEqual([], index.symbols(self.root, PROJECT, ["Commit"], 10))
        self.assertTrue(activity.history(self.root, PROJECT, "src/frete.py"))

    def test_a_busca_so_com_o_prefixo_de_atividade_acha_o_commit(self) -> None:
        hits = index.lexical(self.root, PROJECT, "peso", 10, ("@activity/",))
        self.assertEqual(["@activity/bbb2222222.md"], sorted({hit["filePath"] for hit in hits}))

    def test_o_mapa_pela_busca_devolve_as_relacoes_e_nenhum_trecho(self) -> None:
        found = self._search(around="src")
        self.assertEqual([], found["hits"])
        self.assertEqual(2, found["members"])
        self.assertTrue(found["indexed"])

    def test_contrato_recusa_o_que_nao_e_caminho_do_projeto(self) -> None:
        for bad in ("..\\x", "a/../b"):
            with self.assertRaises(ContractError):
                self._search(touching=bad)
        for bad in ("..\\x", "a/../b"):
            with self.assertRaises(ContractError):
                self._search(around=bad)
        with self.assertRaises(ContractError):
            parse_sync({"schema": "ai.knowledge.sync.v1", "projectId": PROJECT, "knowledgeRoot": self.root, "sources": [], "keep": 3})
        with self.assertRaises(ContractError):
            parse_sync({"schema": "ai.knowledge.sync.v1", "projectId": PROJECT, "knowledgeRoot": self.root, "sources": [], "scope": "outro"})
        ok = parse_sync({"schema": "ai.knowledge.sync.v1", "projectId": PROJECT, "knowledgeRoot": self.root, "sources": [], "scope": "activity", "keep": 3})
        self.assertEqual(("activity", 3), (ok.scope, ok.keep))


if __name__ == "__main__":
    unittest.main()
