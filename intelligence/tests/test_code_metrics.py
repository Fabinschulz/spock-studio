"""O contador de tamanho e complexidade por texto: C#, TypeScript e Python, com os casos de borda (comentário, string, método aninhado, vazio, gerado, enorme)."""

import time
import unittest

import _paths  # noqa: F401

from knowledge import code_metrics, metrics_rows
from knowledge.code_metrics import FileMetrics, measure

CSHARP = """using System;
namespace Shop.Orders
{
    // um comentario com { chave e if (x)
    public sealed class Pedido : Base
    {
        private readonly string _texto = "{ nao e bloco } if (a) && b";
        public Pedido(IFoo foo) : base(foo)
        {
            _texto = "a";
        }

        [HttpGet("x")]
        public async Task<IActionResult> Obter(int a,
            int b)
        {
            if (a > 1 && b < 2)
            {
                foreach (var item in lista)
                {
                    if (item == 1) { Console.WriteLine("x"); }
                }
            }
            var r = lista.Select(y => { return y > 1 ? 1 : 2; });
            void Local() { if (a > 0) { } }
            return Ok();
        }

        public string Nome { get; set; }
        public int Curto() => 3;
    }
}
"""

TYPESCRIPT = """import { a } from "./a";
export function Tela(props: Props) {
  const [x, setX] = useState(0);
  useEffect(() => {
    if (props.a) {
      for (const i of props.lista) {
        if (i) { setX(1); }
      }
    }
  }, []);
  return <div onClick={() => { setX(2); }}>{props.a ? "a" : "b"}</div>;
}
export const useBar = async (id: string): Promise<void> => {
  try { await go(id); } catch (e) { throw e; }
};
class Caixa {
  private n = 1;
  constructor(private a: string) {
    this.n = 2;
  }
  async rodar(a: number): Promise<number> {
    if (a > 1 || a < 0) { return 1; }
    return 2;
  }
}
"""

PYTHON = '''"""Documentacao do modulo."""


class Servico:
    def tratar(self, x):
        """Documentacao do metodo."""
        if x:
            for i in x:
                if i and x:
                    pass
        elif x > 2:
            pass
        return [y for y in x if y]


def solta():
    pass
'''


def _by_name(text: str, language: str, path: str) -> FileMetrics:
    found = measure(path, language, text)
    assert found is not None
    return found


class CSharpTests(unittest.TestCase):
    def setUp(self) -> None:
        self.found = _by_name(CSHARP, "csharp", "src/Pedido.cs")

    def test_conta_os_metodos_e_ignora_propriedade_e_expressao_com_seta(self) -> None:
        self.assertEqual(2, self.found.methods)  # o construtor e Obter: a propriedade e o método de corpo em seta não têm bloco

    def test_o_metodo_mais_longo_vai_da_assinatura_ao_fecha_chave_sem_o_atributo(self) -> None:
        self.assertEqual(code_metrics.Standout("Pedido.Obter", 14, 14), self.found.longest)

    def test_ramificacoes_somam_condicao_laco_ternario_e_operador_logico_inclusive_da_funcao_local(self) -> None:
        self.assertEqual(code_metrics.Standout("Pedido.Obter", 14, 6), self.found.branchiest)

    def test_aninhamento_e_o_dos_blocos_de_controle_dentro_do_metodo(self) -> None:
        self.assertEqual(3, self.found.deepest.value)

    def test_comentario_e_string_nao_viram_bloco_nem_decisao(self) -> None:
        only_noise = "class A\n{\n    // if (x) { y(); } && ||\n    string t = \"if (a) { b(); } case x\";\n    void F()\n    {\n        var s = \"for (;;) { }\";\n    }\n}\n"

        found = _by_name(only_noise, "csharp", "A.cs")

        self.assertEqual(1, found.methods)
        self.assertIsNone(found.branchiest)

    def test_linhas_de_codigo_nao_contam_brancas_nem_comentario(self) -> None:
        found = _by_name("// só comentário\n\n/* bloco\n   de comentário */\nclass A { }\n", "csharp", "A.cs")

        self.assertEqual(1, found.code_lines)
        self.assertEqual(6, found.lines)

    def test_diretiva_de_preprocessador_nao_e_decisao(self) -> None:
        found = _by_name("class A\n{\n    void F()\n    {\n#if DEBUG\n        x();\n#endif\n    }\n}\n", "csharp", "A.cs")

        self.assertIsNone(found.branchiest)

    def test_classe_dentro_de_classe_leva_o_nome_do_tipo_mais_interno(self) -> None:
        found = _by_name("class Fora\n{\n    class Dentro\n    {\n        void F()\n        {\n            if (a) { }\n        }\n    }\n}\n", "csharp", "A.cs")

        self.assertEqual("Dentro.F", found.longest.name)

    def test_inicializador_de_objeto_nao_e_metodo(self) -> None:
        found = _by_name("class A\n{\n    void F()\n    {\n        var x = new Foo()\n        {\n            Nome = \"a\",\n        };\n    }\n}\n", "csharp", "A.cs")

        self.assertEqual(1, found.methods)


