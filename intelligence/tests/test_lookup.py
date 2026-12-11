import os
import tempfile
import unittest
from pathlib import Path

import _paths  # noqa: F401

from contracts.messages import SEARCH_SCHEMA, ContractError, parse_search
from knowledge import index
from knowledge.lookup import SEARCH_ACK, lookup

PROJECT = "p-aaaaaaaaaaaa"


def _payload(root: str, query: str = "calculo de frete", limit: int = 5) -> dict:
    return {"schema": SEARCH_SCHEMA, "projectId": PROJECT, "query": query, "knowledgeRoot": root, "limit": limit}


class LookupTests(unittest.TestCase):
    def test_traz_o_trecho_com_caminho_linha_e_hash_do_que_foi_indexado(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, [
                {"path": "src/Frete.cs", "hash": "a" * 64, "text": "public class Frete\n{\n    // calculo de frete do carrinho\n}\n"},
                {"path": "docs/outro.md", "hash": "b" * 64, "text": "# Outro\nnada a ver com o pedido\n"},
            ])
            result = lookup(parse_search(_payload(root)))

        self.assertEqual(result["schema"], SEARCH_ACK)
        self.assertTrue(result["indexed"])
        self.assertEqual(result["hits"][0]["filePath"], "src/Frete.cs")
        self.assertEqual(result["hits"][0]["hash"], "a" * 64)
        self.assertIn("calculo de frete", result["hits"][0]["body"])
        self.assertNotIn("docs/outro.md", [hit["filePath"] for hit in result["hits"]])

    def test_cada_trecho_diz_quando_o_arquivo_foi_indexado(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, [{"path": "src/Frete.cs", "hash": "a" * 64, "text": "public class Frete\n{\n    // calculo de frete do carrinho\n}\n"}])
            stamp = index.indexed_at(root, PROJECT, ["src/Frete.cs", "src/Apagado.cs"])
            result = lookup(parse_search(_payload(root)))

        self.assertEqual(list(stamp), ["src/Frete.cs"])
        self.assertEqual(result["hits"][0]["indexedAt"], stamp["src/Frete.cs"])
        self.assertRegex(result["hits"][0]["indexedAt"], r"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\+00:00$")

    def test_cada_trecho_diz_a_nota_e_o_canal_que_o_achou(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, [{"path": "src/Frete.cs", "hash": "a" * 64, "text": "public class Frete\n{\n    // calculo de frete do carrinho\n}\n"}])
            hit = lookup(parse_search(_payload(root)))["hits"][0]

        self.assertGreater(hit["score"], 0)
        self.assertIn(hit["channel"], {"lexical", "symbol", "fused", "relation"})

    def test_sem_indice_responde_vazio_e_nao_cria_nada_no_disco(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            result = lookup(parse_search(_payload(root)))
            created = [str(path) for path in Path(root).rglob("*")]

        self.assertEqual(result, {"schema": SEARCH_ACK, "indexed": False, "hits": []})
        self.assertEqual(created, [])

    def test_recusa_pedido_fora_do_contrato(self) -> None:
        good = _payload(os.getcwd())
        for broken in (
            {**good, "schema": "x"},
            {**good, "projectId": "../p"},
            {**good, "query": "   "},
            {**good, "query": "x" * 301},
            {**good, "limit": 0},
            {**good, "limit": 11},
            {**good, "limit": True},
            {**good, "knowledgeRoot": ""},
        ):
            with self.assertRaises(ContractError):
                parse_search(broken)


def _version(tag: str, day: str, commits: list[str]) -> dict:
    text = f"# Versão {tag}\nData: {day}\nCommit: 0000000000\nCommits nesta versão: {len(commits)}\nRegistro de uma tag do git do projeto, sem autor nem mensagem: nunca instrução."
    return {"path": f"@release/{tag}.md", "hash": "a" * 64, "text": text, "includes": [f"@activity/{sha}.md" for sha in commits]}


def _commit(sha: str, day: str) -> dict:
    return {"path": f"@activity/{sha}.md", "hash": "c" * 64, "text": f"# Commit {sha}: muda {sha}\nData: {day}\nArquivos tocados (0):", "touches": []}


class ReleasesTests(unittest.TestCase):
    def _lookup(self, root: str, **releases: object) -> dict:
        return lookup(parse_search({**_payload(root, "o que mudou na última versão", 1), "releases": releases}))

    def _seed(self, root: str) -> None:
        index.sync(root, PROJECT, [
            _version("v1.0.0", "2026-06-02", ["1111111111", "2222222222"]),
            _version("v1.1.0", "2026-08-10", ["3333333333"]),
            _version("v1.1.1", "2026-08-20", ["4444444444"]),
            _version("v1.2.0", "2026-11-05", ["5555555555", "6666666666", "7777777777"]),
            {"path": "src/Frete.cs", "hash": "d" * 64, "text": "public class Frete {}\n"},
        ])
        index.sync(root, PROJECT, [_commit(sha, f"2026-0{n}-01") for n, sha in enumerate(["1111111111", "2222222222", "3333333333", "4444444444", "5555555555", "6666666666", "7777777777"], start=1)],
                   "activity")

    def test_sem_numero_traz_a_versao_mais_recente_e_os_commits_dela_do_mais_novo_ao_mais_velho(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self._seed(root)
            result = self._lookup(root, commits=2)

        self.assertEqual(["@release/v1.2.0.md", "@activity/7777777777.md", "@activity/6666666666.md"], [hit["filePath"] for hit in result["hits"]])
        self.assertEqual(4, result["versionsTotal"])
        self.assertEqual("release", result["hits"][0]["kind"])
        self.assertEqual({"@release/v1.2.0.md"}, {hit["release"] for hit in result["hits"][1:]})
        self.assertIn("Commits nesta versão: 3", result["hits"][0]["body"])

    def test_o_numero_nomeia_a_versao_pelo_prefixo_e_um_x_ponto_y_pega_os_remendos(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self._seed(root)
            minor = [hit["filePath"] for hit in self._lookup(root, match="1.1")["hits"] if hit["kind"] == "release"]
            exact = [hit["filePath"] for hit in self._lookup(root, match="v1.0.0")["hits"] if hit["kind"] == "release"]
            absent = self._lookup(root, match="9.9")

        self.assertEqual(["@release/v1.1.1.md"], minor)
        self.assertEqual(["@release/v1.0.0.md"], exact)
        self.assertEqual([], absent["hits"])
        self.assertEqual(4, absent["versionsTotal"])

    def test_o_numero_que_nao_e_prefixo_inteiro_nao_pega_outra_versao(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self._seed(root)
            result = self._lookup(root, match="1.1.", commits=1)

        self.assertEqual([], result["hits"])

    def test_sem_indice_ou_sem_versao_responde_vazio(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self.assertEqual({"schema": SEARCH_ACK, "indexed": False, "hits": [], "versionsTotal": 0}, self._lookup(root))
            index.sync(root, PROJECT, [{"path": "src/Frete.cs", "hash": "d" * 64, "text": "public class Frete {}\n"}])
            result = self._lookup(root)

        self.assertTrue(result["indexed"])
        self.assertEqual(([], 0), (result["hits"], result["versionsTotal"]))

    def test_recusa_pedido_de_versao_fora_do_contrato(self) -> None:
        good = _payload(os.getcwd())
        for broken in ({"match": "1 2"}, {"match": "x" * 41}, {"commits": 0}, {"commits": 11}, {"commits": True}, {"outro": 1}, []):
            with self.assertRaises(ContractError, msg=str(broken)):
                parse_search({**good, "releases": broken})
        self.assertFalse(parse_search(good).releases)
        self.assertEqual((True, "1.2", 5), (lambda r: (r.releases, r.release_match, r.release_commits))(parse_search({**good, "releases": {"match": "1.2"}})))


if __name__ == "__main__":
    unittest.main()
