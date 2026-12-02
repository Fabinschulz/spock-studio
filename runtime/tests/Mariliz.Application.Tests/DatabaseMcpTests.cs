using System.Text.Json.Nodes;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Core.Plan;
using Mariliz.Core.Policy;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O banco que a equipe declara em databases chega às IDEs por uma chave `spock-db` ao lado da do Spock (vários trechos por arquivo).
// A chave só chama `spock db`: nenhum endereço, usuário, senha ou arquivo do DBHub vai para o projeto.
public sealed class DatabaseMcpTests : IDisposable
{
    private readonly TempProject _project = TempProject.Dotnet();

    public void Dispose() => _project.Dispose();

    private const string Team = "{\n  \"mcpServers\": {\n    \"outro\": { \"command\": \"outro\" }\n  }\n}\n";
    private static readonly string Declaration = HarnessNaming.Spock.Declaration;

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

        Assert.Equal(ComponentDecisions.Enable, plan.Decisions.Single(d => d.ComponentId == Catalog.IdeDatabaseMcp).Decision);
        var servers = Servers();
        Assert.Equal(["outro", "spock", "spock-db"], servers.Select(pair => pair.Key).Order());
        Assert.Equal("outro", servers["outro"]!["command"]!.GetValue<string>());
        Assert.Equal("spock", servers["spock"]!["command"]!.GetValue<string>());
        Assert.Equal("spock", servers["spock-db"]!["command"]!.GetValue<string>());
        Assert.Equal(["db", "--project-dir", "."], servers["spock-db"]!["args"]!.AsArray().Select(arg => arg!.GetValue<string>()));

        var lockFile = ManagedLockFile.Read(new LocalProjectFiles(_project.Root))!;
        Assert.Equal(["mcpServers.spock", "mcpServers.spock-db"],
            lockFile.ManagedFiles.Where(file => file.Path == Catalog.PathMcpJson).Select(file => file.Region!).Order());

