using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// O botão "Configurar automaticamente" da tela de Agentes: o motor registra o servidor do Spock na ferramenta, no lugar de a pessoa
// copiar o passo. Claude Code e Codex pela CLI; Cursor e Gemini juntando o JSON do usuário sem tocar no resto.
public sealed class IdeSetupTests : IDisposable
{
    private const string Engine = @"C:\Program Files\Spock\mariliz-runtime.exe";
    private const string Server = "spock-loja";

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly DirectoryInfo _home = Directory.CreateTempSubdirectory("spock-home-");
    private readonly Dictionary<string, string> _installed = [];
    private readonly List<ProcessSpec> _calls = [];
    private readonly List<(string Action, JsonObject Detail)> _audit = [];
    private Func<ProcessSpec, ProcessResult> _reply = _ => new ProcessResult(0, "", "", false, false);
    private bool _launcher;

    public void Dispose()
    {
        _project.Dispose();
        _home.Delete(recursive: true);
    }

    private sealed class MapLocator(Dictionary<string, string> installed) : IExecutableLocator
    {
        public string? Find(string name) => installed.GetValueOrDefault(name);
    }

    private sealed class ScriptedRunner(List<ProcessSpec> calls, Func<Func<ProcessSpec, ProcessResult>> reply) : IProcessRunner
    {
        public Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct)
        {
            calls.Add(spec);
            return Task.FromResult(reply()(spec));
        }
    }

    private sealed class ListAuditLog(List<(string Action, JsonObject Detail)> records) : IAuditLog
    {
        public void Record(string action, JsonObject detail) => records.Add((action, detail));
    }

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private string Authorize() => Workspace().Authorize(_project.Root).Project!.ProjectId;

    private IdeSetupService Service() => new(Workspace(), new IdeConnection(Engine, () => _launcher), new MapLocator(_installed),
        new ScriptedRunner(_calls, () => _reply), new Mariliz.Infrastructure.LocalFileSystem(), new ListAuditLog(_audit), () => _home.FullName);

    private static ProcessResult Failure(string error) => new(1, "", error + "\n", false, false);

    private string Write(string relative, string text)
    {
        var path = Path.Combine(_home.FullName, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public async Task Claude_Code_troca_o_registro_do_projeto_e_diz_que_registrou_quando_ele_nao_existia()
    {
        _installed["claude"] = @"C:\tools\claude.cmd";
        _reply = spec => spec.Arguments[1] == "remove" ? Failure("No MCP server found") : new ProcessResult(0, "Added", "", false, false);
        var projectId = Authorize();

        var result = await Service().ConfigureAsync("claude-code", projectId, Server, CancellationToken.None);

        Assert.Equal(IdeSetupOutcomes.Configured, result.Outcome);
        Assert.All(_calls, call => Assert.Equal(@"C:\tools\claude.cmd", call.Executable));
        Assert.Equal(["mcp", "remove", "--scope", "user", Server], _calls[0].Arguments);
        Assert.Equal(["mcp", "add", "--scope", "user", Server, "--", Engine, "mcp", "--project", projectId], _calls[1].Arguments);
        Assert.Contains("Reinicie", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Com_o_lancador_instalado_a_ferramenta_chama_spock_e_nao_o_caminho_do_motor()
    {
        _installed["claude"] = "/usr/bin/claude";
        _launcher = true;
        var projectId = Authorize();

        await Service().ConfigureAsync("claude-code", projectId, Server, CancellationToken.None);

        Assert.Equal(["mcp", "add", "--scope", "user", Server, "--", "spock", "mcp", "--project", projectId], _calls[1].Arguments);
    }

    [Fact]
    public async Task Registro_que_ja_existia_e_substituido_e_o_resultado_diz_atualizado()
    {
        _installed["claude"] = "/usr/bin/claude";
        var projectId = Authorize();

        var result = await Service().ConfigureAsync("claude-code", projectId, Server, CancellationToken.None);

        Assert.Equal(IdeSetupOutcomes.Updated, result.Outcome);
    }

    [Fact]
    public async Task Codex_usa_o_comando_dele_sem_escopo()
    {
        _installed["codex"] = "/usr/bin/codex";
        var projectId = Authorize();

        await Service().ConfigureAsync("codex", projectId, Server, CancellationToken.None);

        Assert.Equal(["mcp", "remove", Server], _calls[0].Arguments);
        Assert.Equal(["mcp", "add", Server, "--", Engine, "mcp", "--project", projectId], _calls[1].Arguments);
    }

    [Fact]
    public async Task Sem_a_CLI_instalada_nao_roda_nada_e_manda_para_o_passo_manual()
    {
        var projectId = Authorize();

        var result = await Service().ConfigureAsync("claude-code", projectId, Server, CancellationToken.None);

        Assert.Equal(IdeSetupOutcomes.ToolMissing, result.Outcome);
        Assert.Empty(_calls);
        Assert.Contains("passo manual", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Falha_ao_registrar_mostra_o_motivo_da_ferramenta_e_avisa_quando_o_registro_anterior_se_perdeu()
    {
        _installed["claude"] = "/usr/bin/claude";
        _reply = spec => spec.Arguments[1] == "remove" ? new ProcessResult(0, "", "", false, false) : Failure("Permissão negada em ~/.claude.json");
        var projectId = Authorize();

        var result = await Service().ConfigureAsync("claude-code", projectId, Server, CancellationToken.None);

        Assert.Equal(IdeSetupOutcomes.Failed, result.Outcome);
        Assert.Contains("Permissão negada em ~/.claude.json", result.Message, StringComparison.Ordinal);
        Assert.Contains("removido", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CLI_que_nao_responde_a_tempo_falha_sem_travar_a_tela()
    {
        _installed["claude"] = "/usr/bin/claude";
        _reply = spec => spec.Arguments[1] == "remove" ? Failure("nada") : new ProcessResult(-1, "", "", true, false);
        var projectId = Authorize();

        var result = await Service().ConfigureAsync("claude-code", projectId, Server, CancellationToken.None);

        Assert.Equal(IdeSetupOutcomes.Failed, result.Outcome);
        Assert.Contains("não respondeu", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cursor_sem_a_pasta_do_usuario_nao_cria_nada()
    {
        var projectId = Authorize();

        var result = await Service().ConfigureAsync("cursor", projectId, Server, CancellationToken.None);

        Assert.Equal(IdeSetupOutcomes.ToolMissing, result.Outcome);
        Assert.False(Directory.Exists(Path.Combine(_home.FullName, ".cursor")));
    }

    [Fact]
    public async Task Cursor_cria_o_mcp_json_quando_so_a_pasta_existe()
    {
        Directory.CreateDirectory(Path.Combine(_home.FullName, ".cursor"));
        var projectId = Authorize();

        var result = await Service().ConfigureAsync("cursor", projectId, Server, CancellationToken.None);

        Assert.Equal(IdeSetupOutcomes.Configured, result.Outcome);
        var written = JsonNode.Parse(File.ReadAllText(Path.Combine(_home.FullName, ".cursor", "mcp.json")))!;
        Assert.Equal(Engine, written["mcpServers"]![Server]!["command"]!.GetValue<string>());
        Assert.Equal(["mcp", "--project", projectId], written["mcpServers"]![Server]!["args"]!.AsArray().Select(arg => arg!.GetValue<string>()));
        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Cursor_junta_o_servidor_sem_tirar_os_outros_e_guarda_a_copia_do_original_uma_vez()
    {
        var original = """{ "mcpServers": { "github": { "command": "gh-mcp", "args": [] } }, "outro": 1 }""";
        var path = Write(Path.Combine(".cursor", "mcp.json"), original);
        var projectId = Authorize();

        var first = await Service().ConfigureAsync("cursor", projectId, Server, CancellationToken.None);
        var second = await Service().ConfigureAsync("cursor", projectId, "spock-outro", CancellationToken.None);

        Assert.Equal(IdeSetupOutcomes.Configured, first.Outcome);
        Assert.Equal(IdeSetupOutcomes.Configured, second.Outcome);
        var merged = JsonNode.Parse(File.ReadAllText(path))!;
        Assert.Equal(["github", Server, "spock-outro"], merged["mcpServers"]!.AsObject().Select(pair => pair.Key));
        Assert.Equal(1, merged["outro"]!.GetValue<int>());
        Assert.Equal(original, File.ReadAllText(path + ".spock-backup"));
        Assert.False(File.Exists(path + ".spock-tmp"));
    }

    [Fact]
    public async Task Cursor_com_o_mesmo_servidor_ja_la_nao_regrava_o_arquivo()
    {
        var path = Write(Path.Combine(".cursor", "mcp.json"), "{}");
        var projectId = Authorize();
        await Service().ConfigureAsync("cursor", projectId, Server, CancellationToken.None);
        var stamp = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, stamp);

        var again = await Service().ConfigureAsync("cursor", projectId, Server, CancellationToken.None);

        Assert.Equal(IdeSetupOutcomes.Unchanged, again.Outcome);
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public async Task Cursor_com_servidor_de_mesmo_nome_e_outro_comando_atualiza()
    {
        var path = Write(Path.Combine(".cursor", "mcp.json"), $$"""{ "mcpServers": { "{{Server}}": { "command": "velho", "args": [] } } }""");
        var projectId = Authorize();

        var result = await Service().ConfigureAsync("cursor", projectId, Server, CancellationToken.None);

        Assert.Equal(IdeSetupOutcomes.Updated, result.Outcome);
        Assert.Equal(Engine, JsonNode.Parse(File.ReadAllText(path))!["mcpServers"]![Server]!["command"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("{ isto nao e json")]
    [InlineData("""{ "mcpServers": [] }""")]
    [InlineData("[1, 2]")]
    public async Task Arquivo_que_o_Spock_nao_entende_fica_intacto(string content)
    {
        var path = Write(Path.Combine(".cursor", "mcp.json"), content);
        var projectId = Authorize();

        var result = await Service().ConfigureAsync("cursor", projectId, Server, CancellationToken.None);

        Assert.Equal(IdeSetupOutcomes.Failed, result.Outcome);
        Assert.Equal(content, File.ReadAllText(path));
        Assert.False(File.Exists(path + ".spock-backup"));
    }

    [Fact]
    public async Task Arquivo_com_comentario_e_virgula_sobrando_e_aceito_como_a_ferramenta_aceita()
    {
        var path = Write(Path.Combine(".gemini", "settings.json"), """
            {
              // tema do usuário
              "theme": "dark",
              "mcpServers": {},
            }
            """);
        var projectId = Authorize();

        var result = await Service().ConfigureAsync("gemini", projectId, Server, CancellationToken.None);

        Assert.Equal(IdeSetupOutcomes.Configured, result.Outcome);
        var merged = JsonNode.Parse(File.ReadAllText(path))!;
        Assert.Equal("dark", merged["theme"]!.GetValue<string>());
        Assert.NotNull(merged["mcpServers"]![Server]);
        Assert.True(File.Exists(path + ".spock-backup"));
    }

    [Theory]
    [InlineData("nao-existe")]
    [InlineData("")]
    public async Task Ferramenta_desconhecida_e_recusada(string ide)
    {
        var projectId = Authorize();

        var error = await Assert.ThrowsAsync<EngineException>(() => Service().ConfigureAsync(ide, projectId, Server, CancellationToken.None));

        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Empty(_calls);
    }

    [Theory]
    [InlineData("spock; calc")]
    [InlineData("Spock-Loja")]
    [InlineData("outro-nome")]
    [InlineData("spock--loja")]
    [InlineData("spock-../x")]
    public async Task Nome_de_servidor_fora_do_formato_do_Spock_e_recusado_antes_de_rodar_qualquer_coisa(string name)
    {
        _installed["claude"] = "/usr/bin/claude";
        var projectId = Authorize();

        var error = await Assert.ThrowsAsync<EngineException>(() => Service().ConfigureAsync("claude-code", projectId, name, CancellationToken.None));

        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Projeto_nao_autorizado_e_recusado()
    {
        _installed["claude"] = "/usr/bin/claude";

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            Service().ConfigureAsync("claude-code", "p-000000000000", Server, CancellationToken.None));

        Assert.Equal("PROJECT_NOT_AUTHORIZED", error.Code);
        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Cada_configuracao_deixa_um_registro_de_auditoria_sem_o_comando_nem_o_caminho()
    {
        _installed["claude"] = "/usr/bin/claude";
        var projectId = Authorize();

        await Service().ConfigureAsync("claude-code", projectId, Server, CancellationToken.None);

        var (action, detail) = Assert.Single(_audit);
        Assert.Equal(AuditActions.IdeConfigured, action);
        Assert.Equal(["ide", "projectId", "serverName", "outcome"], detail.Select(pair => pair.Key));
        Assert.Equal(projectId, detail["projectId"]!.GetValue<string>());
    }

    [Fact]
    public void O_registro_aparece_na_trilha_do_projeto_com_descricao_propria()
    {
        var record = new AuditRecord(1, DateTimeOffset.UnixEpoch, AuditActions.IdeConfigured,
            new JsonObject { ["projectId"] = "p-1", ["ide"] = "cursor", ["serverName"] = Server, ["outcome"] = "configured" });

        var entry = Assert.Single(ProjectAuditService.Describe(record, [], []));

        Assert.Equal(AuditCategories.Access, entry.Category);
        Assert.Contains(Server, entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Protocolo_anuncia_o_metodo_e_devolve_o_resultado_no_formato_do_contrato()
    {
        _installed["claude"] = "/usr/bin/claude";
        var projectId = Authorize();
        var session = new EngineSession("test", workspace: Workspace(), ideSetup: Service());

        var hello = session.Handle("""{"v":1,"kind":"request","id":"1","method":"engine.hello","params":{"protocol":[1],"hostVersion":"t"}}""").Response;
        var response = session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "2", ["method"] = ProtocolMethods.IdeConfigure,
            ["params"] = new JsonObject { ["ide"] = "claude-code", ["projectId"] = projectId, ["serverName"] = Server }
        }.ToJsonString()).Response;

        Assert.Contains("ide.configure", hello["result"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()));
        var setup = response["result"]!["setup"]!;
        Assert.Equal(["ide", "outcome", "message", "location"], setup.AsObject().Select(pair => pair.Key));
        Assert.Equal("updated", setup["outcome"]!.GetValue<string>());
        Assert.Null(setup["location"]);
    }

    [Fact]
    public void Protocolo_exige_os_tres_parametros()
    {
        var session = new EngineSession("test", workspace: Workspace(), ideSetup: Service());

        var missing = session.Handle("""{"v":1,"kind":"request","id":"1","method":"ide.configure","params":{"ide":"cursor"}}""").Response;

        Assert.NotNull(missing["error"]);
    }

    [Fact]
    public void O_metodo_nao_e_anunciado_quando_o_servico_nao_foi_montado()
    {
        var session = new EngineSession("test", ide: new IdeConnection(null));

        var hello = session.Handle("""{"v":1,"kind":"request","id":"1","method":"engine.hello","params":{"protocol":[1],"hostVersion":"t"}}""").Response;

        Assert.DoesNotContain("ide.configure", hello["result"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()));
    }
}
