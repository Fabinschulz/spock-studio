import hashlib
import tempfile
import unittest
from unittest import mock

import _paths  # noqa: F401

from knowledge import index, query_expand, retrieval

PROJECT = "p-dddddddddddd"

# Código e nomes de arquivo em inglês, comentários e mensagens de log em português: o projeto em que a busca por palavras do português
# casava com o comentário e o log, e a pergunta em inglês achava o código (INT-12).
_FILES = {
    "src/orders/OrderCancellation.cs": (
        "// Cancela o pedido e guarda o motivo.\n"
        "public sealed class OrderCancellation\n{\n"
        "    public void Cancel(Order order, string reason) { order.Status = \"cancelled\"; order.Reason = reason; }\n}\n"
    ),
    "src/billing/InvoiceGenerator.cs": (
        "// Gera a fatura de um cliente depois do pagamento.\n"
        "public sealed class InvoiceGenerator\n{\n    public Invoice Generate(Customer customer, Order order) => new Invoice(customer, order);\n}\n"
    ),
    "src/shipping/ShippingCalculator.cs": (
        "// Calcula o frete pelo peso e pela distância.\n"
        "public sealed class ShippingCalculator\n{\n    public decimal Calculate(decimal weight, decimal distance) => weight * distance;\n}\n"
    ),
    "src/scheduling/JobScheduler.cs": (
        "// Dispara os jobs agendados no horário marcado.\n"
        "public sealed class JobScheduler\n{\n    public void Tick(DateTime now) { foreach (var job in due(now)) job.Run(); }\n}\n"
    ),
    "src/customers/CustomerRepository.cs": (
        "// Busca o cliente pelo documento.\n"
        "public sealed class CustomerRepository\n{\n    public Customer Find(string document) => store[document];\n}\n"
    ),
    # O ruído: um arquivo de log cheio das palavras do português, que ganha de qualquer código no BM25 da pergunta em português.
    "src/logging/AuditLog.cs": (
        "public sealed class AuditLog\n{\n"
        "    // pedido cancelado, pedido cancelado, o pedido foi cancelado pelo cliente\n"
        "    public void A() => Log(\"Pedido cancelado: o pedido do cliente foi cancelado\");\n"
        "    // fatura do cliente gerada, fatura gerada para o cliente, a fatura foi gerada\n"
        "    public void B() => Log(\"Fatura do cliente gerada: a fatura foi gerada\");\n"
        "    // frete calculado, o frete foi calculado, calculado o frete do pedido\n"
        "    public void C() => Log(\"Frete calculado: o frete foi calculado\");\n"
        "    // jobs agendados disparados, os jobs agendados foram disparados no horário\n"
        "    public void D() => Log(\"Jobs agendados disparados: os jobs foram disparados\");\n"
        "}\n"
    ),
    "docs/README.md": "# Loja\n\nServiço de pedidos, fatura e frete. O cliente cancela o pedido e a fatura do cliente é gerada.\n",
}

# (pergunta em português, a mesma em inglês, o arquivo que responde)
_PAIRS = (
    ("Como o pedido é cancelado?", "How does the order cancellation work?", "src/orders/OrderCancellation.cs"),
    ("Onde a fatura do cliente é gerada?", "Where is the customer invoice generated?", "src/billing/InvoiceGenerator.cs"),
    ("Como o frete é calculado?", "How is the shipping calculated?", "src/shipping/ShippingCalculator.cs"),
    ("Como o agendador dispara os jobs?", "How does the scheduler trigger the jobs?", "src/scheduling/JobScheduler.cs"),
)


def _sources(files: dict[str, str]) -> list[dict]:
    return [{"path": path, "hash": hashlib.sha256(text.encode("utf-8")).hexdigest(), "text": text} for path, text in files.items()]


def _top(root: str, query: str, limit: int = 3) -> list[str]:
    return list(dict.fromkeys(hit["filePath"] for hit in retrieval.search(root, PROJECT, query, limit)))


class BridgeTermsTests(unittest.TestCase):
    def test_o_radical_do_portugues_vira_radicais_em_ingles(self) -> None:
        bridged = query_expand.bridge("Como o pedido é cancelado e a fatura gerada?")
        for stem in ("order", "cancel", "invoice", "generat"):
            self.assertIn(stem, bridged)

    def test_acento_e_flexao_nao_atrapalham(self) -> None:
        self.assertIn("schedul", query_expand.bridge("agendamento"))
        self.assertIn("schedul", query_expand.bridge("AGENDADAS"))
        self.assertIn("secur", query_expand.bridge("segurança"))

    def test_palavra_sem_radical_conhecido_nao_gera_nada(self) -> None:
        self.assertEqual(query_expand.bridge("xyzzy plugh como onde"), [])
        self.assertEqual(query_expand.bridge(""), [])

    def test_palavra_do_portugues_que_comeca_igual_nao_vira_outra_coisa(self) -> None:
        # "geral" começa como "gerar", e "contagem" como "conta": nenhuma das duas é o que o radical diz.
        self.assertNotIn("generat", query_expand.bridge("a visão geral"))
        self.assertNotIn("account", query_expand.bridge("a contagem"))

    def test_o_teto_de_radicais_vale(self) -> None:
        question = "pedido fatura cliente frete cancelar gerar calcular agendar disparar buscar salvar apagar enviar validar"
        self.assertLessEqual(len(query_expand.bridge(question)), query_expand.MAX_BRIDGED)


