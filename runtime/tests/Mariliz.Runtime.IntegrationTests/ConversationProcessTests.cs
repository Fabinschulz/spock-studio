using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Mariliz.Runtime.IntegrationTests;

// A conversa e a leitura de bloqueantes com o processo real do motor: NDJSON no stdin/stdout, pasta de dados em disco e um repositório git de
// verdade. O que a conversa decide em memória está em ConversationTurnTests e BlockerInvestigationTests; aqui entra o que só o processo prova
// (o método está ligado no Program.cs, anunciado no hello, com o papel e o prazo certos, e responde sem modelo nem integração).
// Sem modelo real: o motor só aceita provedor por endereço https fixo, então a chamada ao modelo não cabe num teste de processo, e o que
// depende dela continua provado só com provedor roteirizado.
public sealed class ConversationProcessTests : IAsyncLifetime
{
    private readonly List<EngineClient> _engines = [];
    private readonly List<string> _folders = [];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach (var engine in _engines) await engine.DisposeAsync();
        foreach (var folder in _folders) Delete(folder);
    }

    private static void Delete(string folder)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    // Os objetos do git são somente leitura no Windows.
                    foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
                    Directory.Delete(folder, recursive: true);
                }
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
        }
    }

    private string NewFolder(string prefix)
    {
        var folder = Directory.CreateTempSubdirectory(prefix).FullName;
        _folders.Add(folder);
        return folder;
    }

    private static void Git(string root, params string[] arguments)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in new[] { "-c", "user.name=teste", "-c", "user.email=teste@example.test", "-c", "commit.gpgsign=false" }.Concat(arguments)) psi.ArgumentList.Add(argument);
        using var process = Process.Start(psi)!;
        process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)} falhou: {error}");
    }

    private static void Write(string root, string relative, string content)
    {
        var full = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new UTF8Encoding(false));
    }

    // Um repositório numa branch de trabalho, com um documento que registra um bloqueio e outro que o contradiz ("sem bloqueios").
    private string NewRepository()
    {
        var root = NewFolder("spock-conversa-projeto-");
        Git(root, "init", "-q", "-b", "main");
        Write(root, "README.md", "# Projeto\n\nLoja de teste.\n");
        Git(root, "add", "-A");
        Git(root, "commit", "-q", "-m", "inicio");
        Git(root, "checkout", "-q", "-b", "feature/APP-12-frete-gratis");
        Write(root, "docs/specs/frete-gratis.md", "# Frete grátis\n\n- Bloqueado: aguardando resposta do cliente sobre o valor mínimo do frete grátis.\n- Sem bloqueios no desenho da tela.\n");
        Git(root, "add", "-A");
        Git(root, "commit", "-q", "-m", "APP-12 frete gratis");
        return root;
    }

    private async Task<(EngineClient Engine, string ProjectId, string Data)> StartAsync(string project)
    {
        var data = NewFolder("spock-conversa-dados-");
        var engine = EngineClient.Start(data);
        _engines.Add(engine);
        await engine.HelloAsync();
        return (engine, await engine.AuthorizeAsync(project), data);
    }

    // Nomes e conteúdo de tudo, menos o .git (o git reescreve o índice ao ler o estado): se a leitura tocar num arquivo do projeto, muda.
    private static string Fingerprint(string root) => string.Concat(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .Where(file => !Path.GetRelativePath(root, file).StartsWith(".git" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        .Order(StringComparer.Ordinal)
        .Select(file => $"{Path.GetRelativePath(root, file)}={Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))}\n"));

    private static JsonObject For(string projectId, string? text = null)
    {
        var parameters = new JsonObject { ["projectId"] = projectId };
        if (text is not null) parameters["text"] = text;
        return parameters;
    }

    [Fact]
    public async Task Hello_anuncia_a_conversa_e_as_leituras_de_bloqueantes_e_o_prazo_do_turno()
    {
        var engine = EngineClient.Start(NewFolder("spock-conversa-dados-"));
        _engines.Add(engine);

        var hello = await engine.HelloAsync();
        await engine.ShutdownAsync();

        var capabilities = hello["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();
        foreach (var method in new[] { "conversation.turn", "engineering.work_context", "engineering.blockers" }) Assert.Contains(method, capabilities);
        // O turno pode somar quatro chamadas ao modelo e oito leituras: o prazo é o do motor, não os 120 s padrão do host.
        Assert.Equal(420, hello["deadlines"]!["conversation.turn"]!.GetValue<int>());
        // A leitura é rápida e roda por qualquer canal: sem prazo próprio.
        Assert.Null(hello["deadlines"]!["engineering.blockers"]);
    }

    [Fact]
    public async Task Sem_modelo_o_turno_diz_que_o_modelo_nao_esta_configurado_e_nada_vai_para_a_sessao()
    {
        var root = NewRepository();
        var (engine, projectId, _) = await StartAsync(root);
        // A pasta de dados é nova, mas o teste não depende da sorte: só chama o turno com o modelo comprovadamente fora.
        var model = await engine.ResultAsync("model.status");
        Assert.False(model["configured"]?.GetValue<bool>() ?? false, $"O teste exige um motor sem modelo: {model.ToJsonString()}");

        var turn = (await engine.ResultAsync("conversation.turn", For(projectId, "Quais tecnologias o projeto usa?")))["turn"]!.AsObject();

        Assert.Equal("model_unavailable", turn["state"]!.GetValue<string>());
        Assert.Null(turn["answer"]);
        Assert.Empty(turn["tools"]!.AsArray());
        var session = await engine.ResultAsync("workspace.session.read", For(projectId));
        Assert.Empty(session["session"]!["messages"]!.AsArray());
        await engine.ShutdownAsync();
    }

    [Fact]
    public async Task Comando_que_e_trabalho_do_Boot_devolve_boot_work_pelo_processo_sem_chamar_o_modelo()
    {
        var root = NewRepository();
        var (engine, projectId, _) = await StartAsync(root);

        var turn = (await engine.ResultAsync("conversation.turn", For(projectId, "Revisar as alterações antes do commit")))["turn"]!.AsObject();

        Assert.Equal("boot_work", turn["state"]!.GetValue<string>());
        Assert.Equal(0, turn["inputTokens"]!.GetValue<int>());
        Assert.Empty(turn["tools"]!.AsArray());
        await engine.ShutdownAsync();
    }

    [Fact]
    public async Task Os_bloqueantes_de_uma_branch_saem_do_repositorio_real_com_evidencia_e_sem_tocar_no_projeto()
    {
        var root = NewRepository();
        var (engine, projectId, _) = await StartAsync(root);
        var before = Fingerprint(root);

        var report = await engine.ResultAsync("engineering.blockers", For(projectId));

        Assert.Equal(before, Fingerprint(root));
        Assert.Equal("branch", report["scope"]!.GetValue<string>());
        Assert.Equal("feature/APP-12-frete-gratis", report["context"]!["git"]!["branch"]!.GetValue<string>());
        var item = Assert.Single(report["items"]!.AsArray(), node => node!["category"]!.GetValue<string>() == "confirmed_block")!;
        Assert.Equal("docs/specs/frete-gratis.md", item["evidence"]!["path"]!.GetValue<string>());
        Assert.Equal(3, item["evidence"]!["line"]!.GetValue<int>());
        Assert.Equal("current_work", item["relation"]!.GetValue<string>());
        // "Sem bloqueios" no mesmo arquivo é negação, não bloqueio.
        Assert.DoesNotContain(report["items"]!.AsArray(), node => node!["evidence"]!["excerpt"]!.GetValue<string>().StartsWith("Sem bloqueios", StringComparison.Ordinal));
        // Sem GitHub nem Jira ligados, o relatório diz o que não consultou em vez de calar.
        var sources = report["sources"]!.AsArray().ToDictionary(node => node!["id"]!.GetValue<string>(), node => node!["state"]!.GetValue<string>());
        Assert.Equal("consulted", sources["document"]);
        Assert.Equal("not_linked", sources["pull_request"]);
        Assert.Equal("not_linked", sources["task"]);
        await engine.ShutdownAsync();
    }

    [Fact]
    public async Task A_pergunta_natural_chega_na_ficha_de_bloqueantes_pelo_Boot_do_processo()
    {
        var root = NewRepository();
        var (engine, projectId, _) = await StartAsync(root);
        var before = Fingerprint(root);

        var boot = (await engine.ResultAsync("boot.start", For(projectId, "Quais são os bloqueantes da atividade atual?")))["boot"]!.AsObject();

        Assert.Equal("engineering.blockers", boot["intent"]!["capabilityId"]!.GetValue<string>());
        Assert.Equal("answered", boot["result"]!["outcome"]!.GetValue<string>());
        Assert.Equal(before, Fingerprint(root));
        await engine.ShutdownAsync();
    }

    [Fact]
    public async Task O_agente_sem_credencial_tambem_le_os_bloqueantes_porque_e_so_leitura()
    {
        var root = NewRepository();
        var data = NewFolder("spock-conversa-dados-");
        var person = EngineClient.Start(data);
        _engines.Add(person);
        await person.HelloAsync();
        var projectId = await person.AuthorizeAsync(root);
        await person.ShutdownAsync();

        // Outro motor sobre os mesmos dados, sem a credencial da pessoa: é o canal do agente.
        var agent = EngineClient.StartUnattested(data);
        _engines.Add(agent);
        await agent.HelloAsync();

        var report = await agent.ResultAsync("engineering.blockers", For(projectId));

        Assert.Equal("branch", report["scope"]!.GetValue<string>());
        await agent.ShutdownAsync();
    }
}
