import hashlib
import sqlite3
import tempfile
import unittest
from contextlib import closing
from unittest import mock

import _paths  # noqa: F401

from contracts.messages import ContractError, parse_search
from knowledge import code_language, index, store
from knowledge.lookup import lookup

PROJECT = "p-dddddddddddd"
ENGLISH_NAMES = [
    "OrderService", "CustomerRepository", "PaymentGateway", "InvoiceCalculator", "DiscountPolicy", "ShipmentTracker", "CancelOrder",
    "ApproveRefund", "ProductCatalog", "StockBalance", "CalculateTax", "DeliveryWindow", "SupplierContract", "BillingCycle",
    "InstallmentPlan", "CheckoutSession", "CartItem", "AddressBook", "AccountStatement", "EmployeeRoster",
]
PORTUGUESE_NAMES = [
    "PedidoService", "ClienteRepositorio", "PagamentoGateway", "FaturaCalculadora", "PoliticaDesconto", "RastreadorEntrega", "CancelarPedido",
    "AprovarEstorno", "CatalogoProduto", "SaldoEstoque", "CalcularImposto", "JanelaEntrega", "ContratoFornecedor", "CicloCobranca",
    "PlanoParcelas", "SessaoCarrinho", "LivroEnderecos", "ExtratoConta", "FolhaFuncionarios", "ValidarVencimento",
]


def _doc(path: str, text: str) -> dict:
    return {"path": path, "hash": hashlib.sha256(text.encode("utf-8")).hexdigest(), "text": text}


def _csharp(path: str, names: list[str], comment: str) -> dict:
    body = "".join(f"    // {comment}\n    public int {name}Count() => 1;\n" for name in names)
    return _doc(path, f"namespace App;\n\npublic sealed class Holder\n{{\n{body}}}\n")


def _sync(root: str, sources: list[dict]) -> dict:
    return index.sync(root, PROJECT, sources)


def _project(names: list[str], comment: str) -> list[dict]:
    """Um nome de classe por arquivo, na pasta do domínio, como um projeto de verdade."""
    return [_csharp(f"src/{folder}/{name}.cs", [name], comment) for folder in ("Core", "Api") for name in names]


class Estimate(unittest.TestCase):
    def test_nomes_em_ingles_dizem_ingles(self) -> None:
        found = code_language.estimate(ENGLISH_NAMES * 2, [], [])
        self.assertEqual("en", found["language"])
        self.assertEqual("ok", found["reason"])
        self.assertEqual(0, found["pt"])

    def test_nomes_em_portugues_dizem_portugues(self) -> None:
        found = code_language.estimate(PORTUGUESE_NAMES * 2, [], [])
        self.assertEqual("pt", found["language"])

    def test_pouca_base_e_nao_sei(self) -> None:
        found = code_language.estimate(["OrderService", "Pedido"], ["src/Orders/Order.cs"], [])
        self.assertIsNone(found["language"])
        self.assertEqual("insufficient", found["reason"])

    def test_idiomas_misturados_sem_dominante_e_nao_sei(self) -> None:
        found = code_language.estimate(ENGLISH_NAMES + PORTUGUESE_NAMES, [], [])
        self.assertIsNone(found["language"])
        self.assertEqual("mixed", found["reason"])

    def test_vocabulario_tecnico_nao_vota(self) -> None:
        # Um projeto em português com camadas e verbos em inglês continua em português.
        names = [f"{name}Controller" for name in PORTUGUESE_NAMES * 2] + ["GetAll", "CreateHandler", "UpdateCommand", "UserFactory", "ToDto", "IsValid"]
        found = code_language.estimate(names, [], [])
        self.assertEqual("pt", found["language"])
        self.assertEqual(0, found["en"])

    def test_nome_de_arquivo_e_titulo_contam(self) -> None:
        paths = [f"docs/{word}.md" for word in ("order-flow", "customer-rules", "payment-gateway", "invoice-model", "refund-policy")] * 3
        headings = ["How the order is paid", "Where the customer is charged"] * 3
        self.assertEqual("en", code_language.estimate([], paths, headings)["language"])

    def test_palavra_de_funcao_so_vale_em_titulo(self) -> None:
        # ``To``, ``For`` e ``With`` aparecem em identificadores de qualquer projeto.
        self.assertEqual((0, 0), code_language._vote(code_language._parts("ForEachWithTheAnd"), False))
        self.assertEqual((0, 3), code_language._vote(["the", "and", "with"], True))

    def test_teste_e_nome_virtual_ficam_de_fora(self) -> None:
        names = [(name, "src/App.cs") for name in ENGLISH_NAMES * 2] + [(name, "tests/App.Tests/AppTests.cs") for name in PORTUGUESE_NAMES * 3]
        names += [(name, "@decision/d-1.md") for name in PORTUGUESE_NAMES * 3]
        self.assertEqual("en", code_language.estimate_rows(names, [], [])["language"])

    def test_estimativa_e_deterministica(self) -> None:
        self.assertEqual(code_language.estimate(ENGLISH_NAMES, [], []), code_language.estimate(ENGLISH_NAMES, [], []))


