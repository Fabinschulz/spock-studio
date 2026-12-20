import tempfile
import unittest

import _paths  # noqa: F401

from knowledge import graph, retrieval, structure
from knowledge import index as rag

PROJECT = "p-bbbbbbbbbbbb"


def _source(path: str, text: str, digest: str = "a") -> dict:
    return {"path": path, "hash": digest * 64, "text": text}


def _edges(path: str, text: str) -> set[tuple[str, str]]:
    return set(structure.extract(path, text).edges)


def _provides(path: str, text: str) -> set[tuple[str, str]]:
    return set(structure.extract(path, text).provides)


class ExtractionTests(unittest.TestCase):
    def test_typescript_resolve_relativo_alias_barrel_e_ignora_pacote_e_comentario(self) -> None:
        text = (
            "import React from 'react';\n"
            "import type { Pedido } from './tipos';\n"
            "import {\n  calcular,\n  somar,\n} from '../servico/frete.ts';\n"
            "export * from './itens';\n"
            "import { cliente } from '@/shared/api';\n"
            "// import { fantasma } from './comentado';\n"
            "const texto = \"import x from './em-string'\";\n"
            "const tardio = () => import('./tardio');\n"
            "const antigo = require('../legado/util.js');\n"
        )

        edges = _edges("web/src/pedido/tela.tsx", text)

        self.assertEqual({
            ("imports", "path:web/src/pedido/tipos"),
            ("imports", "path:web/src/servico/frete"),
            ("imports", "path:web/src/pedido/itens"),
            ("imports", "ts:@/shared/api"),
            ("imports", "ts:react"),
            ("imports", "path:web/src/pedido/tardio"),
            ("imports", "path:web/src/legado/util"),
        }, edges)

    def test_typescript_oferece_o_caminho_e_a_pasta_quando_e_index(self) -> None:
        self.assertIn(("path:web/src/shared/api", ""), _provides("web/src/shared/api/index.ts", "export const a = 1;\n"))
        self.assertIn(("path:web/src/shared/api/index", ""), _provides("web/src/shared/api/index.ts", "export const a = 1;\n"))
        self.assertIn(("name:frete", ""), _provides("web/src/servico/frete.ts", "export const a = 1;\n"))

    def test_import_que_nao_e_relativo_guarda_o_texto_para_a_consulta_ligar(self) -> None:
        text = "import { a } from '@/shared/api';\nimport b from 'lodash/fp';\nimport 'node:fs';\nimport c from '@/icons/logo.svg?react';\n"
        self.assertEqual({
            ("imports", "ts:@/shared/api"), ("imports", "ts:lodash/fp"), ("imports", "ts:@/icons/logo.svg"),
        }, _edges("app/pedido/tela.tsx", text))

    def test_python_resolve_absoluto_relativo_e_ignora_a_biblioteca_padrao(self) -> None:
        text = (
            "import json\nimport os.path\n"
            "from knowledge import index\n"
            "from knowledge.chunking import chunk\n"
            "from . import vizinho\n"
            "from ..base import modelo\n"
            "import terceiros.cliente\n"
        )

        edges = _edges("intelligence/fluxo/passo/no.py", text)

        self.assertEqual({
            ("imports", "py:knowledge"), ("imports", "py:knowledge.index"),
            ("imports", "py:knowledge.chunking"), ("imports", "py:knowledge.chunking.chunk"),
            ("imports", "path:intelligence/fluxo/passo/vizinho"),
            ("imports", "path:intelligence/fluxo/base"), ("imports", "path:intelligence/fluxo/base/modelo"),
            ("imports", "py:terceiros.cliente"),
        }, edges)

    def test_python_oferece_os_sufixos_do_caminho_e_o_pacote_pelo_init(self) -> None:
        module = _provides("intelligence/knowledge/index.py", "x = 1\n")
        package = _provides("intelligence/knowledge/__init__.py", "")

        self.assertLessEqual({("py:index", ""), ("py:knowledge.index", ""), ("py:intelligence.knowledge.index", ""),
                              ("path:intelligence/knowledge/index", "")}, module)
        self.assertLessEqual({("py:knowledge", ""), ("py:intelligence.knowledge", ""), ("path:intelligence/knowledge", "")}, package)

    def test_csharp_tira_tipos_do_codigo_e_nao_de_comentario_string_membro_ou_propriedade(self) -> None:
        text = (
            "using System.Text;\nusing Loja.Frete;\nusing static Loja.Util.Texto;\nusing Apelido = Loja.Outro.Coisa;\n\n"
            "namespace Loja.Pedidos.Api;\n\n"
            "/// <summary>Usa o Fantasma do comentario.</summary>\n"
            "public sealed class Fechamento(Tabela tabela) : IFechamento\n{\n"
            "    private readonly Dictionary<string, Faixa> _faixas = new();\n"
            "    public decimal Total { get; init; }\n"
            "    public Recibo Fechar(Pedido pedido)\n    {\n"
            "        var nome = \"class Enganosa\";\n"
            "        var calculo = new Calculadora(tabela);\n"
            "        Validar(pedido);\n"
            "        return new Recibo { Total = calculo.Somar(pedido.Itens), Estado = Situacao.Fechado };\n"
            "    }\n"
            "    private void Validar(Pedido pedido) { }\n}\n"
        )

        relations = structure.extract("src/Loja/Pedidos/Fechamento.cs", text)
        used = {target for kind, target in relations.edges if kind == "uses"}

        self.assertLessEqual({"cs:Tabela", "cs:IFechamento", "cs:Faixa", "cs:Recibo", "cs:Pedido", "cs:Calculadora", "cs:Situacao"}, used)
        self.assertTrue(used.isdisjoint({"cs:Fantasma", "cs:Enganosa", "cs:Fechamento", "cs:Validar", "cs:Fechar", "cs:Somar",
                                         "cs:Itens", "cs:Fechado", "cs:Total", "cs:Estado", "cs:Loja", "cs:Apelido"}))
        self.assertIn(("cs:Fechamento", "Loja.Pedidos.Api"), relations.provides)
        self.assertEqual(["Loja.Pedidos.Api", "Loja.Pedidos", "Loja", "System.Text", "Loja.Frete", "Loja.Util", ""], relations.scopes)

    def test_java_e_kotlin_ligam_pelo_import_qualificado(self) -> None:
        java = "package loja.pedido;\n\nimport loja.frete.Tabela;\nimport static loja.util.Texto.limpar;\n\npublic class Fechamento {}\n"

        relations = structure.extract("src/main/java/loja/pedido/Fechamento.java", java)

        self.assertIn(("jvm:loja.pedido.Fechamento", ""), relations.provides)
        self.assertIn(("imports", "jvm:loja.frete.Tabela"), relations.edges)

    def test_o_teste_procura_o_arquivo_testado_pelo_nome(self) -> None:
        for path, stem in (("tests/FreteTests.cs", "frete"), ("src/frete.test.tsx", "frete"), ("tests/test_frete.py", "frete"),
                           ("src/frete.service.spec.ts", "frete.service"), ("tests/frete_test.py", "frete")):
            with self.subTest(path=path):
                self.assertIn(("tests", f"name:{stem}"), structure.extract(path, "x = 1\n").edges)

    def test_markdown_e_texto_nao_entram_no_mapa_e_o_arquivo_gerado_tem_teto(self) -> None:
        self.assertEqual(structure.Relations(), structure.extract("docs/guia.md", "import x from './y'\n"))
        many = "namespace N;\npublic class Gerado\n{\n" + "".join(f"    Tipo{n} campo{n};\n" for n in range(2000)) + "}\n"
        self.assertEqual(structure.MAX_EDGES, len(structure.extract("src/Gerado.cs", many).edges))


