using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Core.Policy;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public class KnowledgeSourcesTests
{
    [Theory]
    [InlineData("*.log", "logs/app.log", true)]
    [InlineData("*.log", "app.logx", false)]
    [InlineData("/build", "build/out.txt", true)]
    [InlineData("/build", "src/build/out.txt", false)]
    [InlineData("build/", "src/build/out.txt", true)]
    [InlineData("build/", "build", false)]
    [InlineData("docs/**/rascunho*.md", "docs/a/b/rascunho-1.md", true)]
    [InlineData("docs/**/rascunho*.md", "outros/rascunho-1.md", false)]
    [InlineData("**/secrets/*", "app/secrets/token.txt", true)]
    [InlineData("arquivo?.txt", "arquivo1.txt", true)]
    [InlineData("[ab].txt", "c.txt", false)]
    [InlineData("!importante.log", "importante.log", false)]
    public void Padroes_do_gitignore_casam_como_o_git(string pattern, string path, bool expected)
    {
        Assert.Equal(expected, IgnorePatterns.Parse([pattern]).Matches(path));
    }

    // O prazo de 50 ms é de relógio de parede: uma thread parada pelo escalonador o estoura numa comparação que dura microssegundos.
    // Aqui o prazo curto (1 tick) estoura sempre, porque o retrocesso do padrão confere o relógio; o prazo largo termina a conta, e o
    // resultado tem de ser o do padrão, não "casou".
    [Fact]
    public void Prazo_estourado_numa_comparacao_que_termina_nao_faz_o_caminho_casar()
    {
        var patterns = IgnorePatterns.Parse(["*a*a*a*b"], TimeSpan.FromTicks(1), TimeSpan.FromSeconds(30));
        Assert.False(patterns.Matches(new string('a', 150)));
        Assert.True(patterns.Matches(new string('a', 150) + "b"));
    }

    [Fact]
    public void Padrao_patologico_estoura_nos_dois_prazos_conta_como_casado_e_so_paga_uma_vez()
    {
        // Seis estrelas e um "b" que nunca aparece: o retrocesso cresce com a oitava potência do tamanho do caminho.
        var patterns = IgnorePatterns.Parse(["*a*a*a*a*a*a*b"], TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(200));
        var path = new string('a', 300);
        var first = System.Diagnostics.Stopwatch.StartNew();
        Assert.True(patterns.Matches(path));
        first.Stop();
        var second = System.Diagnostics.Stopwatch.StartNew();
        Assert.True(patterns.Matches(path));
        second.Stop();
        Assert.True(second.Elapsed < first.Elapsed / 4, $"a segunda comparação deveria pular o prazo: {first.Elapsed.TotalMilliseconds:N0} ms e {second.Elapsed.TotalMilliseconds:N0} ms");
    }

    [Fact]
    public void Fontes_respeitam_curingas_segredos_dependencias_e_a_declaracao()
    {
        using var project = TempProject.Dotnet();
        project.Write(".gitignore", "*.log\n**/rascunhos/\n");
        project.Write("app.log", "Linha de log longa o bastante para entrar no indice.");
        project.Write("docs/rascunhos/ideia.md", "Rascunho longo o bastante para entrar no indice.");
        project.Write("docs/guia.md", "Guia longo o bastante para entrar no indice.");
        project.Write("docs/interno/notas.md", "Notas internas longas o bastante para entrar no indice.");
        project.Write("id_rsa", "conteudo qualquer longo o bastante para indexar");
        project.Write("config/credentials.json", "{\"ok\": true, \"texto\": \"longo o bastante\"}");
        project.Write("web/app.min.js", "function a(){return 1}");
        project.Write("pnpm-lock.yaml", "lockfileVersion: 9");
        project.Write("spock.yaml", "schema: 1\nknowledge:\n  exclude:\n    - docs/interno/\n");

        var paths = KnowledgeSources.Select(new LocalProjectFiles(project.Root), new Dictionary<string, string>())
            .Select(source => source.Path).ToList();

        Assert.Contains("docs/guia.md", paths);
        foreach (var blocked in new[] { "app.log", "docs/rascunhos/ideia.md", "docs/interno/notas.md", "id_rsa", "config/credentials.json", "web/app.min.js", "pnpm-lock.yaml" })
            Assert.DoesNotContain(blocked, paths);
    }

    // O arquivo entra inteiro: antes, o texto era cortado em 24.000 caracteres e o fim de um arquivo longo não era achado.
    [Fact]
    public void Arquivo_longo_entra_inteiro_e_so_o_que_passa_do_teto_e_cortado_e_marcado()
    {
        using var project = new TempProject();
        var line = "Linha comum do manual, sem nada de especial.\n";
        var manual = string.Concat(Enumerable.Repeat(line, 2_000)) + "A resposta que fica no fim do manual.\n";
        project.Write("docs/manual.md", manual);
        project.Write("docs/exato.md", new string('a', KnowledgeSources.MaxChars));
        project.Write("docs/gigante.md", new string('b', KnowledgeSources.MaxChars + 10));
        // O par substituto (um emoji) cai bem em cima do teto: cortar no meio deixaria meia letra no fim do texto.
        project.Write("docs/par.md", new string('c', KnowledgeSources.MaxChars - 1) + "😀 fim");
        var files = new LocalProjectFiles(project.Root);

        var evaluated = KnowledgeSources.Evaluate(files).ToDictionary(file => file.Path);

        Assert.True(manual.Length > 24_000);
        Assert.Equal(manual, evaluated["docs/manual.md"].Text);
        Assert.False(evaluated["docs/manual.md"].Cut);
        Assert.Equal(KnowledgeSources.MaxChars, evaluated["docs/exato.md"].Text!.Length);
        Assert.False(evaluated["docs/exato.md"].Cut);
        Assert.Equal(KnowledgeSources.MaxChars, evaluated["docs/gigante.md"].Text!.Length);
        Assert.True(evaluated["docs/gigante.md"].Cut);
        Assert.Equal(KnowledgeSources.MaxChars - 1, evaluated["docs/par.md"].Text!.Length);
        Assert.True(evaluated["docs/par.md"].Cut);
        Assert.EndsWith("fim do manual.\n", KnowledgeSources.Select(files, new Dictionary<string, string>()).Single(source => source.Path == "docs/manual.md").Text);
    }

    // O segredo depois do antigo corte tirava o arquivo da busca só até ali: o resto nem era olhado.
    [Fact]
    public void Segredo_no_fim_de_um_arquivo_longo_tira_o_arquivo_inteiro()
    {
        using var project = new TempProject();
        project.Write("docs/manual.md", string.Concat(Enumerable.Repeat("Linha comum do manual, sem nada de especial.\n", 2_000)) + "token ghp_abcdefghijklmnopqrstuvwxyz0123456789\n");

        var evaluated = Assert.Single(KnowledgeSources.Evaluate(new LocalProjectFiles(project.Root)));

        Assert.Equal(KnowledgeSources.Exclusion.Secret, evaluated.Reason);
    }

    [Fact]
    public void Include_restringe_e_mais_de_quarenta_arquivos_entram()
    {
        using var project = TempProject.Dotnet();
        for (var i = 0; i < 60; i++) project.Write($"docs/nota-{i:00}.md", $"Nota {i} com texto longo o bastante para indexar.");
        project.Write("src/Outro.cs", "class Outro { }");
        project.Write("spock.yaml", "schema: 1\nknowledge:\n  include:\n    - docs/\n");

        var selected = KnowledgeSources.Select(new LocalProjectFiles(project.Root), new Dictionary<string, string>());

        Assert.Equal(60, selected.Count);
        Assert.All(selected, source => Assert.StartsWith("docs/", source.Path));
    }

    [Fact]
    public void Codigo_cjs_e_mjs_entra_antes_de_configuracao_quando_o_limite_corta()
    {
        var project = new MemoryProjectFiles();
        project.Write("electron/main.cjs", "module.exports = { iniciar() { return 1; } };");
        project.Write("services/api/server.mjs", "export function ouvir() { return 2; }");
        project.Write("src/shared/x.cts", "export const x = 1;");
        for (var i = 0; i < KnowledgeSources.MaxFiles; i++) project.Write($"config/c-{i:00000}.json", $"{{\"n\": {i}, \"texto\": \"configuracao\"}}");

        var evaluated = KnowledgeSources.Evaluate(project).ToDictionary(e => e.Path, e => e.Reason);

        foreach (var code in new[] { "electron/main.cjs", "services/api/server.mjs", "src/shared/x.cts" })
            Assert.Equal(KnowledgeSources.Exclusion.None, evaluated[code]);
        Assert.Equal(3, evaluated.Values.Count(reason => reason == KnowledgeSources.Exclusion.OverLimit));
    }

    [Fact]
    public void Codigo_fonte_entra_antes_dos_testes_do_mesmo_tipo_quando_o_limite_corta()
    {
        var project = new MemoryProjectFiles();
        for (var i = 0; i < KnowledgeSources.MaxFiles; i++) project.Write($"scripts/caso-{i:00000}.test.cjs", $"test('caso {i}', () => {{}})");
        project.Write("src/shared/grade.cjs", "module.exports = { faixa() { return null; } };");
        project.Write("tests/unit/grade_spec.py", "def test_x():\n    assert True\n");

        var evaluated = KnowledgeSources.Evaluate(project).ToDictionary(e => e.Path, e => e.Reason);

        Assert.Equal(KnowledgeSources.Exclusion.None, evaluated["src/shared/grade.cjs"]);
        Assert.Equal(KnowledgeSources.Exclusion.OverLimit, evaluated["tests/unit/grade_spec.py"]);
        Assert.Equal(2, evaluated.Values.Count(reason => reason == KnowledgeSources.Exclusion.OverLimit));
    }
}