class Question(unittest.TestCase):
    def test_pergunta_em_portugues(self) -> None:
        self.assertEqual("pt", code_language.detect_text("Como funciona o cálculo do desconto para o cliente?"))

    def test_pergunta_em_ingles(self) -> None:
        self.assertEqual("en", code_language.detect_text("How does the discount get calculated for the customer?"))

    def test_nome_de_classe_ou_pergunta_curta_nao_tem_idioma(self) -> None:
        self.assertIsNone(code_language.detect_text("OrderService"))
        self.assertIsNone(code_language.detect_text("pedido"))
        self.assertIsNone(code_language.detect_text("ChargeRecurring retry"))

    def test_pergunta_com_identificador_em_ingles_segue_o_idioma_da_frase(self) -> None:
        self.assertEqual("pt", code_language.detect_text("Onde o OrderService calcula o desconto?"))

    def test_aviso_so_quando_os_idiomas_diferem(self) -> None:
        pergunta = "Como funciona o cálculo do desconto para o cliente?"
        self.assertTrue(code_language.mismatch("en", pergunta))
        self.assertFalse(code_language.mismatch("pt", pergunta))
        self.assertFalse(code_language.mismatch(None, pergunta))
        self.assertFalse(code_language.mismatch("en", "OrderService"))
        self.assertTrue(code_language.mismatch("pt", "How does the discount get calculated for the customer?"))