class TypeScriptTests(unittest.TestCase):
    def setUp(self) -> None:
        self.found = _by_name(TYPESCRIPT, "typescript", "src/Tela.tsx")

    def test_funcao_seta_nomeada_construtor_e_metodo_de_classe_sao_metodos_e_o_callback_e_parte_da_funcao(self) -> None:
        self.assertEqual(4, self.found.methods)  # Tela, useBar, constructor, rodar

    def test_o_callback_dentro_da_funcao_soma_ramificacao_e_aninhamento(self) -> None:
        self.assertEqual(code_metrics.Standout("Tela", 2, 4), self.found.branchiest)
        # useEffect(() => { if { for { if } } }): o callback, o if, o for e o if
        self.assertEqual(code_metrics.Standout("Tela", 2, 4), self.found.deepest)

    def test_a_classe_da_nome_ao_metodo(self) -> None:
        found = _by_name("class Caixa {\n  rodar() {\n    if (a) { b(); }\n  }\n}\n", "typescript", "a.ts")
        self.assertEqual("Caixa.rodar", found.longest.name)

    def test_optional_chaining_e_tipo_opcional_nao_sao_ternario(self) -> None:
        found = _by_name("function f(a?: string) {\n  const b = a?.length ?? 0;\n  return b;\n}\n", "typescript", "a.ts")

        self.assertEqual(code_metrics.Standout("f", 1, 1), found.branchiest)

    def test_javascript_vale_como_typescript(self) -> None:
        found = _by_name("function f(a) {\n  if (a) { return 1; }\n  return 2;\n}\n", "javascript", "a.js")

        self.assertEqual(1, found.methods)

    def test_funcao_sem_ponto_e_virgula_entre_declaracoes_continua_achada(self) -> None:
        found = _by_name("const a = 1\nconst b = 2\nfunction f() {\n  if (a) { return 1 }\n}\n", "typescript", "a.ts")

        self.assertEqual(1, found.methods)
        self.assertEqual("f", found.longest.name)

    def test_callback_no_topo_do_arquivo_conta_como_funcao_anonima(self) -> None:
        found = _by_name("app.get('/x', async (req, res) => {\n  if (req.a) { res.send(1); }\n});\n", "typescript", "a.ts")

        self.assertEqual(code_metrics.ANONYMOUS, found.longest.name)