class GraphTests(unittest.TestCase):
    SOURCES = [
        _source("web/src/servico/frete.ts", "export function calcularFrete(peso: number) { return peso * 2; }\n"),
        _source("web/src/servico/index.ts", "export * from './frete';\n"),
        _source("web/src/pedido/tela.tsx", "import { calcularFrete } from '@/servico';\nexport const Tela = () => calcularFrete(1);\n"),
        _source("web/src/pedido/frete.ts", "export const outroFrete = 1;\n"),
        _source("web/src/servico/frete.test.ts", "import { calcularFrete } from './frete';\ntest('frete', () => calcularFrete(1));\n"),
        _source("docs/frete.md", "# Frete\n\nVeja web/src/servico/frete.ts e a funcao calcularFrete.\n"),
        _source("src/Loja/Frete/Tabela.cs", "namespace Loja.Frete;\n\npublic class Tabela\n{\n    public decimal Preco(decimal peso) => peso;\n}\n"),
        _source("src/Loja/Outro/Tabela.cs", "namespace Loja.Outro;\n\npublic class Tabela\n{\n}\n"),
        _source("src/Loja/Pedidos/Fechamento.cs",
                "using Loja.Frete;\n\nnamespace Loja.Pedidos;\n\npublic class Fechamento\n{\n    private readonly Tabela _tabela = new();\n}\n"),
        _source("src/Loja/Pedidos/Recibo.cs", "namespace Loja.Pedidos;\n\npublic record Recibo(Fechamento Origem);\n"),
        _source("src/Loja/Relatorio/Resumo.cs", "namespace Loja.Relatorio;\n\n// A Tabela aparece so no comentario.\npublic class Resumo\n{\n    private string Tabela = \"\";\n}\n"),
        _source("tests/Loja.Tests/FechamentoTests.cs",
                "using Loja.Pedidos;\n\nnamespace Loja.Tests;\n\npublic class FechamentoTests\n{\n    private readonly Fechamento _alvo = new();\n}\n"),
        _source("intelligence/knowledge/__init__.py", "VERSAO = 1\n"),
        _source("intelligence/knowledge/index.py", "def sync():\n    return 1\n"),
        _source("intelligence/knowledge/retrieval.py", "from knowledge import index\n\n\ndef search():\n    return index.sync()\n"),
        _source("intelligence/tests/test_retrieval.py", "from knowledge import retrieval\n\n\ndef test_busca():\n    assert retrieval.search()\n"),
        _source("scripts/index.py", "import json\n\n\ndef main():\n    return json.dumps({})\n"),
    ]

    def setUp(self) -> None:
        self._root = tempfile.TemporaryDirectory()
        self.addCleanup(self._root.cleanup)
        self.root = self._root.name
        rag.sync(self.root, PROJECT, self.SOURCES)

    def _out(self, path: str) -> dict[str, str]:
        return graph.related(self.root, PROJECT, [path]).get(path, {})

    def test_import_pelo_alias_chega_ao_barrel_e_nao_ao_homonimo(self) -> None:
        self.assertEqual({"web/src/servico/index.ts": "imports"}, self._out("web/src/pedido/tela.tsx"))
        self.assertEqual({"web/src/servico/frete.ts": "imports"}, self._out("web/src/servico/index.ts"))

    def test_quem_depende_de_um_arquivo_sai_com_o_teste_marcado(self) -> None:
        found = {(item["path"], item["kind"], item["direction"]) for item in graph.neighbors(self.root, PROJECT, "web/src/servico/frete.ts")}

        self.assertEqual({
            ("web/src/servico/index.ts", "imports", "in"),
            ("web/src/servico/frete.test.ts", "tests", "in"),
        }, found)
        self.assertEqual(["web/src/servico/frete.test.ts"], graph.dependents(self.root, PROJECT, "web/src/servico/frete.ts", "tests"))

    def test_csharp_so_liga_com_o_namespace_a_vista(self) -> None:
        self.assertEqual({"src/Loja/Frete/Tabela.cs": "uses"}, self._out("src/Loja/Pedidos/Fechamento.cs"))
        # Mesmo namespace, sem using.
        self.assertEqual({"src/Loja/Pedidos/Fechamento.cs": "uses"}, self._out("src/Loja/Pedidos/Recibo.cs"))
        # O nome num comentario e numa propriedade nao e dependencia, e o namespace do tipo nem esta a vista.
        self.assertEqual({}, self._out("src/Loja/Relatorio/Resumo.cs"))

    def test_teste_de_csharp_liga_pelo_uso_e_pela_convencao(self) -> None:
        self.assertEqual({"src/Loja/Pedidos/Fechamento.cs": "tests"}, self._out("tests/Loja.Tests/FechamentoTests.cs"))
        self.assertEqual(
            {"src/Loja/Pedidos/Recibo.cs", "tests/Loja.Tests/FechamentoTests.cs"},
            set(graph.dependents(self.root, PROJECT, "src/Loja/Pedidos/Fechamento.cs")),
        )

    def test_python_escolhe_o_modulo_da_raiz_de_quem_importa(self) -> None:
        # O __init__.py do pacote some quando o modulo importado de dentro dele foi achado.
        self.assertEqual({"intelligence/knowledge/index.py": "imports"}, self._out("intelligence/knowledge/retrieval.py"))
        self.assertEqual({"intelligence/knowledge/retrieval.py": "tests"}, self._out("intelligence/tests/test_retrieval.py"))
        self.assertNotIn("scripts/index.py", graph.dependents(self.root, PROJECT, "intelligence/knowledge/index.py"))
        self.assertEqual([], graph.dependents(self.root, PROJECT, "scripts/index.py"))

    def test_convencao_de_nome_so_vale_junto_do_import(self) -> None:
        # Existem dois frete.ts; o teste importa um deles.
        self.assertEqual({"web/src/servico/frete.ts": "tests"}, self._out("web/src/servico/frete.test.ts"))
        self.assertEqual(["web/src/servico/frete.test.ts"], graph.pairs(self.root, PROJECT, "web/src/servico/frete.ts"))
        # O nome bate com um unico arquivo, mas o teste nao o importa: nao e par.
        rag.sync(self.root, PROJECT, [*self.SOURCES, _source("tests/test_index.py", "def test_nada():\n    assert True\n")])
        self.assertEqual({}, self._out("tests/test_index.py"))
        self.assertEqual([], graph.pairs(self.root, PROJECT, "scripts/index.py"))

    def test_csharp_acha_o_tipo_escrito_com_parte_do_namespace_e_o_using_static(self) -> None:
        rag.sync(self.root, PROJECT, [
            *self.SOURCES,
            _source("src/Loja/Util/Texto.cs",
                    "namespace Loja.Util;\n\npublic static class Texto\n{\n    public static string Limpar(string valor) => valor;\n}\n"),
            _source("src/Loja/Pedidos/Etiqueta.cs",
                    "using Loja.Frete;\nusing static Loja.Util.Texto;\n\nnamespace Loja.Pedidos;\n\npublic class Etiqueta\n{\n"
                    "    public string Preco() => Limpar(Frete.Tabela.Padrao.ToString());\n}\n"),
        ])

        self.assertEqual({"src/Loja/Util/Texto.cs": "uses", "src/Loja/Frete/Tabela.cs": "uses"}, self._out("src/Loja/Pedidos/Etiqueta.cs"))

    def test_reindexar_um_arquivo_refaz_so_as_relacoes_dele(self) -> None:
        before = graph.stats(self.root, PROJECT)
        changed = [dict(item) for item in self.SOURCES]
        for item in changed:
            if item["path"] == "web/src/pedido/tela.tsx":
                item.update(hash="b" * 64, text="import { outroFrete } from './frete';\nexport const Tela = () => outroFrete;\n")

        stats = rag.sync(self.root, PROJECT, changed)

        self.assertEqual((1, len(self.SOURCES) - 1), (stats["updated"], stats["unchanged"]))
        self.assertEqual({"web/src/pedido/frete.ts": "imports"}, self._out("web/src/pedido/tela.tsx"))
        self.assertEqual(before["edges"], graph.stats(self.root, PROJECT)["edges"])

    def test_arquivo_removido_leva_as_proprias_linhas_e_quem_dependia_fica_sem_alvo(self) -> None:
        rag.sync(self.root, PROJECT, [item for item in self.SOURCES if item["path"] != "web/src/servico/frete.ts"])

        self.assertEqual({}, self._out("web/src/servico/index.ts"))
        self.assertEqual([], graph.neighbors(self.root, PROJECT, "web/src/servico/frete.ts"))

    def test_o_modulo_mostra_so_o_que_o_liga_ao_resto_com_quantos_arquivos_falam_com_cada_vizinho(self) -> None:
        found = graph.around(self.root, PROJECT, "src/Loja/Pedidos")

        self.assertEqual(2, found["members"])
        self.assertFalse(found["truncated"])
        relations = {(item["path"], item["kind"], item["direction"]): item["via"] for item in found["relations"]}
        # Recibo usa Fechamento, mas os dois estao dentro do modulo: nao e relacao de fora.
        self.assertNotIn(("src/Loja/Pedidos/Fechamento.cs", "uses", "out"), relations)
        self.assertEqual(1, relations[("src/Loja/Frete/Tabela.cs", "uses", "out")])
        self.assertEqual(1, relations[("tests/Loja.Tests/FechamentoTests.cs", "tests", "in")])
        # Quem depende vem antes de quem e dependencia, e o teste antes dos outros dependentes.
        self.assertEqual("in", found["relations"][0]["direction"])
        self.assertIsNotNone(found["indexedAt"])

    def test_o_arquivo_tambem_e_um_modulo_de_um_so_membro_e_o_nome_parecido_nao_entra(self) -> None:
        found = graph.around(self.root, PROJECT, "web/src/servico/frete.ts")

        self.assertEqual(1, found["members"])
        self.assertEqual({"web/src/servico/index.ts", "web/src/servico/frete.test.ts"}, {item["path"] for item in found["relations"]})
        # "web/src/servico" como pasta nao leva "web/src/servico-extra".
        rag.sync(self.root, PROJECT, [*self.SOURCES, _source("web/src/servico-extra/x.ts", "export const x = 1;\n")])
        self.assertEqual(3, graph.around(self.root, PROJECT, "web/src/servico")["members"])

    def test_o_modulo_grande_e_cortado_com_aviso_e_caminho_sem_indice_volta_vazio(self) -> None:
        many = [_source(f"big/f{n:03}.py", "x = 1\n") for n in range(graph.MAX_MEMBERS + 5)]
        rag.sync(self.root, PROJECT, [*self.SOURCES, *many])
        found = graph.around(self.root, PROJECT, "big")
        self.assertEqual((graph.MAX_MEMBERS, True), (found["members"], found["truncated"]))
        self.assertEqual({"members": 0, "truncated": False, "relations": [], "indexedAt": None}, graph.around(self.root, PROJECT, "nao/existe"))
        with tempfile.TemporaryDirectory() as empty:
            self.assertEqual(0, graph.around(empty, PROJECT, "a")["members"])

    def test_projeto_sem_indice_nao_tem_vizinho_nem_cria_arquivo(self) -> None:
        with tempfile.TemporaryDirectory() as empty:
            self.assertEqual([], graph.neighbors(empty, PROJECT, "a.ts"))
            self.assertEqual({}, graph.related(empty, PROJECT, ["a.ts"]))
            self.assertEqual({"edges": 0, "provides": 0}, graph.stats(empty, PROJECT))