class StoredWithTheIndex(unittest.TestCase):
    def setUp(self) -> None:
        self._dir = tempfile.TemporaryDirectory()
        self.addCleanup(self._dir.cleanup)
        self.root = self._dir.name

    def _stored(self) -> dict | None:
        with closing(sqlite3.connect(store.index_file(self.root, PROJECT))) as conn:
            return index._stored_code_language(conn)

    def test_a_sincronizacao_guarda_a_estimativa_junto_do_indice(self) -> None:
        # O código em inglês e os comentários em português: só os nomes dizem o idioma.
        _sync(self.root, _project(ENGLISH_NAMES * 1, "calcula o desconto do pedido quando o cliente paga"))
        stored = self._stored()
        self.assertIsNotNone(stored)
        self.assertEqual("en", stored["language"])
        self.assertEqual(stored, index.code_language(self.root, PROJECT))

    def test_sem_indice_nao_ha_estimativa(self) -> None:
        self.assertIsNone(index.code_language(self.root, PROJECT))

    def test_projeto_em_portugues(self) -> None:
        _sync(self.root, _project(PORTUGUESE_NAMES, "calculates the order discount"))
        self.assertEqual("pt", index.code_language(self.root, PROJECT)["language"])

    def test_arquivos_novos_refazem_a_estimativa(self) -> None:
        _sync(self.root, _project(ENGLISH_NAMES[:2], "x"))
        self.assertIsNone(index.code_language(self.root, PROJECT)["language"])
        _sync(self.root, _project(ENGLISH_NAMES, "x"))
        self.assertEqual("en", index.code_language(self.root, PROJECT)["language"])

    def test_indice_sem_a_estimativa_calcula_na_hora_sem_gravar(self) -> None:
        _sync(self.root, _project(ENGLISH_NAMES, "x"))
        with closing(sqlite3.connect(store.index_file(self.root, PROJECT))) as conn:
            conn.execute("DELETE FROM index_meta")
            conn.commit()
        self.assertIsNone(self._stored())
        self.assertEqual("en", index.code_language(self.root, PROJECT)["language"])
        self.assertIsNone(self._stored())

    def test_sincronizar_sem_mudanca_repoe_a_estimativa_que_faltava(self) -> None:
        sources = _project(ENGLISH_NAMES, "x")
        _sync(self.root, sources)
        with closing(sqlite3.connect(store.index_file(self.root, PROJECT))) as conn:
            conn.execute("DELETE FROM index_meta")
            conn.commit()
        found = _sync(self.root, sources)
        self.assertEqual(0, found["updated"])
        self.assertEqual("en", self._stored()["language"])

    def _estimates_during(self, sources: list[dict]) -> int:
        with mock.patch.object(index, "_estimate_code_language", wraps=index._estimate_code_language) as spy:
            _sync(self.root, sources)
        return spy.call_count

    def test_editar_um_arquivo_sem_mexer_em_nome_nao_refaz_a_estimativa(self) -> None:
        sources = _project(ENGLISH_NAMES, "x")
        _sync(self.root, sources)
        before = self._stored()
        edited = [_csharp(item["path"], [item["path"].rsplit("/", 1)[1][:-3]], "um comentario novo") if n < 5 else item for n, item in enumerate(sources)]
        self.assertEqual(0, self._estimates_during(edited))
        self.assertEqual(before, self._stored())

    def test_editar_um_nome_arquivo_novo_ou_removido_refaz_a_estimativa(self) -> None:
        sources = _project(ENGLISH_NAMES, "x")
        _sync(self.root, sources)
        renamed = [_csharp(sources[0]["path"], ["OutroNome"], "x"), *sources[1:]]
        self.assertEqual(1, self._estimates_during(renamed))
        self.assertEqual(1, self._estimates_during([*renamed, _csharp("src/Core/Novo.cs", ["Novo"], "x")]))
        self.assertEqual(1, self._estimates_during(renamed))

    def test_o_titulo_de_um_markdown_conta_como_nome(self) -> None:
        _sync(self.root, [_doc("docs/guia.md", "# Guia de pedidos\n\nTexto.\n")])
        self.assertEqual(0, self._estimates_during([_doc("docs/guia.md", "# Guia de pedidos\n\nOutro texto.\n")]))
        self.assertEqual(1, self._estimates_during([_doc("docs/guia.md", "# Guia de entregas\n\nOutro texto.\n")]))

    def _without_text(self, sources: list[dict], keep: int) -> list[dict]:
        """O que o motor manda numa rodada: o texto só de parte dos arquivos, o resto como pendente."""
        return [item if n < keep else {"path": item["path"], "hash": item["hash"]} for n, item in enumerate(sources)]

    def test_uma_atualizacao_em_rodadas_refaz_a_estimativa_so_na_ultima(self) -> None:
        sources = _project(ENGLISH_NAMES, "x")
        with mock.patch.object(index, "_estimate_code_language", wraps=index._estimate_code_language) as spy:
            for keep in (8, 16, 24, len(sources)):
                found = _sync(self.root, self._without_text(sources, keep))
                self.assertEqual(keep == len(sources), found["pending"] == 0)
        # A primeira rodada cria a estimativa (nada guardado ainda) e a última a refaz: as do meio não pagam a leitura dos símbolos.
        self.assertEqual(2, spy.call_count)
        self.assertEqual("en", self._stored()["language"])

    def test_nomes_que_mudam_numa_rodada_pendente_refazem_a_estimativa_na_ultima(self) -> None:
        sources = _project(ENGLISH_NAMES[:2], "x")
        _sync(self.root, sources)
        self.assertIsNone(self._stored()["language"])
        more = _project(ENGLISH_NAMES, "x")
        with mock.patch.object(index, "_estimate_code_language", wraps=index._estimate_code_language) as spy:
            _sync(self.root, self._without_text(more, 20))
            self.assertEqual(0, spy.call_count)
            # Quem consulta no meio lê a estimativa que ficou, não nada.
            self.assertIsNone(index.code_language(self.root, PROJECT)["language"])
            _sync(self.root, more)
        self.assertEqual(1, spy.call_count)
        self.assertEqual("en", self._stored()["language"])
        # Refeita, a marca sai: uma sincronização sem mudança não calcula de novo.
        with mock.patch.object(index, "_estimate_code_language", wraps=index._estimate_code_language) as spy:
            _sync(self.root, more)
        self.assertEqual(0, spy.call_count)

    def test_os_commits_nao_mexem_na_estimativa(self) -> None:
        _sync(self.root, _project(ENGLISH_NAMES, "x"))
        before = self._stored()
        index.sync(self.root, PROJECT, [_doc("@activity/abc.md", "Data: 2026-01-01\nfix: ajusta o pedido do cliente")], scope="activity")
        self.assertEqual(before, self._stored())


