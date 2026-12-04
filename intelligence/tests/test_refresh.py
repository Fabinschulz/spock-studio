import os
import tempfile
import unittest

import _paths  # noqa: F401

from contracts.messages import SEARCH_SCHEMA, SYNC_SCHEMA, ContractError, parse_search, parse_sync
from knowledge import index
from knowledge.lookup import lookup
from knowledge.refresh import SYNC_ACK, refresh

PROJECT = "p-aaaaaaaaaaaa"
FRETE = {"path": "src/Frete.cs", "hash": "a" * 64, "text": "public class Frete\n{\n    // calculo de frete do carrinho\n}\n"}
OUTRO = {"path": "docs/outro.md", "hash": "b" * 64, "text": "# Outro\nnada a ver com o pedido\n"}


def _payload(root: str, sources: list[dict]) -> dict:
    return {"schema": SYNC_SCHEMA, "projectId": PROJECT, "knowledgeRoot": root, "sources": sources}


def _search(root: str) -> dict:
    return lookup(parse_search({"schema": SEARCH_SCHEMA, "projectId": PROJECT, "query": "calculo de frete", "knowledgeRoot": root, "limit": 5}))


class RefreshTests(unittest.TestCase):
    def test_cria_o_indice_sem_fluxo_e_a_busca_passa_a_achar(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            before = _search(root)
            result = refresh(parse_sync(_payload(root, [FRETE, OUTRO])))
            after = _search(root)

        self.assertFalse(before["indexed"])
        self.assertEqual(result["schema"], SYNC_ACK)
        self.assertEqual((result["updated"], result["unchanged"], result["removed"], result["pending"]), (2, 0, 0, 0))
        self.assertEqual(result["documents"], 2)
        self.assertTrue(result["valid"])
        self.assertEqual(after["hits"][0]["filePath"], "src/Frete.cs")

    def test_so_o_que_mudou_e_regravado_e_o_que_sumiu_sai(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            refresh(parse_sync(_payload(root, [FRETE, OUTRO])))
            changed = {**FRETE, "hash": "c" * 64, "text": "public class Frete\n{\n    // calculo de frete por faixa de cep\n}\n"}
            result = refresh(parse_sync(_payload(root, [changed])))
            manifest = index.manifest(root, PROJECT)

        self.assertEqual((result["updated"], result["unchanged"], result["removed"]), (1, 0, 1))
        self.assertEqual(manifest, [{"path": "src/Frete.cs", "hash": "c" * 64}])

    def test_fonte_sem_texto_que_mudou_fica_pendente_e_continua_no_indice(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            refresh(parse_sync(_payload(root, [FRETE])))
            result = refresh(parse_sync(_payload(root, [{"path": FRETE["path"], "hash": "d" * 64}, {"path": OUTRO["path"], "hash": OUTRO["hash"]}])))
            manifest = index.manifest(root, PROJECT)

        self.assertEqual((result["updated"], result["pending"], result["removed"]), (0, 2, 0))
        self.assertEqual(manifest, [{"path": "src/Frete.cs", "hash": "a" * 64}])

    def test_recusa_pedido_fora_do_contrato(self) -> None:
        good = _payload(os.getcwd(), [FRETE])
        for broken in (
            {**good, "schema": "x"},
            {**good, "projectId": "../p"},
            {**good, "knowledgeRoot": ""},
            {key: value for key, value in good.items() if key != "sources"},
            {**good, "sources": [{"path": "a.md", "hash": "abc"}]},
            {**good, "sources": [{"path": "a.md", "hash": "a" * 64, "text": 1}]},
        ):
            with self.assertRaises(ContractError, msg=str(broken)):
                parse_sync(broken)


if __name__ == "__main__":
    unittest.main()