        var again = await journey.PlanAsync();
        Assert.All(again.Changes, change => Assert.Equal(ChangeAction.Preserve, change.Action));
    }

    // O que o projeto versiona é o mesmo para todo mundo: nenhuma credencial, nenhum endereço, nada específico do sistema.
    [Fact]
    public async Task O_projeto_recebe_o_toml_com_referencias_e_nenhuma_credencial_nem_endereco()
    {
        var journey = await AppliedAsync("codex", "cursor");
        Declare("databases:\n- id: loja\n  engine: postgres\n  maxRows: 200\n- id: estoque-api\n  engine: sqlserver\n  ssl: true\n- id: local\n  engine: sqlite\n  path: db/dev.sqlite\n");

        var plan = await journey.PlanAsync();
        await journey.ApplyAsync(plan);

        Assert.Equal(ComponentDecisions.Enable, plan.Decisions.Single(d => d.ComponentId == Catalog.ConfigDatabase).Decision);
        var toml = _project.Read(HarnessNaming.Spock.DatabaseConfig)!.Replace("\r\n", "\n");
        Assert.Contains("host = \"${LOJA_DB_HOST}\"", toml);
        Assert.Contains("password = \"${LOJA_DB_PASSWORD}\"", toml);
        Assert.Contains("host = \"${ESTOQUE_API_DB_HOST}\"", toml);
        Assert.Contains("port = 1433", toml);
        Assert.Contains("sslmode = \"require\"", toml);
        Assert.Contains("type = \"sqlite\"\ndatabase = \"../db/dev.sqlite\"", toml);
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(toml, "readonly = true").Count);
        Assert.Contains("max_rows = 200", toml);
        Assert.Contains("max_rows = 500", toml);
        // Só referências: nenhum valor de host, banco, usuário ou senha.
        var values = System.Text.RegularExpressions.Regex.Matches(toml, @"(host|user|password|database) = ""([^""]*)""").Select(match => match.Groups[2].Value);
        Assert.All(values, value => Assert.True(value.StartsWith("${", StringComparison.Ordinal) || value == "../db/dev.sqlite", value));
        var written = string.Join("\n", new[] { Catalog.PathMcpJson, Catalog.PathCursorMcp, Catalog.PathCodexConfig, Declaration }.Select(path => _project.Read(path)));
        Assert.DoesNotContain("password", written, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cmd", Servers()["spock-db"]!.ToJsonString());
        Assert.All((await journey.PlanAsync()).Changes, change => Assert.Equal(ChangeAction.Preserve, change.Action));
    }

    [Fact]
    public async Task Tirar_a_declaracao_tira_o_trecho_do_banco_e_o_arquivo_gerenciado()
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
        Assert.False(_project.Exists(HarnessNaming.Spock.DatabaseConfig));
        Assert.Contains(plan.Changes, change => change.Path == HarnessNaming.Spock.DatabaseConfig && change.Action == ChangeAction.Remove);
        var lockFile = ManagedLockFile.Read(new LocalProjectFiles(_project.Root))!;
        Assert.DoesNotContain(lockFile.ManagedFiles, file => file.Region == "mcpServers.spock-db");
        Assert.All((await journey.PlanAsync()).Changes, change => Assert.Equal(ChangeAction.Preserve, change.Action));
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
    public async Task Credencial_ou_endereco_no_spock_yaml_e_recusada_e_manda_para_a_tela(string field, string name)
    {
        var journey = await AppliedAsync();
        Declare(Loja + field);

        var plan = await journey.PlanAsync();

        var limitation = Assert.Single(plan.Limitations, item => item.Code == LimitationCodes.InvalidDeclaredConfig && item.Message.Contains($"'{name}'"));
        Assert.Contains("tela do Spock", limitation.Message);
        Assert.DoesNotContain(plan.Limitations.Select(item => item.Message), message => message.Contains("segredo123") || message.Contains("db.interno"));
        Assert.DoesNotContain(plan.Changes, change => change.Path == Catalog.PathMcpJson && change.Action is ChangeAction.Update or ChangeAction.Create);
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

    // A chave chama o comando spock: sem o lançador nesta máquina ela não é gravada, mas nada que a equipe versionou é apagado.
    [Fact]
    public async Task Sem_o_lancador_so_a_chave_do_banco_deixa_de_ser_gravada_e_o_plano_diz_por_que()
    {
        var journey = JourneyWith(launcher: false);
        await journey.ApplyAsync(await journey.PlanAsync());
        Declare(Loja);

        var plan = await journey.PlanAsync();

        Assert.Contains(plan.Limitations, limitation => limitation.Code == LimitationCodes.LauncherMissing);
        Assert.DoesNotContain(plan.Changes, change => change.Path == Catalog.PathMcpJson);
        // O arquivo do DBHub não depende do lançador: entra mesmo assim.
        Assert.Contains(plan.Changes, change => change.Path == HarnessNaming.Spock.DatabaseConfig && change.Action == ChangeAction.Create);
    }

    [Fact]
    public async Task O_plano_diz_que_cada_pessoa_informa_as_credenciais_na_tela_e_que_o_dbhub_e_externo()
    {
        var journey = await AppliedAsync();
        Declare(Loja);

        var plan = await journey.PlanAsync();

        Assert.Contains(plan.Observations, observation => observation.Text.Contains("'loja'") && observation.Text.Contains("cofre do sistema"));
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
        Assert.Contains("${workspaceFolder}", Servers(Catalog.PathCursorMcp)["spock-db"]!["args"]!.ToJsonString());
        var codex = _project.Read(Catalog.PathCodexConfig)!.Replace("\r\n", "\n");
        Assert.StartsWith("model = \"gpt-5\"\n", codex);
        Assert.Contains("[mcp_servers.spock]", codex);
        Assert.Contains("[mcp_servers.spock-db]\ncommand = \"spock\"\nargs = [\"db\", \"--project-dir\", \".\"]", codex);

        // Sai o Cursor da lista: sai o trecho do banco dele junto com os outros do Spock.
        var declaration = _project.Read(Declaration)!.Replace("\r\n", "\n");
        _project.Write(Declaration, declaration.Replace("- cursor\n", ""));
        await journey.ApplyAsync(await journey.PlanAsync());
        Assert.Equal(["outro"], Servers(Catalog.PathCursorMcp).Select(pair => pair.Key).Order());
        Assert.Contains("[mcp_servers.spock-db]", _project.Read(Catalog.PathCodexConfig));
    }

    [Fact]
    public void O_comando_do_dbhub_e_do_sistema_em_que_roda_e_o_do_projeto_e_o_mesmo_em_todos()
    {
        var windows = DatabaseMcp.DbHubCommand("x.toml", windows: true);
        var other = DatabaseMcp.DbHubCommand("x.toml", windows: false);

        Assert.Equal("cmd", windows.Command);
        Assert.Equal(["/c", "npx", "-y", $"@bytebase/dbhub@{DatabaseMcp.Version}", "--config=x.toml"], windows.Args);
        Assert.Equal("npx", other.Command);
        Assert.Equal(["-y", $"@bytebase/dbhub@{DatabaseMcp.Version}", "--config=x.toml"], other.Args);
        Assert.Equal("spock", JsonNode.Parse(DatabaseMcp.ClaudeServer())!["command"]!.GetValue<string>());
    }
}