class InTheSearchReply(unittest.TestCase):
    def setUp(self) -> None:
        self._dir = tempfile.TemporaryDirectory()
        self.addCleanup(self._dir.cleanup)
        self.root = self._dir.name

    def _ask(self, query: str, **extra: object) -> dict:
        return lookup(parse_search({
            "schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": query, "knowledgeRoot": self.root, "limit": 5, **extra,
        }))

    def test_pergunta_em_portugues_sobre_codigo_em_ingles_avisa(self) -> None:
        _sync(self.root, _project(ENGLISH_NAMES, "calcula o desconto"))
        reply = self._ask("Como funciona o cálculo do desconto para o cliente?")
        self.assertEqual({"code": "en", "query": "pt", "mismatch": True}, reply["language"])

    def test_pergunta_no_idioma_do_codigo_nao_avisa(self) -> None:
        _sync(self.root, _project(ENGLISH_NAMES, "x"))
        reply = self._ask("How does the discount get calculated for the customer?")
        self.assertEqual({"code": "en", "query": "en", "mismatch": False}, reply["language"])

    def test_sem_estimativa_nao_avisa(self) -> None:
        _sync(self.root, _project(ENGLISH_NAMES[:2], "x"))
        reply = self._ask("Como funciona o cálculo do desconto para o cliente?")
        self.assertEqual({"code": None, "query": "pt", "mismatch": False}, reply["language"])

    def test_sem_indice_nao_ha_campo(self) -> None:
        self.assertNotIn("language", self._ask("Como funciona o cálculo do desconto para o cliente?"))

    def test_o_aviso_nao_muda_a_busca(self) -> None:
        _sync(self.root, _project(ENGLISH_NAMES, "x"))
        reply = self._ask("OrderServiceCount")
        self.assertTrue(reply["hits"])
        self.assertIsNotNone(reply["trace"])

    def test_pergunta_do_mapa_devolve_so_a_estimativa(self) -> None:
        _sync(self.root, _project(ENGLISH_NAMES, "x"))
        reply = self._ask("mapa", graph={"op": "language"})
        self.assertEqual(["en"], [reply["graph"]["language"]])
        self.assertEqual({"v", "language", "reason", "pt", "en", "signal"}, set(reply["graph"]))

    def test_pergunta_do_mapa_aceita_so_sem_caminhos(self) -> None:
        with self.assertRaises(ContractError):
            self._ask("mapa", graph={"op": "language", "paths": ["src/A.cs"]})


if __name__ == "__main__":
    unittest.main()