class VocabularyTests(unittest.TestCase):
    def test_devolve_os_termos_que_o_projeto_tem_a_partir_do_radical(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, _sources(_FILES))
            found = index.vocabulary(root, PROJECT, ["cancel", "schedul", "nothing"])
        self.assertIn("cancellation", found["cancel"])
        self.assertIn("scheduler", found["schedul"])
        self.assertEqual(found["nothing"], [])

    def test_so_os_termos_de_codigo_contam_nao_o_texto_dos_comentarios(self) -> None:
        # "agendados" e "cancelado" estão nos comentários e no log, mas o radical em inglês só existe nos nomes.
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, _sources({"src/Log.cs": "public sealed class Log\n{\n    // cancel cancel cancel\n    public void A() { }\n}\n"}))
            found = index.vocabulary(root, PROJECT, ["cancel"])
        self.assertEqual(found["cancel"], [])

    def test_termo_que_esta_em_quase_todo_trecho_nao_diz_nada(self) -> None:
        names = ("Sales", "Users", "Stock", "Mail", "Pricing", "Search", "Report", "Audit", "Export", "Import", "Backup", "Config")
        files = {f"src/{name}Service.cs": f"public sealed class {name}Service\n{{\n    public void Run() {{ }}\n}}\n" for name in names}
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, _sources(files))
            found = index.vocabulary(root, PROJECT, ["service"])
        self.assertEqual(found["service"], [])

    def test_indice_inexistente_nao_quebra(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self.assertEqual(index.vocabulary(root, PROJECT, ["order"]), {"order": []})


class SameEvidenceInBothLanguagesTests(unittest.TestCase):
    def test_a_mesma_pergunta_nos_dois_idiomas_poe_o_mesmo_arquivo_no_topo(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, _sources(_FILES))
            for portuguese, english, expected in _PAIRS:
                with self.subTest(portuguese):
                    self.assertEqual(_top(root, english)[0], expected, "a premissa: o inglês acha o código")
                    self.assertEqual(_top(root, portuguese)[0], expected)

    def test_a_premissa_sem_a_ponte_o_portugues_perde_para_o_log(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, _sources(_FILES))
            lost = [expected for portuguese, _, expected in _PAIRS if retrieval.search(root, PROJECT, portuguese, 1, expand_query=False)[0]["filePath"] != expected]
        self.assertTrue(lost, "se o português já achava tudo sem a ponte, o conjunto não prova nada")

    def test_projeto_em_portugues_acha_o_mesmo_com_e_sem_a_ponte(self) -> None:
        # Num projeto com os nomes em português a ponte quase não acha termo ("cancel" ainda acha "cancelar"), e o que acha não pode tirar
        # do topo o arquivo que a pergunta pede.
        words = ("Pedido", "Cliente", "Fatura", "Pagamento", "Produto", "Desconto", "Estoque", "Entrega", "Imposto", "Contrato")
        files = {f"src/{word}/{word}Service.cs": f"public sealed class {word}Service\n{{\n    public void Cancelar{word}() {{ }}\n}}\n" for word in words}
        questions = (("Como o pedido é cancelado?", "src/Pedido/PedidoService.cs"), ("Onde a fatura é cancelada?", "src/Fatura/FaturaService.cs"),
                     ("Como a entrega é cancelada?", "src/Entrega/EntregaService.cs"))
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, _sources(files))
            for question, expected in questions:
                with self.subTest(question):
                    self.assertEqual(_top(root, question, 1), [expected])
                    with mock.patch.object(retrieval, "bridge_entries", return_value=[]):
                        self.assertEqual(_top(root, question, 1), [expected])

    def test_documento_em_portugues_que_ja_tem_a_palavra_continua_no_topo(self) -> None:
        # O código está em inglês, mas a decisão está escrita em português e a pergunta usa as palavras dela: ali o português já casa, e
        # a ponte levaria o código para o topo no lugar do documento que responde.
        files = {
            **_FILES,
            "docs/decisoes/fatura.md": "# Decisão: a fatura é gerada no servidor\n\nA fatura deixou de ser gerada na interface porque o cliente via o valor errado.\n",
        }
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, _sources(files))
            hits, trace = retrieval.search_traced(root, PROJECT, "Por que a fatura é gerada no servidor?", 3)
        self.assertFalse(trace["strategy"]["mentionRound"])
        self.assertEqual(hits[0]["filePath"], "docs/decisoes/fatura.md")

    def test_o_radical_em_ingles_ao_lado_do_cognato_nao_conta_como_portugues(self) -> None:
        # "cancel" existe no projeto e "cancelado" começa por ele, mas "cancel" é o inglês: a palavra continua sem ponte só se houver
        # um nome em português. Aqui o projeto não tem nenhum, então a ponte roda.
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, _sources(_FILES))
            terms = retrieval._bridged_terms(root, PROJECT, "O cancelamento")
        self.assertIn("cancel", terms)

    def test_sem_expansao_nao_ha_ponte(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, _sources(_FILES))
            _, trace = retrieval.search_traced(root, PROJECT, "Como o pedido é cancelado?", 3, expand_query=False)
        self.assertFalse(trace["strategy"]["mentionRound"])

    def test_a_ponte_aparece_no_rastro(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, _sources(_FILES))
            _, trace = retrieval.search_traced(root, PROJECT, "Como o pedido é cancelado?", 3)
        self.assertTrue(trace["strategy"]["mentionRound"])
        self.assertIn("cancel", trace["rounds"][1]["terms"])


