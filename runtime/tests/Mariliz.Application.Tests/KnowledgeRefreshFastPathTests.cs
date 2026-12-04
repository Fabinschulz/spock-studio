using System.Text.Json.Nodes;
using Mariliz.Application.Engineering;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// O caminho rápido com o git de verdade. Cada cenário termina com a conferência completa: se ela diz que nada mudou, a lista que o
// caminho rápido montou é a mesma que a leitura de todos os arquivos monta. O índice é o dublê em memória (FakeKnowledgeIndex).
public class KnowledgeRefreshFastPathTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private const string Secret = "frete via api com ghp_abcdefghijklmnopqrstuvwxyz0123456789\n";

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public FakeKnowledgeIndex Index { get; }
        public ReadCounter Reads { get; } = new();
        public FakeClock Clock { get; } = new() { UtcNow = Now };
        public string ProjectId { get; }
        public KnowledgeRefreshService Service { get; }

        /// <param name="folder">A pasta do projeto dentro do repositório; vazia quando o projeto é o repositório inteiro.</param>
        public Setup(bool git = true, string folder = "", Action<TempProject>? arrange = null)
        {
            var prefix = folder.Length == 0 ? "" : folder + "/";
            Project.Write(prefix + "README.md", "Guia do projeto: como calcular o frete do carrinho.\n");
            Project.Write(prefix + "docs/prazo.md", "O prazo de entrega é de cinco dias.\n");
            Project.Write(prefix + "docs/troca.md", "A troca é aceita em sete dias.\n");
            Project.Write(prefix + "src/Frete.cs", "public class Frete { public decimal Calcular() => 10m; }\n");
            arrange?.Invoke(Project);
            if (git)
            {
                Project.Git("init", "-q", "-b", "main");
                // Sem isto, desfazer uma edição no Windows devolveria o arquivo com outro fim de linha.
                Project.Git("config", "core.autocrlf", "false");
                Commit("base");
            }

            Index = new FakeKnowledgeIndex(Project.DataDir);
            var engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            var root = folder.Length == 0 ? Project.Root : Path.Combine(Project.Root, folder);
            ProjectId = engine.Workspace.Authorize(root).Project!.ProjectId;
            var store = new FileKnowledgeRefreshStore(Project.DataDir);
            Service = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(new CountingFilesFactory(engine.Files, Reads)), Index, Index, store,
                Project.DataDir, Clock, store, new GitTrackedReader(new SystemProcessRunner()));
        }

        public void Commit(string message)
        {
            Project.Git("add", "-A");
            Project.Git("-c", "commit.gpgsign=false", "commit", "-q", "-m", message);
        }

        public KnowledgeRefresh Fast() => Refresh(KnowledgeRefreshMode.Fast);

        public KnowledgeRefresh Full() => Refresh(KnowledgeRefreshMode.Reconcile);

        private KnowledgeRefresh Refresh(KnowledgeRefreshMode mode)
        {
            Reads.Reset();
            Index.Requests.Clear();
            return Service.RefreshAsync(ProjectId, CancellationToken.None, mode).GetAwaiter().GetResult();
        }

        // Os caminhos cujo texto viajou até o índice na última atualização.
        public List<string> Sent => Index.Requests.SelectMany(request => request["sources"]!.AsArray()).Where(source => source!["text"] is not null)
            .Select(source => source!["path"]!.GetValue<string>()).ToList();

        public string ScanFile => Path.Combine(Project.DataDir, "projects", ProjectId, "knowledge", "scan.json");

        public void Tamper(Action<JsonObject> change)
        {
            var scan = JsonNode.Parse(File.ReadAllText(ScanFile))!.AsObject();
            change(scan);
            File.WriteAllText(ScanFile, scan.ToJsonString());
        }

        public void AssertSameAsFullRead()
        {
            var full = Full();
            Assert.Equal((KnowledgeRefreshOutcomes.UpToDate, 0, 0, 0), (full.Outcome, full.Updated, full.Removed, full.Pending));
            Assert.Empty(Index.Requests);
        }

        public void Dispose() => Project.Dispose();
    }

    [ToolFact("git")]
    public void Sem_mudanca_nenhum_arquivo_do_projeto_e_aberto_e_o_indice_tambem_nao()
    {
        using var s = new Setup();
        s.Full();

        var result = s.Fast();

        Assert.Equal(KnowledgeRefreshOutcomes.UpToDate, result.Outcome);
        Assert.Empty(s.Index.Requests);
        Assert.Equal(0, s.Index.ManifestCalls);
        // Só os arquivos que trazem as regras; nem a análise de arquitetura relê o código.
        Assert.DoesNotContain(s.Reads.Texts, path => path is "README.md" or "docs/prazo.md" or "docs/troca.md" or "src/Frete.cs");
        s.AssertSameAsFullRead();
    }

    [ToolFact("git")]
    public void Arquivo_editado_sem_commit_e_o_unico_aberto_e_o_unico_texto_que_viaja()
    {
        using var s = new Setup();
        s.Full();

        s.Project.Write("docs/prazo.md", "O prazo de entrega passou para três dias.\n");
        var result = s.Fast();

        Assert.Equal((KnowledgeRefreshOutcomes.Updated, 1, 0, 0), (result.Outcome, result.Updated, result.Removed, result.Pending));
        Assert.Equal(["docs/prazo.md"], s.Sent);
        Assert.Single(s.Index.Requests);
        Assert.Equal(1, s.Reads.TextsOf("docs/prazo.md"));
        Assert.Equal(0, s.Reads.TextsOf("docs/troca.md"));
        Assert.Equal(0, s.Reads.TextsOf("README.md"));
        s.AssertSameAsFullRead();
    }

    // O arquivo estava alterado na leitura anterior e agora está limpo: o git não diz que ele mudou de novo, e mudou.
    [ToolFact("git")]
    public void Edicao_desfeita_volta_ao_indice_com_o_texto_do_commit()
    {
        using var s = new Setup();
        s.Full();
        var original = s.Index.Documents["docs/prazo.md"];
        s.Project.Write("docs/prazo.md", "O prazo de entrega passou para três dias.\n");
        s.Fast();
        Assert.NotEqual(original, s.Index.Documents["docs/prazo.md"]);

        s.Project.Git("checkout", "--", "docs/prazo.md");
        var result = s.Fast();

        Assert.Equal(1, result.Updated);
        Assert.Equal(original, s.Index.Documents["docs/prazo.md"]);
        s.AssertSameAsFullRead();

        // Na vez seguinte ele está limpo nas duas leituras e não é mais aberto.
        s.Fast();
        Assert.Equal(0, s.Reads.TextsOf("docs/prazo.md"));
    }

    [ToolFact("git")]
    public void Mudanca_que_chegou_por_commit_e_achada_pela_diferenca_entre_os_commits()
    {
        using var s = new Setup();
        s.Full();

        s.Project.Write("docs/troca.md", "A troca é aceita em trinta dias.\n");
        s.Project.Write("docs/novo.md", "Documento que chegou no mesmo commit.\n");
        s.Commit("muda a troca");
        var result = s.Fast();

        Assert.Equal((2, 0, 0), (result.Updated, result.Removed, result.Pending));
        Assert.Equal(["docs/novo.md", "docs/troca.md"], s.Sent.Order(StringComparer.Ordinal));
        Assert.Equal(0, s.Reads.TextsOf("docs/prazo.md"));
        s.AssertSameAsFullRead();
    }

    [ToolFact("git")]
    public void Arquivo_que_o_git_nao_rastreia_entra_e_e_relido_a_cada_vez()
    {
        using var s = new Setup();
        s.Full();

        s.Project.Write("docs/rascunho.md", "Rascunho ainda sem commit.\n");
        Assert.Equal(1, s.Fast().Updated);
        Assert.Contains("docs/rascunho.md", s.Index.Documents.Keys);

        s.Project.Write("docs/rascunho.md", "Rascunho reescrito, ainda sem commit.\n");
        var result = s.Fast();

        Assert.Equal(1, result.Updated);
        Assert.Equal(["docs/rascunho.md"], s.Sent);
        s.AssertSameAsFullRead();
    }

    // O índice só lê o .gitignore da raiz; o git lê também o das subpastas. O arquivo fica no índice e fora do git.
    [ToolFact("git")]
    public void Arquivo_que_o_git_ignora_e_o_indice_aceita_e_relido_a_cada_vez()
    {
        using var s = new Setup(arrange: project =>
        {
            project.Write("docs/.gitignore", "local.md\n");
            project.Write("docs/local.md", "Anotação local sobre o frete.\n");
        });
        s.Full();
        Assert.Contains("docs/local.md", s.Index.Documents.Keys);

        s.Project.Write("docs/local.md", "Anotação local reescrita.\n");
        var result = s.Fast();

        Assert.Equal(1, result.Updated);
        Assert.Equal(["docs/local.md"], s.Sent);
        s.AssertSameAsFullRead();
    }

    [ToolFact("git")]
    public void Arquivo_que_o_git_foi_mandado_nao_conferir_e_relido_a_cada_vez()
    {
        using var s = new Setup();
        s.Project.Git("update-index", "--assume-unchanged", "docs/prazo.md");
        s.Full();

        s.Project.Write("docs/prazo.md", "O prazo de entrega passou para dois dias.\n");
        var result = s.Fast();

        Assert.Equal(1, result.Updated);
        Assert.Equal(["docs/prazo.md"], s.Sent);
        s.AssertSameAsFullRead();
    }

    [ToolFact("git")]
    public void Arquivo_apagado_sai_do_indice()
    {
        using var s = new Setup();
        s.Full();

        File.Delete(Path.Combine(s.Project.Root, "docs", "troca.md"));
        var result = s.Fast();

        Assert.Equal((0, 1), (result.Updated, result.Removed));
        Assert.DoesNotContain("docs/troca.md", s.Index.Documents.Keys);
        s.AssertSameAsFullRead();
    }

    // As regras de caminho são lidas a cada atualização: quem entra e quem sai não depende do registro da leitura anterior.
    [ToolFact("git")]
    public void Regra_nova_no_gitignore_tira_o_arquivo_do_indice_sem_reler_os_outros()
    {
        using var s = new Setup();
        s.Full();

        s.Project.Write(".gitignore", "docs/troca.md\n");
        var result = s.Fast();

        Assert.Equal(1, result.Removed);
        Assert.DoesNotContain("docs/troca.md", s.Index.Documents.Keys);
        Assert.Equal(0, s.Reads.TextsOf("docs/prazo.md"));
        s.AssertSameAsFullRead();
    }

    [ToolFact("git")]
    public void Segredo_que_aparece_num_arquivo_tira_o_arquivo_do_indice_e_ele_so_e_relido_quando_muda()
    {
        using var s = new Setup();
        s.Full();

        s.Project.Write("docs/prazo.md", Secret);
        var result = s.Fast();

        Assert.Equal(1, result.Removed);
        Assert.DoesNotContain("docs/prazo.md", s.Index.Documents.Keys);
        Assert.Empty(s.Sent);

        s.Commit("segredo");
        s.Fast();
        // Limpo nas duas leituras: o registro lembra que o conteúdo tirou o arquivo, e ele não é aberto.
        s.Fast();
        Assert.Equal(0, s.Reads.TextsOf("docs/prazo.md"));
        Assert.DoesNotContain("docs/prazo.md", s.Index.Documents.Keys);
        s.AssertSameAsFullRead();

        s.Project.Write("docs/prazo.md", "O prazo de entrega é de cinco dias.\n");
        Assert.Equal(1, s.Fast().Updated);
        Assert.Contains("docs/prazo.md", s.Index.Documents.Keys);
    }

    // A análise de arquitetura lê código que não mudou de hash para o índice (e arquivos que o índice nem recebe).
    [ToolFact("git")]
    public void A_analise_de_arquitetura_so_fica_a_anterior_com_a_pasta_limpa_nas_duas_leituras()
    {
        using var s = new Setup(arrange: project =>
            project.Write("backend/src/App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk.Web\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n"));
        s.Full();
        var analysis = s.Index.Documents.Keys.Where(path => path.StartsWith("@analysis/", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(analysis);

        s.Fast();
        Assert.Equal(0, s.Reads.TextsOf("backend/src/App/App.csproj"));
        Assert.All(analysis, path => Assert.Contains(path, s.Index.Documents.Keys));

        s.Project.Write("docs/prazo.md", "O prazo de entrega passou para três dias.\n");
        s.Fast();
        // Refeita: o projeto .NET foi relido pela análise, não pelo índice (o hash dele não mudou).
        Assert.True(s.Reads.TextsOf("backend/src/App/App.csproj") >= 1, string.Join(", ", s.Reads.Texts));
        Assert.All(analysis, path => Assert.Contains(path, s.Index.Documents.Keys));
        s.AssertSameAsFullRead();
    }

    private const string Csproj = "<Project Sdk=\"Microsoft.NET.Sdk.Web\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n";

    private static string AnalysisOf(Setup s) => string.Join("|", s.Index.Documents.Where(document => document.Key.StartsWith("@analysis/", StringComparison.Ordinal))
        .OrderBy(document => document.Key, StringComparer.Ordinal).Select(document => $"{document.Key}={document.Value}"));

    // O projeto .NET está fora do índice pela declaração, mas a análise o lê: nenhum arquivo do índice mudou e a análise mudou.
    [ToolFact("git")]
    public void Arquivo_em_edicao_fora_do_indice_refaz_a_analise_de_arquitetura()
    {
        using var s = new Setup(arrange: project =>
        {
            project.Write("backend/src/App/App.csproj", Csproj);
            project.Write("backend/src/Dominio/Dominio.csproj", Csproj.Replace("Microsoft.NET.Sdk.Web", "Microsoft.NET.Sdk"));
            project.Write("spock.yaml", "schema: 1\nknowledge:\n  exclude:\n    - backend/\n");
        });
        s.Full();
        Assert.DoesNotContain("backend/src/App/App.csproj", s.Index.Documents.Keys);
        var before = AnalysisOf(s);

        s.Project.Write("backend/src/App/App.csproj", Csproj.Replace("</Project>", "<ItemGroup><ProjectReference Include=\"..\\Dominio\\Dominio.csproj\" /></ItemGroup></Project>"));
        s.Fast();

        Assert.NotEqual(before, AnalysisOf(s));
        s.AssertSameAsFullRead();
    }

    // A pasta está limpa para o git nas duas leituras, mas um arquivo que ele não rastreia entrou: a análise anterior não vale.
    [ToolFact("git")]
    public void Arquivo_novo_que_o_git_nao_rastreia_refaz_a_analise_de_arquitetura()
    {
        using var s = new Setup(arrange: project => project.Write("backend/src/App/App.csproj", Csproj));
        s.Full();
        var before = AnalysisOf(s);

        s.Project.Write("backend/src/Dominio/Dominio.csproj", Csproj.Replace("Microsoft.NET.Sdk.Web", "Microsoft.NET.Sdk"));
        s.Fast();

        Assert.NotEqual(before, AnalysisOf(s));
        s.AssertSameAsFullRead();
    }

    [ToolFact("git")]
    public void Projeto_numa_subpasta_do_repositorio_usa_o_caminho_rapido()
    {
        using var s = new Setup(folder: "loja");
        s.Full();

        s.Fast();
        Assert.Equal(0, s.Reads.TextsOf("docs/prazo.md"));

        s.Project.Write("loja/docs/prazo.md", "O prazo de entrega passou para três dias.\n");
        s.Project.Write("fora.md", "Arquivo do repositório, fora da pasta do projeto.\n");
        var result = s.Fast();

        Assert.Equal(1, result.Updated);
        Assert.Equal(["docs/prazo.md"], s.Sent);
        Assert.Equal(0, s.Reads.TextsOf("docs/troca.md"));
        s.AssertSameAsFullRead();
    }

    [ToolFact("git")]
    public void Passado_um_dia_da_ultima_conferencia_completa_o_caminho_rapido_rele_tudo()
    {
        using var s = new Setup();
        s.Full();
        s.Clock.UtcNow = Now.AddHours(23);
        s.Fast();
        Assert.Equal(0, s.Reads.TextsOf("docs/prazo.md"));

        s.Clock.UtcNow = Now + KnowledgeRefreshService.ReconcileAfter;
        Assert.Equal(KnowledgeRefreshOutcomes.UpToDate, s.Fast().Outcome);
        Assert.Equal(1, s.Reads.TextsOf("docs/prazo.md"));
        Assert.Equal(1, s.Reads.TextsOf("docs/troca.md"));

        // A leitura completa renovou o prazo.
        s.Clock.UtcNow += TimeSpan.FromHours(1);
        s.Fast();
        Assert.Equal(0, s.Reads.TextsOf("docs/prazo.md"));
    }

    [ToolFact("git")]
    public void Registro_lido_com_outra_regra_ou_que_nao_bate_com_o_estado_nao_vale()
    {
        using var s = new Setup();
        s.Full();

        s.Tamper(scan => scan["rules"] = "regra-antiga");
        Assert.Equal(KnowledgeRefreshOutcomes.UpToDate, s.Fast().Outcome);
        Assert.Equal(1, s.Reads.TextsOf("docs/prazo.md"));

        s.Tamper(scan => scan["digest"] = new string('0', 64));
        s.Fast();
        Assert.Equal(1, s.Reads.TextsOf("docs/prazo.md"));

        // A leitura completa regravou o registro, e ele volta a valer.
        s.Fast();
        Assert.Equal(0, s.Reads.TextsOf("docs/prazo.md"));
    }

    [ToolFact("git")]
    public void Commit_adulterado_no_registro_nao_vira_opcao_do_git_e_a_atualizacao_rele_tudo()
    {
        using var s = new Setup();
        s.Full();
        s.Tamper(scan => scan["head"] = "--output=invadido.txt");
        s.Project.Write("docs/prazo.md", "O prazo de entrega passou para três dias.\n");

        var result = s.Fast();

        Assert.Equal(1, result.Updated);
        Assert.Equal(1, s.Reads.TextsOf("docs/troca.md"));
        Assert.False(s.Project.Exists("invadido.txt"));
        s.AssertSameAsFullRead();
    }

    [Fact]
    public void Sem_git_o_caminho_rapido_e_a_conferencia_completa()
    {
        using var s = new Setup(git: false);
        s.Full();

        s.Project.Write("docs/prazo.md", "O prazo de entrega passou para três dias.\n");
        var result = s.Fast();

        Assert.Equal(1, result.Updated);
        Assert.Equal(1, s.Reads.TextsOf("docs/troca.md"));
        // O texto só viaja do que mudou também sem git: o registro diz o que o índice já tem.
        Assert.Equal(["docs/prazo.md"], s.Sent);
        s.AssertSameAsFullRead();
    }

    [Fact]
    public void A_conferencia_completa_manda_texto_so_do_que_mudou_numa_rodada_so()
    {
        using var s = new Setup(git: false);
        s.Full();

        s.Project.Write("README.md", "Guia do projeto: o frete agora depende do peso.\n");
        var result = s.Full();

        Assert.Equal(1, result.Updated);
        Assert.Equal(["README.md"], s.Sent);
        Assert.Single(s.Index.Requests);
        Assert.Equal(0, s.Index.ManifestCalls);
    }

    // Outro processo (um fluxo, outra janela da IDE) pode ter gravado no índice depois do registro. O índice acusa o que falta e a
    // rodada seguinte parte do que ele tem de verdade.
    [Fact]
    public void Indice_que_nao_bate_com_o_registro_e_corrigido_na_rodada_seguinte()
    {
        using var s = new Setup(git: false);
        s.Full();
        s.Index.Documents["docs/troca.md"] = new string('f', 64);

        s.Project.Write("README.md", "Guia do projeto: o frete agora depende do peso.\n");
        var result = s.Full();

        Assert.Equal((2, 0), (result.Updated, result.Pending));
        Assert.Equal(2, s.Index.Requests.Count);
        Assert.Equal(["README.md", "docs/troca.md"], s.Sent.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Atualizacao_que_parou_no_meio_continua_de_onde_o_indice_parou()
    {
        using var s = new Setup(git: false);
        s.Index.Refused.Add("README.md");
        Assert.Equal(KnowledgeRefreshOutcomes.Partial, s.Full().Outcome);
        Assert.False(File.Exists(s.ScanFile));

        s.Index.Refused.Clear();
        var result = s.Full();

        Assert.Equal((KnowledgeRefreshOutcomes.Updated, 1, 0), (result.Outcome, result.Updated, result.Pending));
        // Sem reenviar o que já estava no índice.
        Assert.Equal(["README.md"], s.Sent);
        Assert.Single(s.Index.Requests);
        Assert.True(File.Exists(s.ScanFile));
    }

    // Uma rodada leva até 1,5 milhão de caracteres. As seguintes partem do que a primeira leu e só abrem o que ainda falta.
    [Fact]
    public void Projeto_que_nao_cabe_em_uma_rodada_le_cada_arquivo_uma_vez_para_decidir_e_outra_so_se_o_texto_ficou_para_depois()
    {
        using var s = new Setup(git: false);
        for (var i = 0; i < 12; i++)
            s.Project.Write($"docs/guia-{i:00}.md", string.Concat(Enumerable.Repeat($"Linha de texto comum do guia {i}, sem nada de especial.\n", 4_000)));

        var result = s.Full();

        Assert.Equal((KnowledgeRefreshOutcomes.Updated, 0), (result.Outcome, result.Pending));
        Assert.True(s.Index.Requests.Count >= 2, $"Rodadas: {s.Index.Requests.Count}");
        var guides = Enumerable.Range(0, 12).Select(i => $"docs/guia-{i:00}.md").ToList();
        Assert.All(guides, path => Assert.Contains(path, s.Index.Documents.Keys));
        // Cada texto viaja uma vez só.
        Assert.All(guides, path => Assert.Equal(1, s.Sent.Count(sent => sent == path)));
        Assert.All(guides, path => Assert.InRange(s.Reads.TextsOf(path), 1, 2));
        s.AssertSameAsFullRead();
    }
}
