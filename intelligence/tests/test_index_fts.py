"""O FTS acompanha os trechos pelo ``rowid`` (igual ao ``chunk_no``): regravar ou remover um documento tira os trechos dele do FTS por busca
direta, sem varrer a tabela, e a busca nunca devolve um trecho que já saiu."""

import hashlib
import sqlite3
import tempfile
import unittest
from contextlib import closing
from unittest import mock

import _paths  # noqa: F401

from knowledge import index as rag
from knowledge import store

PROJECT = "p-eeeeeeeeeeee"


def _doc(path: str, text: str) -> dict:
    return {"path": path, "hash": hashlib.sha256(text.encode("utf-8")).hexdigest(), "text": text}


def _guide(n: int, topic: str) -> dict:
    sections = "".join(f"\n## Parte {part}\n\nO {topic} {n} cuida do item {part}.\n" for part in range(1, 4))
    return _doc(f"docs/guia{n}.md", f"# Guia {n}\n{sections}")


class FtsFollowsChunks(unittest.TestCase):
    def setUp(self) -> None:
        self._dir = tempfile.TemporaryDirectory()
        self.addCleanup(self._dir.cleanup)
        self.root = self._dir.name

    def _pairs(self) -> tuple[set, set]:
        with closing(sqlite3.connect(store.index_file(self.root, PROJECT))) as conn:
            chunks = set(conn.execute("SELECT chunk_no, chunk_id FROM chunks"))
            fts = set(conn.execute("SELECT rowid, chunk_id FROM chunks_fts"))
        return chunks, fts

    def _assert_same(self) -> None:
        chunks, fts = self._pairs()
        self.assertEqual(chunks, fts)
        self.assertTrue(chunks)

    def _hits(self, query: str) -> set[str]:
        return {hit["filePath"] for hit in rag.lexical(self.root, PROJECT, query, limit=50)}

    def test_cada_trecho_tem_o_mesmo_numero_no_fts_depois_de_gravar_regravar_e_remover(self) -> None:
        rag.sync(self.root, PROJECT, [_guide(n, "frete") for n in range(6)])
        self._assert_same()
        # Um arquivo que encolhe, outro que cresce e um novo: números reaproveitados e novos convivem com o FTS.
        small = _doc("docs/guia0.md", "# Guia 0\n\nSó isto.\n")
        grown = _doc("docs/guia1.md", "# Guia 1\n" + "".join(f"\n## Seção {part}\n\nTexto {part}.\n" for part in range(12)))
        rag.sync(self.root, PROJECT, [small, grown, *[_guide(n, "frete") for n in range(2, 6)], _guide(9, "frete")])
        self._assert_same()
        rag.sync(self.root, PROJECT, [small, _guide(9, "frete")])
        self._assert_same()
        rag.sync(self.root, PROJECT, [_guide(n, "estoque") for n in range(4)])
        self._assert_same()

    def test_o_texto_antigo_nao_acha_mais_o_arquivo_regravado_e_o_novo_acha(self) -> None:
        rag.sync(self.root, PROJECT, [_guide(1, "frete"), _guide(2, "frete")])
        self.assertEqual({"docs/guia1.md", "docs/guia2.md"}, self._hits("frete"))
        rag.sync(self.root, PROJECT, [_guide(1, "estoque"), _guide(2, "frete")])
        self.assertEqual({"docs/guia2.md"}, self._hits("frete"))
        self.assertEqual({"docs/guia1.md"}, self._hits("estoque"))

    def test_um_documento_removido_sai_do_fts(self) -> None:
        rag.sync(self.root, PROJECT, [_guide(1, "frete"), _guide(2, "frete")])
        rag.sync(self.root, PROJECT, [_guide(2, "frete")])
        self.assertEqual({"docs/guia2.md"}, self._hits("frete"))
        self._assert_same()

    def test_o_documento_que_o_banco_recusa_volta_ao_que_era_no_indice_e_no_fts(self) -> None:
        rag.sync(self.root, PROJECT, [_guide(1, "frete"), _guide(2, "frete")])
        before = self._pairs()
        real = rag._replace

        def refuse(conn, project_id, item, *args, **kwargs):
            real(conn, project_id, item, *args, **kwargs)
            raise sqlite3.IntegrityError("recusado")

        with mock.patch.object(rag, "_replace", refuse):
            result = rag.sync(self.root, PROJECT, [_guide(1, "estoque"), _guide(2, "frete")])
        self.assertFalse(result["valid"])
        self.assertEqual(before, self._pairs())
        self.assertEqual({"docs/guia1.md", "docs/guia2.md"}, self._hits("frete"))


if __name__ == "__main__":
    unittest.main()