# Segundo conjunto, escrito depois de congelar o dicionário e a busca e medido uma vez (validação, sem ajuste): outro domínio, e duas perguntas
# que o dicionário não cobre de propósito ("remarcada" e "paciente" não têm radical; "enviadas" não começa por "enviar"). Sem a ponte, o português
# não acerta nenhuma; com ela, quatro das seis, contra cinco do inglês. As duas que faltam são o limite do dicionário, não do mecanismo.
_CLINIC = {
 "src/scheduling/AppointmentRescheduler.cs": "// Remarca a consulta do paciente para outro horário livre.\npublic sealed class AppointmentRescheduler\n{\n    public Appointment Reschedule(Appointment appointment, DateTime slot) => appointment.Move(slot);\n}\n",
 "src/pharmacy/StockLedger.cs": "// Baixa o estoque do medicamento quando a receita é atendida.\npublic sealed class StockLedger\n{\n    public void Decrease(string medication, int quantity) { balance[medication] -= quantity; }\n}\n",
 "src/reports/MonthlyReportGenerator.cs": "// Gera o relatório mensal de atendimentos.\npublic sealed class MonthlyReportGenerator\n{\n    public Report Generate(int year, int month) => builder.Build(year, month);\n}\n",
 "src/auth/PasswordValidator.cs": "// Valida a senha do usuário: tamanho mínimo e caracteres exigidos.\npublic sealed class PasswordValidator\n{\n    public bool IsValid(string password) => password.Length >= 12;\n}\n",
 "src/notifications/NotificationSender.cs": "// Envia as notificações ao paciente por e-mail e SMS.\npublic sealed class NotificationSender\n{\n    public void Send(Patient patient, Notification notification) { channel.Deliver(patient, notification); }\n}\n",
 "src/billing/PaymentDeadlineCalculator.cs": "// Calcula o prazo de pagamento a partir da data da consulta.\npublic sealed class PaymentDeadlineCalculator\n{\n    public DateTime Calculate(DateTime visit) => visit.AddDays(30);\n}\n",
 "src/logging/ClinicLog.cs": "public sealed class ClinicLog\n{\n    // consulta do paciente remarcada, estoque do medicamento baixado, relatório mensal gerado\n    public void A() => Log(\"Consulta do paciente remarcada; estoque do medicamento baixado; relatório mensal gerado\");\n    // senha do usuário validada, notificações enviadas ao paciente, prazo de pagamento calculado\n    public void B() => Log(\"Senha do usuário validada; notificações enviadas ao paciente; prazo de pagamento calculado\");\n}\n",
}
_CLINIC_PAIRS = [
 ("Como a consulta do paciente é remarcada?", "How is the patient appointment rescheduled?", "src/scheduling/AppointmentRescheduler.cs"),
 ("Onde o estoque do medicamento é baixado?", "Where is the medication stock decreased?", "src/pharmacy/StockLedger.cs"),
 ("Como o relatório mensal é gerado?", "How is the monthly report generated?", "src/reports/MonthlyReportGenerator.cs"),
 ("Como a senha do usuário é validada?", "How is the user password validated?", "src/auth/PasswordValidator.cs"),
 ("Onde as notificações são enviadas ao paciente?", "Where are the notifications sent to the patient?", "src/notifications/NotificationSender.cs"),
 ("Como o prazo de pagamento é calculado?", "How is the payment deadline calculated?", "src/billing/PaymentDeadlineCalculator.cs"),
]


class ValidationFixtureTests(unittest.TestCase):
    def test_a_ponte_leva_o_portugues_a_quatro_das_seis_e_sem_ela_nenhuma(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, _sources(_CLINIC))
            with mock.patch.object(retrieval, "bridge_entries", return_value=[]):
                without = sum(_top(root, portuguese, 1) == [expected] for portuguese, _, expected in _CLINIC_PAIRS)
            with_bridge = sum(_top(root, portuguese, 1) == [expected] for portuguese, _, expected in _CLINIC_PAIRS)
            english = sum(_top(root, english_question, 1) == [expected] for _, english_question, expected in _CLINIC_PAIRS)
        self.assertEqual(without, 0)
        self.assertGreaterEqual(with_bridge, 4)
        self.assertGreaterEqual(english, 5)


if __name__ == "__main__":
    unittest.main()
