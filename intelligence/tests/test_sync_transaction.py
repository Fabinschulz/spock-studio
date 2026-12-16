"""Uma sincronização grava em disco uma vez. Antes, cada documento abria e fechava a própria transação: num projeto grande, a
gravação por documento era quase todo o tempo da rodada."""

import sqlite3
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import _paths  # noqa: F401

from knowledge import index as rag
from knowledge import store

PROJECT = "p-aaaaaaaaaaaa"


def _sources(count: int, version: str = "a") -> list[dict]:
    return [
        {
            "path": f"docs/guia{i:03d}.md",
            "hash": f"{i:02x}".rjust(63, "0") + version,
            "text": f"# Guia {i} ({version})\n\n## Frete\n\nO frete {i} sai pela transportadora {i}.\n\n## Estoque\n\nO estoque {i} fica no armazém.\n",
        }
        for i in range(count)
    ]


def _dump(root: str) -> dict:
    path = Path(root) / "projects" / PROJECT / "knowledge" / "index.sqlite"
    conn = sqlite3.connect(path)
    try:
        return {
            "documents": conn.execute("SELECT path, content_hash, version, language, module, technologies FROM documents ORDER BY path").fetchall(),
            "chunks": conn.execute("SELECT chunk_id, path, content_hash, kind, heading, start_line, body FROM chunks ORDER BY chunk_id").fetchall(),
            "fts": conn.execute("SELECT chunk_id, body, terms, project_id FROM chunks_fts ORDER BY chunk_id").fetchall(),
            "symbols": conn.execute("SELECT name, tail, chunk_id, path FROM symbols ORDER BY chunk_id, name").fetchall(),
        }
    finally:
        conn.close()


class SyncTransactionTests(unittest.TestCase):
    def _traced(self, statements: list[str]):
        real = sqlite3.connect

        def connect(*args, **kwargs):
            conn = real(*args, **kwargs)
            conn.set_trace_callback(statements.append)
            return conn

        return mock.patch.object(rag.sqlite3, "connect", connect)

    def test_a_sincronizacao_grava_uma_vez_e_a_lista_sem_mudanca_nao_pede_a_trava_de_escrita(self) -> None:
        sources = _sources(12)
        statements: list[str] = []
        with tempfile.TemporaryDirectory() as root:
            with self._traced(statements):
                stats = rag.sync(root, PROJECT, sources)
            self.assertEqual((stats["updated"], stats["documents"], stats["valid"]), (12, 12, True))
            self.assertEqual(statements.count("BEGIN IMMEDIATE"), 1)
            self.assertEqual(statements.count("RELEASE documento"), 12)
            # O commit do fim da sessão é o único depois que a escrita começa: nenhum documento grava sozinho.
            self.assertEqual(statements[statements.index("BEGIN IMMEDIATE"):].count("COMMIT"), 1)

            statements.clear()
            with self._traced(statements):
                same = rag.sync(root, PROJECT, [{"path": source["path"], "hash": source["hash"]} for source in sources])
            self.assertEqual((same["updated"], same["unchanged"], same["pending"], same["removed"]), (0, 12, 0, 0))
            self.assertFalse([statement for statement in statements if statement.startswith(("BEGIN", "SAVEPOINT", "INSERT", "DELETE"))])

            statements.clear()
            with self._traced(statements):
                removed = rag.sync(root, PROJECT, [{"path": source["path"], "hash": source["hash"]} for source in sources[:10]])
            self.assertEqual((removed["removed"], removed["documents"]), (2, 10))
            self.assertEqual(statements.count("BEGIN IMMEDIATE"), 1)

    def test_o_indice_fica_igual_ao_de_uma_gravacao_por_documento(self) -> None:
        first, second = _sources(15), _sources(9, "b") + _sources(15)[12:]
        with tempfile.TemporaryDirectory() as one, tempfile.TemporaryDirectory() as each:
            together = [rag.sync(one, PROJECT, first), rag.sync(one, PROJECT, second)]
            # Sem abrir a transação, o SAVEPOINT de cada documento abre e grava a dele: era assim antes.
            with mock.patch.object(store, "begin", lambda conn: None):
                apart = [rag.sync(each, PROJECT, first), rag.sync(each, PROJECT, second)]
            self.assertEqual(together, apart)
            self.assertEqual(together[1]["updated"], 9)
            self.assertEqual(together[1]["removed"], 3)
            self.assertEqual(_dump(one), _dump(each))
            self.assertEqual(rag.lexical(one, PROJECT, "frete transportadora"), rag.lexical(each, PROJECT, "frete transportadora"))

    def test_falha_no_meio_desfaz_a_sincronizacao_inteira_e_a_seguinte_refaz(self) -> None:
        sources = _sources(6)
        real = rag.chunk

        def quebra(path: str, text: str) -> list:
            if path == "docs/guia004.md":
                raise sqlite3.OperationalError("disco cheio")
            return real(path, text)

        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, sources[:2])
            before = _dump(root)
            with mock.patch.object(rag, "chunk", quebra), self.assertRaises(rag.KnowledgeError):
                rag.sync(root, PROJECT, sources)
            # Nada da sincronização que falhou ficou: nem os documentos gravados antes da falha.
            self.assertEqual(_dump(root), before)
            self.assertEqual(len(rag.manifest(root, PROJECT)), 2)

            again = rag.sync(root, PROJECT, sources)
            self.assertEqual((again["updated"], again["unchanged"], again["documents"], again["valid"]), (4, 2, 6, True))

    def test_documento_recusado_no_meio_nao_leva_os_outros_junto(self) -> None:
        sources = _sources(5)
        real = rag.chunk

        def repete(path: str, text: str) -> list:
            pieces = real(path, text)
            return pieces + pieces if path == "docs/guia002.md" else pieces

        with tempfile.TemporaryDirectory() as root:
            with mock.patch.object(rag, "chunk", repete), mock.patch("sys.stderr"):
                stats = rag.sync(root, PROJECT, sources)
            self.assertEqual((stats["documents"], stats["valid"]), (4, False))
            self.assertEqual(sorted(item["path"] for item in rag.manifest(root, PROJECT)),
                             [source["path"] for source in sources if source["path"] != "docs/guia002.md"])


if __name__ == "__main__":
    unittest.main()