class RelationChannelTests(unittest.TestCase):
    def _index(self, sources: list[dict]) -> str:
        root = tempfile.TemporaryDirectory()
        self.addCleanup(root.cleanup)
        rag.sync(root.name, PROJECT, sources)
        return root.name

    def _paths(self, root: str, query: str, **options) -> list[str]:
        return [hit["filePath"] for hit in retrieval.search(root, PROJECT, query, 5, expand_query=False, **options)]

    def test_a_pergunta_que_casa_com_o_teste_traz_o_arquivo_testado(self) -> None:
        # O arquivo de producao nao tem nenhuma palavra da pergunta: so o nome do teste, em portugues, casa.
        root = self._index([
            _source("src/Loja/Cobranca/Ledger.cs", "namespace Loja.Cobranca;\n\npublic class Ledger\n{\n    public void Post() { }\n}\n"),
            _source("tests/Loja.Tests/LedgerTests.cs",
                    "using Loja.Cobranca;\n\nnamespace Loja.Tests;\n\npublic class LedgerTests\n{\n"
                    "    public void Estorno_do_boleto_vencido_devolve_o_valor_ao_cliente()\n    {\n        new Ledger().Post();\n    }\n}\n"),
        ])

        without = self._paths(root, "estorno do boleto vencido", relations=False)
        found = retrieval.search(root, PROJECT, "estorno do boleto vencido", 5, expand_query=False)

        self.assertNotIn("src/Loja/Cobranca/Ledger.cs", without)
        self.assertEqual(["tests/Loja.Tests/LedgerTests.cs", "src/Loja/Cobranca/Ledger.cs"], list(dict.fromkeys(hit["filePath"] for hit in found)))
        self.assertEqual("relation", found[-1]["retriever"])

    def test_vizinho_de_um_dos_melhores_sobe_sem_passar_de_quem_o_puxou(self) -> None:
        filler = [
            _source(f"src/nota{n}.ts", f"export const nota{n} = 'o calculo do frete por faixa de peso, nota {n}';\n", "c")
            for n in range(6)
        ]
        root = self._index([
            _source("src/frete.ts", "// calculo do frete por faixa de peso\nexport function calcularFretePorFaixaDePeso() { return 1; }\n"),
            _source("src/carrinho.ts", "import { calcularFretePorFaixaDePeso } from './frete';\n// usa o frete\nexport const total = calcularFretePorFaixaDePeso();\n"),
            *filler,
        ])
        query = "calculo do frete por faixa de peso"

        without = self._paths(root, query, relations=False)
        related = self._paths(root, query, neighbor_boost=0.5)

        self.assertEqual("src/frete.ts", without[0])
        self.assertNotIn("src/carrinho.ts", without)
        self.assertEqual(["src/frete.ts", "src/carrinho.ts"], related[:2])
        # Desligado por padrao: a medicao no repositorio nao mostrou ganho.
        self.assertEqual(without, self._paths(root, query))

    def test_pergunta_sobre_testes_traz_o_teste_do_arquivo_achado(self) -> None:
        root = self._index([
            _source("src/frete.ts", "// calculo do frete por faixa de peso\nexport function calcularFrete() { return 1; }\n"),
            _source("src/frete.test.ts", "import { calcularFrete } from './frete';\nit('soma', () => calcularFrete());\n"),
        ])

        self.assertEqual(["src/frete.ts"], self._paths(root, "testes do calculo por faixa de peso", relations=False))
        self.assertEqual(["src/frete.ts", "src/frete.test.ts"], self._paths(root, "testes do calculo por faixa de peso"))

    def test_sem_relacao_a_ordem_e_a_mesma_e_o_prefixo_desliga_o_canal(self) -> None:
        root = self._index([
            _source("docs/frete.md", "# Frete\n\nO calculo do frete por faixa de peso.\n"),
            _source("src/frete.ts", "// calculo do frete por faixa de peso\nexport function calcularFrete() { return 1; }\n"),
            _source("src/frete.test.ts", "import { calcularFrete } from './frete';\nit('calculo do frete por faixa de peso', () => calcularFrete());\n"),
        ])
        query = "calculo do frete por faixa de peso"

        self.assertEqual(self._paths(root, query, relations=False)[:1], self._paths(root, query)[:1])
        self.assertEqual(["docs/frete.md"], self._paths(root, query, path_prefixes=("docs/",)))


if __name__ == "__main__":
    unittest.main()
