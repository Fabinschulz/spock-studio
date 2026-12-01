using System.Text.Json.Nodes;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Core.Plan;
using Mariliz.Core.Policy;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O banco que a equipe declara em databases chega às IDEs por um servidor DBHub, numa chave ao lado da do Spock (vários trechos
// por arquivo), com um .toml só de variáveis de ambiente, somente leitura e com teto de linhas. Nenhuma credencial é gravada.
public sealed class DatabaseMcpTests : IDisposable
{
    private readonly TempProject _project = TempProject.Dotnet();

    public void Dispose() => _project.Dispose();

    private const string Team = "{\n  \"mcpServers\": {\n    \"outro\": { \"command\": \"outro\" }\n  }\n}\n";
    private static readonly string Declaration = HarnessNaming.Spock.Declaration;
    private static readonly string ConfigPath = HarnessNaming.Spock.DatabaseConfig;

    private Journey JourneyWith(bool launcher = true)
    {
        var installer = Journey.FakeInstaller(_project);
        return new Journey(_project, async (spec, ct) => spec.Executable == "spock"
            ? launcher ? new ProcessResult(0, "0.1.0\n", "", false, false) : new ProcessResult(-1, "", "", false, true)
            : await installer(spec, ct));
    }

    private void Declare(string databases)
    {
        var text = _project.Read(Declaration)!.Replace("\r\n", "\n").TrimEnd('\n');
        _project.Write(Declaration, text + "\n" + databases.TrimEnd('\n') + "\n");
    }

    private const string Loja = "databases:\n- id: loja\n  engine: postgres\n";
    private JsonObject Servers(string path = ".mcp.json") => JsonNode.Parse(_project.Read(path)!)!["mcpServers"]!.AsObject();

    private async Task<Journey> AppliedAsync(params string[] environments)
    {
        var journey = JourneyWith();
        await journey.ApplyAsync(await journey.PlanAsync());
        if (environments.Length > 0)
        {
            var text = _project.Read(Declaration)!.Replace("\r\n", "\n");
            _project.Write(Declaration, text.Replace("aiEnvironment: claude-code\n",
                "aiEnvironment: claude-code\naiEnvironments:\n" + string.Join("", new[] { "claude-code" }.Concat(environments).Select(e => $"- {e}\n"))));
            await journey.ApplyAsync(await journey.PlanAsync());
        }
        return journey;
    }

    [Fact]
    public async Task O_banco_declarado_entra_no_mcp_json_ao_lado_do_spock_sem_tocar_no_resto_e_o_replano_fica_limpo()
    {
        _project.Write(Catalog.PathMcpJson, Team);
        var journey = await AppliedAsync();
        Declare(Loja);

        var plan = await journey.PlanAsync();
        await journey.ApplyAsync(plan);

        Assert.All(new[] { Catalog.ConfigDatabase, Catalog.IdeDatabaseMcp },
            id => Assert.Equal(ComponentDecisions.Enable, plan.Decisions.Single(d => d.ComponentId == id).Decision));
        var servers = Servers();
        Assert.Equal(["outro", "spock", "spock-db"], servers.Select(pair => pair.Key).Order());
        Assert.Equal("outro", servers["outro"]!["command"]!.GetValue<string>());
        Assert.Equal("spock", servers["spock"]!["command"]!.GetValue<string>());
        var args = servers["spock-db"]!["args"]!.AsArray().Select(arg => arg!.GetValue<string>()).ToList();
        Assert.Contains($"@bytebase/dbhub@{DatabaseMcp.Version}", args);
        Assert.Contains($"--config={ConfigPath}", args);
        Assert.Equal(OperatingSystem.IsWindows() ? "cmd" : "npx", servers["spock-db"]!["command"]!.GetValue<string>());

        var lockFile = ManagedLockFile.Read(new LocalProjectFiles(_project.Root))!;
        Assert.Equal(["mcpServers.spock", "mcpServers.spock-db"],
            lockFile.ManagedFiles.Where(file => file.Path == Catalog.PathMcpJson).Select(file => file.Region!).Order());
        Assert.Contains(lockFile.ManagedFiles, file => file.Path == ConfigPath && file.Component == Catalog.ConfigDatabase);

        var again = await journey.PlanAsync();
        Assert.All(again.Changes, change => Assert.Equal(ChangeAction.Preserve, change.Action));
    }

    [Fact]
    public async Task O_toml_so_tem_variaveis_de_ambiente_somente_leitura_e_teto_de_linhas()
    {
        var journey = await AppliedAsync();
        Declare("databases:\n- id: loja\n  engine: postgres\n  maxRows: 200\n- id: estoque-api\n  engine: sqlserver\n  ssl: true\n- id: local\n  engine: sqlite\n  path: db/dev.sqlite\n");

        await journey.ApplyAsync(await journey.PlanAsync());

        var toml = _project.Read(ConfigPath)!.Replace("\r\n", "\n");
        Assert.Contains("host = \"${LOJA_DB_HOST}\"", toml);
        Assert.Contains("password = \"${LOJA_DB_PASSWORD}\"", toml);
        Assert.Contains("host = \"${ESTOQUE_API_DB_HOST}\"", toml);
        Assert.Contains("port = 1433", toml);
        Assert.Contains("sslmode = \"require\"", toml);
        Assert.Contains("sslmode = \"disable\"", toml);
        Assert.Contains("type = \"sqlite\"\ndatabase = \"db/dev.sqlite\"", toml);
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(toml, "readonly = true").Count);
        Assert.Contains("max_rows = 200", toml);
        Assert.Contains("max_rows = 500", toml);
        // Nenhum valor de credencial: só referências.
        Assert.DoesNotContain(System.Text.RegularExpressions.Regex.Matches(toml, @"(host|user|password|database) = ""([^""]*)""").Select(match => match.Groups[2].Value)
            .Where(value => !value.StartsWith("${", StringComparison.Ordinal) && value != "db/dev.sqlite"), value => true);
    }

    [Fact]
    public async Task Tirar_a_declaracao_tira_so_o_trecho_do_banco_e_o_arquivo_gerenciado()
    {
        _project.Write(Catalog.PathMcpJson, Team);
        var journey = await AppliedAsync();
        Declare(Loja);
        await journey.ApplyAsync(await journey.PlanAsync());
        var declaration = _project.Read(Declaration)!.Replace("\r\n", "\n");
        _project.Write(Declaration, declaration.Replace(Loja, ""));

        var plan = await journey.PlanAsync();
        await journey.ApplyAsync(plan);

        Assert.Equal(["outro", "spock"], Servers().Select(pair => pair.Key).Order());
        Assert.False(_project.Exists(ConfigPath));
        Assert.Contains(plan.Changes, change => change.Path == ConfigPath && change.Action == ChangeAction.Remove);
        var lockFile = ManagedLockFile.Read(new LocalProjectFiles(_project.Root))!;
        Assert.DoesNotContain(lockFile.ManagedFiles, file => file.Region == "mcpServers.spock-db");
        Assert.All((await journey.PlanAsync()).Changes, change => Assert.Equal(ChangeAction.Preserve, change.Action));
    }

    [Fact]
    public async Task Mudar_a_declaracao_atualiza_o_trecho_do_banco_e_o_do_spock_continua_como_estava()
    {
        var journey = await AppliedAsync();
        Declare(Loja);
        await journey.ApplyAsync(await journey.PlanAsync());
        var spockBefore = Servers()["spock"]!.ToJsonString();
        var declaration = _project.Read(Declaration)!.Replace("\r\n", "\n");
        _project.Write(Declaration, declaration.Replace("engine: postgres\n", "engine: postgres\n  port: 5433\n"));

        var plan = await journey.PlanAsync();

        Assert.Contains(plan.Changes, change => change.Path == ConfigPath && change.Action == ChangeAction.Update);
        Assert.DoesNotContain(plan.Changes, change => change.Path == Catalog.PathMcpJson && change.Action is ChangeAction.Update or ChangeAction.Conflict);
        await journey.ApplyAsync(plan);
        Assert.Contains("port = 5433", _project.Read(ConfigPath));
        Assert.Equal(spockBefore, Servers()["spock"]!.ToJsonString());
    }

    [Fact]
    public async Task Editar_a_chave_do_banco_a_mao_vira_conflito_e_nada_e_sobrescrito()
    {
        var journey = await AppliedAsync();
        Declare(Loja);
        await journey.ApplyAsync(await journey.PlanAsync());
        var root = JsonNode.Parse(_project.Read(Catalog.PathMcpJson)!)!.AsObject();
        root["mcpServers"]!["spock-db"]!["command"] = "outra-coisa";
        _project.Write(Catalog.PathMcpJson, root.ToJsonString());

        var plan = await journey.PlanAsync();

        var change = plan.Changes.Single(c => c.Path == Catalog.PathMcpJson);
        Assert.Equal(ChangeAction.Conflict, change.Action);
        Assert.Contains("editado", change.ConflictReason);
    }

    [Theory]
    [InlineData("  password: segredo123\n", "password")]
    [InlineData("  host: db.interno\n", "host")]
    [InlineData("  connectionString: Server=x;Password=y\n", "connectionString")]
    [InlineData("  user: sa\n", "user")]
    public async Task Credencial_ou_endereco_no_spock_yaml_e_recusada_e_o_plano_nao_grava_nada(string field, string name)
    {
        var journey = await AppliedAsync();
        Declare(Loja + field);

        var plan = await journey.PlanAsync();

        Assert.Contains(plan.Limitations, limitation => limitation.Code == LimitationCodes.InvalidDeclaredConfig && limitation.Message.Contains($"'{name}'"));
        Assert.DoesNotContain(plan.Limitations.Select(limitation => limitation.Message), reason => reason.Contains("segredo123") || reason.Contains("db.interno"));
        Assert.False(_project.Exists(ConfigPath));
    }

    [Theory]
    [InlineData("- id: Loja\n  engine: postgres\n", "id do banco")]
    [InlineData("- id: loja\n  engine: oracle\n", "engine")]
    [InlineData("- id: loja\n  engine: postgres\n- id: loja\n  engine: mysql\n", "mais de uma vez")]
    [InlineData("- id: loja\n  engine: sqlite\n  path: ../fora.db\n", "relativo")]
    [InlineData("- id: loja\n  engine: sqlite\n", "precisa de 'path'")]
    [InlineData("- id: loja\n  engine: postgres\n  path: x.db\n", "não usa 'path'")]
    [InlineData("- id: loja\n  engine: postgres\n  maxRows: 5000\n", "maxRows")]
    public void Declaracao_invalida_diz_o_que_corrigir(string databases, string expected)
    {
        _project.Write(Declaration, "schema: 1\nproject:\n  name: x\nimplementationModel: mariliz\naiEnvironment: claude-code\ndatabases:\n" + databases);

        var (config, error) = DeclaredConfig.TryRead(new LocalProjectFiles(_project.Root));

        Assert.Null(config);
        Assert.Contains(expected, error);
    }

    [Fact]
    public async Task Sem_o_lancador_o_banco_ainda_entra_porque_nao_depende_dele()
    {
        var journey = JourneyWith(launcher: false);
        await journey.ApplyAsync(await journey.PlanAsync());
        Declare(Loja);

        var plan = await journey.PlanAsync();
        await journey.ApplyAsync(plan);

        Assert.Equal(["spock-db"], Servers().Select(pair => pair.Key));
        Assert.Contains(plan.Limitations, limitation => limitation.Code == LimitationCodes.LauncherMissing);
    }

    [Fact]
    public async Task O_plano_avisa_as_variaveis_a_definir_e_que_o_dbhub_e_externo()
    {
        var journey = await AppliedAsync();
        Declare(Loja);

        var plan = await journey.PlanAsync();

        Assert.Contains(plan.Observations, observation => observation.Text.Contains("LOJA_DB_HOST, LOJA_DB_NAME, LOJA_DB_USER, LOJA_DB_PASSWORD"));
        Assert.Contains(plan.Risks, risk => risk.Contains("DBHub") && risk.Contains("só com permissão de leitura"));
    }

    [Fact]
    public async Task Codex_e_cursor_ganham_a_chave_do_banco_no_arquivo_deles_e_perdem_ao_sair()
    {
        _project.Write(Catalog.PathCursorMcp, Team);
        _project.Write(Catalog.PathCodexConfig, "model = \"gpt-5\"\n");
        var journey = await AppliedAsync("codex", "cursor");
        Declare(Loja);

        await journey.ApplyAsync(await journey.PlanAsync());

        Assert.Equal(["outro", "spock", "spock-db"], Servers(Catalog.PathCursorMcp).Select(pair => pair.Key).Order());
        Assert.Contains("${workspaceFolder}/" + ConfigPath, Servers(Catalog.PathCursorMcp)["spock-db"]!["args"]!.ToJsonString());
        var codex = _project.Read(Catalog.PathCodexConfig)!.Replace("\r\n", "\n");
        Assert.StartsWith("model = \"gpt-5\"\n", codex);
        Assert.Contains("[mcp_servers.spock]", codex);
        Assert.Contains("[mcp_servers.spock-db]", codex);
        Assert.Contains($"--config={ConfigPath}", codex);

        // Sai o Cursor da lista: sai o trecho do banco dele junto com os outros do Spock.
        var declaration = _project.Read(Declaration)!.Replace("\r\n", "\n");
        _project.Write(Declaration, declaration.Replace("- cursor\n", ""));
        await journey.ApplyAsync(await journey.PlanAsync());
        Assert.Equal(["outro"], Servers(Catalog.PathCursorMcp).Select(pair => pair.Key).Order());
        Assert.Contains("[mcp_servers.spock-db]", _project.Read(Catalog.PathCodexConfig));
    }

    [Fact]
    public void O_comando_e_do_sistema_que_planejou()
    {
        var windows = DatabaseMcp.ClaudeServer(".spock/dbhub.toml", windows: true);
        var other = DatabaseMcp.ClaudeServer(".spock/dbhub.toml", windows: false);

        Assert.Contains("\"command\":\"cmd\"", windows);
        Assert.Contains("\"/c\",\"npx\"", windows);
        Assert.Contains("\"command\":\"npx\"", other);
        Assert.DoesNotContain("cmd", other);
        Assert.StartsWith("[mcp_servers.spock-db]\ncommand = \"cmd\"", DatabaseMcp.CodexServer(".spock/dbhub.toml", windows: true));
    }
}
