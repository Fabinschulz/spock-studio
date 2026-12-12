import sqlite3
import tempfile
import unittest
from pathlib import Path

import _paths  # noqa: F401

from knowledge import index


class IndexSchemaTests(unittest.TestCase):
    def test_indice_novo_cria_o_esquema_numa_transacao_so(self) -> None:
        # Fora de uma transação cada CREATE sincroniza o disco sozinho, e num runner lento a primeira recuperação passava dos 10 s do fluxo.
        with tempfile.TemporaryDirectory() as root:
            conn = sqlite3.connect(Path(root) / "novo.sqlite")
            statements: list[str] = []
            conn.set_trace_callback(statements.append)
            index._ensure(conn)
            conn.close()

        verbs = [text.strip().split(None, 1)[0].rstrip(";").upper() for text in statements if text.strip()]
        begin, end = verbs.index("BEGIN"), len(verbs) - 1 - verbs[::-1].index("COMMIT")
        creates = [position for position, verb in enumerate(verbs) if verb == "CREATE"]
        self.assertTrue(creates)
        self.assertTrue(all(begin < position < end for position in creates))

    def test_indice_pronto_nao_pede_a_trava_de_escrita(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            conn = sqlite3.connect(Path(root) / "pronto.sqlite")
            index._ensure(conn)
            statements: list[str] = []
            conn.set_trace_callback(statements.append)
            index._ensure(conn)
            conn.close()

        self.assertFalse([text for text in statements if text.strip().upper().startswith("BEGIN")])


if __name__ == "__main__":
    unittest.main()
