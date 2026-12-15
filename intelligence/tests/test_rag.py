import tempfile
import unittest
from pathlib import Path
from unittest import mock

import _paths  # noqa: F401

from knowledge import chunking, retrieval, store
from knowledge import index as rag

PROJECT_A = "p-aaaaaaaaaaaa"
PROJECT_B = "p-bbbbbbbbbbbb"
TOKEN = "alfa-mariliz-91"


class RagTests(unittest.TestCase):
    def test_atualiza_so_o_arquivo_mudado_e_remove_orfaos(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            first = rag.sync(root, PROJECT_A, [{"path": "docs/a.md", "hash": "a" * 64, "text": "alfa mariliz exclusivo neste arquivo longo"}])
            self.assertEqual(first["updated"], 1)
            second = rag.sync(root, PROJECT_A, [{"path": "docs/a.md", "hash": "a" * 64}])
            self.assertEqual(second["updated"], 0)
            self.assertEqual(second["unchanged"], 1)
            changed = rag.sync(root, PROJECT_A, [{"path": "docs/b.md", "hash": "b" * 64, "text": "estoque e catalogo sem o termo exclusivo longo"}])
            self.assertEqual(changed["removed"], 1)
            self.assertEqual(changed["updated"], 1)
            self.assertEqual(rag.search(root, PROJECT_A, "alfa mariliz"), [])
            self.assertEqual(rag.search(root, PROJECT_A, "estoque catalogo")[0]["filePath"], "docs/b.md")

    def test_fonte_externa_entra_e_sai_do_indice_junto_com_a_autorizacao(self) -> None:
        external = "@external/github/pint-000000000001/issues/42.md"
        text = "# 42: Corrigir a cobranca\n\nFonte externa: dado de terceiros.\nSituacao: aberto\n"
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, [{"path": external, "hash": "c" * 64, "text": text}])
            found = rag.search(root, PROJECT_A, "cobranca")
            self.assertEqual(found[0]["filePath"], external)
            self.assertTrue(found[0]["chunkId"].startswith("@external/"))

            # A autorizacao foi retirada: o motor deixa de mandar a fonte e o indice a apaga.
            revoked = rag.sync(root, PROJECT_A, [{"path": "docs/a.md", "hash": "a" * 64, "text": "texto longo o bastante"}])
            self.assertEqual(revoked["removed"], 1)
            self.assertEqual(rag.search(root, PROJECT_A, "cobranca"), [])
            self.assertNotIn(external, [entry["path"] for entry in rag.manifest(root, PROJECT_A)])

    def test_decisao_registrada_e_achada_pela_pergunta_e_sai_do_indice_quando_o_motor_deixa_de_manda_la(self) -> None:
        decision = "@decision/dec-000000000001.md"
        text = "# Decisão registrada: Adiar o marco\n\nDecidido: adiar o marco da migracao em duas semanas.\nMotivo: bloqueios de infraestrutura.\n"
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, [{"path": decision, "hash": "d" * 64, "text": text}])
            found = rag.search(root, PROJECT_A, "adiar migracao infraestrutura")
            self.assertEqual(found[0]["filePath"], decision)
            self.assertTrue(found[0]["chunkId"].startswith("@decision/"))

            # Outro projeto nunca enxerga a decisao deste.
            self.assertEqual(rag.search(root, PROJECT_B, "adiar migracao infraestrutura"), [])

            gone = rag.sync(root, PROJECT_A, [{"path": "docs/a.md", "hash": "a" * 64, "text": "texto longo o bastante"}])
            self.assertEqual(gone["removed"], 1)
            self.assertEqual(rag.search(root, PROJECT_A, "adiar migracao"), [])

    def test_dois_projetos_nao_compartilham_trechos(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, [{"path": "docs/nota.md", "hash": "a" * 64, "text": f"O identificador {TOKEN} fica somente neste projeto."}])
            rag.sync(root, PROJECT_B, [{"path": "docs/nota.md", "hash": "b" * 64, "text": "Este projeto fala de estoque e de catalogo geral."}])
            leaked = rag.search(root, PROJECT_B, TOKEN)
            self.assertEqual(leaked, [])
            found = rag.search(root, PROJECT_A, TOKEN)
            self.assertEqual(found[0]["filePath"], "docs/nota.md")
            self.assertIn(TOKEN, found[0]["excerpt"])
            self.assertNotEqual(found[0]["hash"], "")

    def test_indice_fica_na_pasta_do_projeto_e_o_antigo_e_apagado(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            legacy = Path(root) / PROJECT_A / "index.sqlite"
            legacy.parent.mkdir(parents=True)
            legacy.write_bytes(b"antigo")
            rag.sync(root, PROJECT_A, [{"path": "docs/a.md", "hash": "a" * 64, "text": "texto longo o bastante"}])
            self.assertTrue((Path(root) / "projects" / PROJECT_A / "knowledge" / "index.sqlite").is_file())
            self.assertFalse(legacy.exists())
            self.assertEqual(rag.manifest(root, PROJECT_A), [{"path": "docs/a.md", "hash": "a" * 64}])

    def test_consultar_nao_cria_pasta_nem_apaga_o_indice_antigo(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            legacy = Path(root) / PROJECT_A / "index.sqlite"
            legacy.parent.mkdir(parents=True)
            legacy.write_bytes(b"antigo")

            self.assertEqual(rag.manifest(root, PROJECT_A), [])
            self.assertEqual(rag.lexical(root, PROJECT_A, "texto qualquer"), [])
            self.assertEqual(rag.symbols(root, PROJECT_A, ["Conta"]), [])
            self.assertIsNone(rag.chunk_body(root, PROJECT_A, "docs/a.md#x"))

            self.assertTrue(legacy.is_file())
            self.assertFalse((Path(root) / "projects").exists())

    def test_trecho_mantem_o_id_quando_outra_parte_do_arquivo_muda(self) -> None:
        before = "public sealed class Conta\n{\n    public void Debitar(decimal valor) { }\n\n    public void Creditar(decimal valor) { }\n}\n"
        after = before.replace("public void Debitar(decimal valor) { }", "public void Debitar(decimal valor)\n    {\n        Validar(valor);\n    }")
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, [{"path": "src/Conta.cs", "hash": "a" * 64, "text": before}])
            first = rag.symbols(root, PROJECT_A, ["Creditar"])
            changed = rag.sync(root, PROJECT_A, [{"path": "src/Conta.cs", "hash": "b" * 64, "text": after}])
            second = rag.symbols(root, PROJECT_A, ["Creditar"])
        self.assertEqual(first[0]["chunkId"], "src/Conta.cs#sym:Conta.Creditar")
        self.assertEqual(second[0]["chunkId"], first[0]["chunkId"])
        self.assertEqual(second[0]["documentVersion"], 2)
        self.assertTrue(changed["valid"])

    def test_metadados_e_procedencia_de_cada_trecho(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, [{"path": "src/Billing/Service.cs", "hash": "a" * 64,
                                        "text": "namespace Loja;\n\npublic class Service\n{\n    public void Cobrar() { }\n}\n"}])
            hit = rag.symbols(root, PROJECT_A, ["Service.Cobrar"])[0]
        self.assertEqual(hit["filePath"], "src/Billing/Service.cs")
        self.assertEqual(hit["language"], "csharp")
        self.assertEqual(hit["module"], "src/Billing")
        self.assertEqual(hit["kind"], "member")
        self.assertEqual(hit["hash"], "a" * 64)
        self.assertGreater(hit["startLine"], 1)

    def test_texto_ausente_fica_pendente_e_nao_derruba_o_resto(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            stats = rag.sync(root, PROJECT_A, [
                {"path": "docs/a.md", "hash": "a" * 64, "text": "texto longo o bastante"},
                {"path": "docs/b.md", "hash": "b" * 64},
            ])
        self.assertEqual(stats["pending"], 1)
        self.assertEqual(stats["documents"], 1)

    def test_sobrecarga_depois_de_metodo_longo_ganha_id_proprio_e_o_arquivo_entra_inteiro(self) -> None:
        # Validacao real C1: o metodo longo vira Compute e Compute~2, e a sobrecarga tambem pedia Compute~2.
        corpo = "".join(f"        total += Parcela({n}) * Taxa({n});\n" for n in range(120))
        text = (
            "public class Previsao\n{\n"
            f"    public decimal Compute(DateTime inicio)\n    {{\n        var total = 0m;\n{corpo}        return total;\n    }}\n\n"
            "    public decimal Compute(int dias)\n    {\n        return CalculoDaSobrecargaUnica(dias);\n    }\n}\n"
        )
        pieces = chunking.chunk("src/Previsao.cs", text)
        anchors = [piece.anchor for piece in pieces]
        self.assertEqual(len(anchors), len(set(anchors)), anchors)
        with tempfile.TemporaryDirectory() as root:
            stats = rag.sync(root, PROJECT_A, [{"path": "src/Previsao.cs", "hash": "a" * 64, "text": text}])
            self.assertTrue(stats["valid"])
            self.assertEqual(stats["chunks"], len(pieces))
            self.assertEqual(rag.search(root, PROJECT_A, "CalculoDaSobrecargaUnica")[0]["filePath"], "src/Previsao.cs")

    def test_documento_que_o_banco_recusa_fica_de_fora_sozinho(self) -> None:
        real = rag.chunk

        def repete(path: str, text: str) -> list:
            pieces = real(path, text)
            return pieces + pieces if path == "src/ruim.cs" else pieces

        sources = [
            {"path": "docs/a.md", "hash": "a" * 64, "text": "estoque e catalogo do armazem central"},
            {"path": "src/ruim.cs", "hash": "b" * 64, "text": "public class Ruim { public void Falha() { } }"},
            {"path": "docs/c.md", "hash": "c" * 64, "text": "frete e transportadora da regiao sul"},
        ]
        with tempfile.TemporaryDirectory() as root:
            with mock.patch.object(rag, "chunk", repete), mock.patch("sys.stderr") as stderr:
                stats = rag.sync(root, PROJECT_A, sources)
            self.assertFalse(stats["valid"])
            self.assertEqual(stats["documents"], 2)
            self.assertEqual(rag.search(root, PROJECT_A, "transportadora")[0]["filePath"], "docs/c.md")
            self.assertEqual(rag.search(root, PROJECT_A, "Falha"), [])
            logged = "".join(str(call.args[0]) for call in stderr.write.call_args_list if call.args)
            self.assertIn("IntegrityError", logged)
            self.assertNotIn("ruim", logged)

            # Sem o defeito, a sincronização seguinte traz o documento que tinha ficado de fora.
            again = rag.sync(root, PROJECT_A, sources)
            self.assertTrue(again["valid"])
            self.assertEqual(again["documents"], 3)

    def test_reconhece_caminhos_de_teste_e_fixture(self) -> None:
        for path in ("runtime/tests/X/BillingTests.cs", "src/a.test.ts", "web/b.spec.tsx", "intelligence/tests/test_rag.py",
                     "pkg/conta_test.go", "contracts/fixtures/x.json", "src/Loja.Tests/Conta.cs", "src/__tests__/a.js"):
            self.assertTrue(chunking.is_test_path(path), path)
        for path in ("src/Billing/BillingService.cs", "src/testemunha.py", "docs/testes.md", "src/Contest.cs", "src/latest.ts"):
            self.assertFalse(chunking.is_test_path(path), path)

    def test_producao_vem_antes_do_teste_que_repete_as_palavras_da_pergunta(self) -> None:
        # Validacao real M1: nomes longos de testes em portugues casavam com a pergunta e tomavam o topo.
        sources = [
            {"path": "src/Frete.cs", "hash": "a" * 64, "text": "public class Frete\n{\n    // calcula o frete da entrega pela distancia\n    public decimal Calcular() => 0;\n}\n"},
            {"path": "tests/FreteTests.cs", "hash": "b" * 64, "text": "public class FreteTests\n{\n    public void Calcula_o_frete_da_entrega_pela_distancia_e_calcula_o_frete_da_entrega() { }\n}\n"},
        ]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, sources)
            producao = retrieval.search(root, PROJECT_A, "como calcula o frete da entrega pela distancia")
            sobre_testes = retrieval.search(root, PROJECT_A, "quais testes cobrem o frete da entrega pela distancia")
        self.assertEqual(producao[0]["filePath"], "src/Frete.cs")
        self.assertIn("tests/FreteTests.cs", [hit["filePath"] for hit in producao])
        self.assertEqual(sobre_testes[0]["filePath"], "tests/FreteTests.cs")

    @staticmethod
    def _frete_sources() -> list[dict]:
        return [
            {"path": "src/FreteCalculator.cs", "hash": "a" * 64, "text": "public sealed class FreteCalculator\n{\n    public decimal Calcular() => 0;\n}\n"},
            {"path": "src/Pedido.cs", "hash": "b" * 64, "text": "public sealed class Pedido(FreteCalculator frete)\n{\n    private readonly List<Item> itens = [];\n    private readonly List<string> avisos = [];\n    private bool pago;\n    private DateTime criadoEm = DateTime.UtcNow;\n\n    public decimal Total() => frete.Calcular() + 10;\n}\n"},
            {"path": "src/Cupom.cs", "hash": "c" * 64, "text": "// Zera o valor do FreteCalculator.\npublic sealed class Cupom\n{\n    public decimal Desconto() => 0;\n}\n"},
        ]

    def test_arquivo_que_so_cita_o_nome_num_comentario_fica_atras_de_quem_o_usa(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, self._frete_sources())
            with mock.patch.object(retrieval, "COMMENT_WEIGHT", 1.0):
                sem_peso = [hit["filePath"] for hit in retrieval.search(root, PROJECT_A, "FreteCalculator")]
            com_peso = [hit["filePath"] for hit in retrieval.search(root, PROJECT_A, "FreteCalculator")]
        # A premissa: sem o peso, o comentário vence o código que de fato usa o nome (BM25 prefere o trecho curto).
        self.assertLess(sem_peso.index("src/Cupom.cs"), sem_peso.index("src/Pedido.cs"))
        self.assertEqual(com_peso[0], "src/FreteCalculator.cs")
        self.assertLess(com_peso.index("src/Pedido.cs"), com_peso.index("src/Cupom.cs"))

    def test_o_comentario_ainda_aparece_e_so_perde_peso_quando_e_o_unico_que_fala_do_nome(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, self._frete_sources()[2:])
            hits = retrieval.search(root, PROJECT_A, "FreteCalculator")
        self.assertEqual([hit["filePath"] for hit in hits], ["src/Cupom.cs"])

    def test_sigla_e_palavra_comum_em_comentario_nao_perdem_peso(self) -> None:
        # Validação no próprio Spock: "MCP" e "Jira" na pergunta não são nomes de código, e o arquivo certo os cita em comentário.
        sources = [
            {"path": "src/Tools.cs", "hash": "a" * 64, "text": "// Ferramentas do servidor MCP para a IDE.\npublic sealed class Tools\n{\n    public int Count => 3;\n}\n"},
            {"path": "src/Outro.cs", "hash": "b" * 64, "text": "public sealed class Outro\n{\n    public string Name => \"servidor MCP\";\n}\n"},
        ]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, sources)
            with mock.patch.object(retrieval, "COMMENT_WEIGHT", 1.0):
                sem_peso = [(hit["filePath"], hit["score"]) for hit in retrieval.search(root, PROJECT_A, "Quais ferramentas o servidor MCP expõe")]
            com_peso = [(hit["filePath"], hit["score"]) for hit in retrieval.search(root, PROJECT_A, "Quais ferramentas o servidor MCP expõe")]
        self.assertEqual(sem_peso, com_peso)

    def test_so_nome_de_codigo_conta_para_o_peso_do_comentario(self) -> None:
        for name in ("ShippingCalculator", "orderService", "order_service", "DpapiSecretVault"):
            self.assertIsNotNone(retrieval._CODE_NAME.match(name), name)
        for name in ("MCP", "Jira", "REQ-012", "Order.Create", "ab"):
            self.assertIsNone(retrieval._CODE_NAME.match(name), name)

    @staticmethod
    def _impacto_sources() -> list[dict]:
        ruido = "Mudar a regra de taxa quebra o fluxo. Quem vai mudar isso? O que quebra quando mudar? Quebra e mudar de novo.\n"
        auxiliares = "".join(f"    public int Auxiliar{n}(int valor) => valor + {n};\n" for n in range(30))
        return [
            {"path": "src/TaxaPolicy.cs", "hash": "a" * 64, "text": "public sealed class TaxaPolicy\n{\n    public decimal Aplicar(decimal valor) => valor * 0.1m;\n}\n"},
            {"path": "src/Cobranca.cs", "hash": "b" * 64, "text": f"public sealed class Cobranca(TaxaPolicy politica)\n{{\n{auxiliares}    public decimal Total(decimal valor) => valor + politica.Aplicar(valor);\n}}\n"},
            *({"path": f"docs/nota-{n}.md", "hash": f"{n:x}" * 64, "text": f"# Nota {n}\n\n{ruido}{ruido}"} for n in range(1, 9)),
        ]

    def test_pergunta_que_nomeia_codigo_traz_quem_o_menciona_alem_das_palavras_da_frase(self) -> None:
        pergunta = "Se eu mudar o TaxaPolicy, o que quebra?"
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, self._impacto_sources())
            sem_canal = [hit["filePath"] for hit in retrieval.search(root, PROJECT_A, pergunta, 5, mention=False)]
            com_canal = [hit["filePath"] for hit in retrieval.search(root, PROJECT_A, pergunta, 5)]
        # A premissa: as palavras genéricas da frase (mudar, quebra) levam as notas curtas ao topo e o usuário do nome fica de fora.
        self.assertNotIn("src/Cobranca.cs", sem_canal)
        self.assertIn("src/Cobranca.cs", com_canal)
        self.assertIn("src/TaxaPolicy.cs", com_canal)

    def test_canal_de_mencao_so_corre_quando_a_pergunta_tem_nome_de_codigo_e_mais_alguma_coisa(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, self._impacto_sources())
            casos = {
                "Se eu mudar o TaxaPolicy, o que quebra?": 2,
                "TaxaPolicy": 1,
                "  TaxaPolicy ": 1,
                "o que quebra quando mudar a taxa": 1,
                "Quais ferramentas o servidor MCP expõe": 1,
            }
            for pergunta, canais in casos.items():
                with mock.patch.object(retrieval, "_rank", wraps=retrieval._rank) as rank:
                    retrieval.search(root, PROJECT_A, pergunta)
                self.assertEqual(rank.call_count, canais, pergunta)
            for opcoes in ({"mention": False}, {"path_prefixes": ("src/",)}):
                with mock.patch.object(retrieval, "_rank", wraps=retrieval._rank) as rank:
                    retrieval.search(root, PROJECT_A, "Se eu mudar o TaxaPolicy, o que quebra?", **opcoes)
                self.assertEqual(rank.call_count, 1, opcoes)

    def test_canal_de_mencao_respeita_o_limite_e_o_maximo_por_arquivo(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, self._impacto_sources())
            hits = retrieval.search(root, PROJECT_A, "Se eu mudar o TaxaPolicy, o que quebra?", 3)
        self.assertEqual(len(hits), 3)
        paths = [hit["filePath"] for hit in hits]
        self.assertTrue(all(paths.count(path) <= retrieval.PER_FILE for path in paths))

    def test_nomes_de_codigo_da_pergunta(self) -> None:
        self.assertEqual(retrieval._mention_names("Se eu mudar o TenantRateLimiter, o que quebra?"), ["TenantRateLimiter"])
        self.assertEqual(retrieval._mention_names("onde order_service chama o SuiteTenantIsolation"), ["order_service", "SuiteTenantIsolation"])
        for pergunta in ("Quais ferramentas o servidor MCP expõe", "o que diz o REQ-012", "posso incluir um Co-Authored-By", "onde fica o Jira"):
            self.assertEqual(retrieval._mention_names(pergunta), [], pergunta)

    def test_no_maximo_dois_trechos_do_mesmo_arquivo(self) -> None:
        metodos = "".join(f"    public void Cobrar{n}() {{ /* cobranca mensal da assinatura */ }}\n\n" for n in range(6))
        sources = [
            {"path": "src/Cobranca.cs", "hash": "a" * 64, "text": f"public class Cobranca\n{{\n{metodos}}}\n"},
            {"path": "docs/cobranca.md", "hash": "b" * 64, "text": "# Cobranca\n\nA cobranca mensal da assinatura sai no dia 5.\n"},
        ]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, sources)
            hits = retrieval.search(root, PROJECT_A, "cobranca mensal da assinatura")
        paths = [hit["filePath"] for hit in hits]
        self.assertEqual(paths.count("src/Cobranca.cs"), retrieval.PER_FILE)
        self.assertIn("docs/cobranca.md", paths)

    def test_plural_da_pergunta_acha_o_singular_do_texto(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, [{"path": "docs/a.md", "hash": "a" * 64, "text": "Cada trecho tem uma ancora estavel no arquivo."}])
            self.assertEqual(rag.search(root, PROJECT_A, "trechos")[0]["filePath"], "docs/a.md")
            self.assertEqual(rag.search(root, PROJECT_A, "arquivos")[0]["filePath"], "docs/a.md")

    def test_chunking_segue_a_estrutura_da_fonte(self) -> None:
        markdown = chunking.chunk("docs/a.md", "# Guia\n\nIntro.\n\n## Instalação\n\nPasso um.\n\n### Windows\n\nPasso dois.\n")
        self.assertEqual([piece.anchor for piece in markdown], ["h:guia", "h:instalacao", "h:windows"])
        self.assertTrue(markdown[2].body.startswith("Guia > Instalação > Windows"))
        python = chunking.chunk("x.py", "def a():\n    return 1\n\n\nclass B:\n    def c(self):\n        return 2\n")
        self.assertEqual([piece.anchor for piece in python], ["function:a", "class:B"])
        self.assertIn("B.c", python[1].symbols)
        spec = chunking.chunk("spec.md", "## Requisitos\n\n- REQ-001: O SISTEMA DEVE responder.\n")
        self.assertIn("REQ-001", spec[0].symbols)
        csharp = chunking.chunk("T.cs", 'public class Testes\n{\n    public void Escreve()\n    {\n        Gravar("class X { }");\n    }\n}\n')
        self.assertEqual([piece.anchor for piece in csharp], ["type:Testes", "sym:Testes.Escreve"])
        self.assertEqual(rag.query_terms("como o RRF funde as listas de"), ["rrf", "funde", "listas"])
        long_text = "\n\n".join(f"Parágrafo {n} " + "palavra " * 60 for n in range(10))
        parts = chunking.chunk("notas.txt", long_text)
        self.assertTrue(all(len(piece.body) <= chunking.MAX_BODY for piece in parts))

    def test_recuperacao_hibrida_acha_identificador_curto_e_id_de_requisito(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, [
                {"path": "src/Pix.cs", "hash": "a" * 64, "text": "public sealed record Pix(string Key);\n"},
                {"path": "docs/spec.md", "hash": "b" * 64, "text": "## Requisitos\n\n- REQ-012: O SISTEMA DEVE suspender.\n"},
                {"path": "docs/outro.md", "hash": "c" * 64, "text": "Texto sobre pagamentos instantaneos e requisitos gerais."},
            ])
            pix = retrieval.search(root, PROJECT_A, "onde fica o Pix")
            req = retrieval.search(root, PROJECT_A, "o que diz o REQ-012")
        self.assertEqual(pix[0]["filePath"], "src/Pix.cs")
        self.assertIn(pix[0]["retriever"], {"symbol", "fused"})
        self.assertEqual(req[0]["filePath"], "docs/spec.md")
        self.assertEqual(retrieval.identifiers("o que BillingService.Charge faz com calcular_juros e useInvoices"),
                         ["BillingService.Charge", "calcular_juros", "useInvoices"])

    def test_busca_restrita_a_prefixos_ignora_o_resto_do_indice_mesmo_quando_ele_casa_melhor(self) -> None:
        decision = "@decision/dec-000000000001.md"
        query = "adiar migracao faturamento MigracaoFaturamento"
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, [
                {"path": "src/Migracao.cs", "hash": "a" * 64, "text": "public sealed class MigracaoFaturamento { void Adiar() {} }\n"},
                {"path": "docs/migracao.md", "hash": "b" * 64, "text": "# Adiar a migracao do faturamento\n\nAdiar migracao faturamento, adiar migracao.\n"},
                {"path": decision, "hash": "d" * 64, "text": "# Decisão registrada: Adiar\n\nDecidido: adiar a migracao do faturamento.\n"},
            ])
            everything = retrieval.search(root, PROJECT_A, query)
            scoped = retrieval.search(root, PROJECT_A, query, path_prefixes=("@decision/", "@external/"))
            nothing = retrieval.search(root, PROJECT_A, query, path_prefixes=())
            # O prefixo é comparado como texto: os curingas do LIKE não valem aqui.
            literal = retrieval.search(root, PROJECT_A, query, path_prefixes=("%", "_ocs/"))
        self.assertEqual({hit["filePath"] for hit in everything}, {"src/Migracao.cs", "docs/migracao.md", decision})
        self.assertEqual([hit["filePath"] for hit in scoped], [decision])
        self.assertEqual((nothing, literal), ([], []))

    def test_uma_busca_nao_abre_uma_conexao_por_trecho_candidato(self) -> None:
        documents = [
            {"path": f"docs/nota{n}.md", "hash": f"{n:x}" * 64 if n < 16 else "f" * 64, "text": f"cobranca do cliente numero {n} fica registrada aqui"}
            for n in range(12)
        ]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, documents)
            opened: list[int] = []
            original = store.session

            def counting(path):
                opened.append(1)
                return original(path)

            with mock.patch.object(store, "session", counting):
                found = retrieval.search(root, PROJECT_A, "cobranca do cliente", limit=5)

        self.assertEqual(len(found), 5)
        # lexical + simbolos + os corpos de todos os candidatos de uma vez + o vocabulario da ponte do idioma; nunca uma sessao por candidato
        self.assertLessEqual(len(opened), 4)

    def test_chunk_bodies_devolve_o_corpo_de_cada_id_pedido_e_ignora_o_que_nao_existe(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT_A, [{"path": "docs/a.md", "hash": "a" * 64, "text": "alfa mariliz exclusivo neste arquivo longo"}])
            chunk_id = rag.search(root, PROJECT_A, "alfa mariliz")[0]["chunkId"]

            bodies = rag.chunk_bodies(root, PROJECT_A, [chunk_id, "docs/x.md#nao-existe"])

            self.assertEqual(list(bodies), [chunk_id])
            self.assertIn("alfa mariliz", bodies[chunk_id])
            self.assertEqual(rag.chunk_bodies(root, PROJECT_A, []), {})

    def test_recusa_caminho_de_segredo_e_projeto_invalido(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            stats = rag.sync(root, PROJECT_A, [
                {"path": "../.env", "hash": "c" * 64, "text": "API_KEY=abcd1234efgh5678 nao pode entrar"},
                {"path": ".env", "hash": "d" * 64, "text": "API_KEY=abcd1234efgh5678 nao pode entrar"},
                {"path": "docs/ok.md", "hash": "e" * 64, "text": "Texto seguro e longo o bastante para indexar."},
            ])
            self.assertEqual(stats["documents"], 1)
            with self.assertRaises(rag.KnowledgeError):
                rag.sync(root, "../" + PROJECT_A, [])
            with self.assertRaises(rag.KnowledgeError):
                rag.search("/tmp/nao-importa", "p-1", "texto")