class PythonTests(unittest.TestCase):
    def setUp(self) -> None:
        self.found = _by_name(PYTHON, "python", "pkg/servico.py")

    def test_metodo_e_funcao_de_modulo(self) -> None:
        self.assertEqual(2, self.found.methods)

    def test_ramificacoes_somam_if_elif_laco_operador_e_compreensao(self) -> None:
        # if, for, if, and, elif, o for e o if da compreensão
        self.assertEqual(code_metrics.Standout("Servico.tratar", 5, 7), self.found.branchiest)

    def test_elif_nao_soma_aninhamento(self) -> None:
        self.assertEqual(3, self.found.deepest.value)

    def test_docstring_nao_conta_como_linha_de_codigo(self) -> None:
        self.assertEqual(11, self.found.code_lines)

    def test_funcao_dentro_de_funcao_e_parte_da_de_fora(self) -> None:
        found = _by_name("def fora():\n    def dentro():\n        if x:\n            pass\n    return dentro\n", "python", "a.py")

        self.assertEqual(1, found.methods)
        self.assertEqual(1, found.branchiest.value)
        self.assertEqual(2, found.deepest.value)

    def test_python_que_nao_compila_nao_ganha_medida_inventada(self) -> None:
        self.assertIsNone(measure("a.py", "python", "def (:\n"))


class LimitsTests(unittest.TestCase):
    def test_arquivo_vazio(self) -> None:
        for language, path in (("csharp", "a.cs"), ("typescript", "a.ts"), ("python", "a.py")):
            with self.subTest(language=language):
                found = _by_name("", language, path)
                self.assertEqual(FileMetrics(1, 0, 0), found)

    def test_linguagem_sem_contador_nao_tem_medida(self) -> None:
        self.assertIsNone(measure("a.dart", "dart", "class A {}"))
        self.assertIsNone(measure("A.java", "java", "class A {}"))

    def test_arquivo_gerado_fica_marcado_e_sem_metodos(self) -> None:
        by_header = measure("a.cs", "csharp", "// <auto-generated>\nclass A { void F() { if (a) { } } }\n")
        by_name = measure("Tela.g.cs", "csharp", "class A { }")

        for found in (by_header, by_name):
            self.assertTrue(found.generated)
            self.assertIsNone(found.methods)

    def test_arquivo_enorme_so_tem_as_linhas_contadas_e_nao_demora(self) -> None:
        body = "    void F()\n    {\n        if (a) { b(); }\n    }\n" * (code_metrics.MAX_CHARS // 40 + 10)

        started = time.perf_counter()
        found = _by_name("class A\n{\n" + body + "}\n", "csharp", "A.cs")

        self.assertIsNone(found.methods)
        self.assertGreater(found.code_lines, 1000)
        self.assertLess(time.perf_counter() - started, 2.0)

    def test_chaves_desbalanceadas_nao_quebram_a_contagem(self) -> None:
        for text in ("class A { void F() { if (a) { ", "} } } }", "class A { void F() { } } }"):
            with self.subTest(text=text):
                self.assertIsNotNone(measure("A.cs", "csharp", text))

    def test_blocos_aninhados_muito_fundo_nao_estouram_a_pilha(self) -> None:
        nested = "class A { void F() " + "{ if (a) " * 3000 + "{ }" + " }" * 3000 + " }"
        self.assertIsNotNone(measure("A.cs", "csharp", nested))


class RowsTests(unittest.TestCase):
    def test_codifica_e_le_de_volta_e_o_formato_desconhecido_vira_sem_medida(self) -> None:
        found = _by_name(CSHARP, "csharp", "src/Pedido.cs")

        self.assertEqual(found, metrics_rows.decode(metrics_rows.encode(found)))
        self.assertIsNone(metrics_rows.decode('{"v":99,"l":1,"c":1,"m":0}'))
        self.assertIsNone(metrics_rows.decode("não é json"))

    def test_arquivo_gerado_e_arquivo_sem_metodos_passam_pelo_formato(self) -> None:
        for found in (FileMetrics(10, 0, None, generated=True), FileMetrics(5, 4, None), FileMetrics(5, 4, 0)):
            with self.subTest(found=found):
                self.assertEqual(found, metrics_rows.decode(metrics_rows.encode(found)))


if __name__ == "__main__":
    unittest.main()
