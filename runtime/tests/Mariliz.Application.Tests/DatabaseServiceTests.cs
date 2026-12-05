using System.Text.Json.Nodes;
using Mariliz.Application.Databases;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Application.Integrations;
using Mariliz.Application.Protocol;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Databases;
using Microsoft.Data.Sqlite;

namespace Mariliz.Application.Tests;

// A senha digitada na tela vai para o cofre do sistema; o endereço, o banco e o usuário, para a pasta de dados. Nada vai para o projeto,
// e nenhuma resposta do protocolo devolve a senha. A declaração do banco (sem credencial) entra no spock.yaml pelo plano.
public sealed class DatabaseServiceTests : IDisposable
{
    private const string Stable = "spk-01M7GTEK00ABCDEFGHJKMNPQRS";
    private const string Password = "Zx9-senha-secreta-do-banco";
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryVault _vault = new();
    private readonly FakeClock _clock = new();
    private readonly string _projectId;

    public DatabaseServiceTests()
    {
        _project.Write(HarnessNaming.Spock.Declaration,
            $"schema: 1\nproject:\n  id: {Stable}\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\n");
        _projectId = Workspace().Authorize(_project.Root).Project!.ProjectId;
    }

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private DatabaseConnectionService Service(Func<string, int, CancellationToken, Task<bool>>? reachable = null, Mariliz.Application.Ports.IProcessRunner? runner = null,
        IDatabaseSqlReader? sqlReader = null) =>
        new(Workspace(), new TestFilesFactory(), new FileDatabaseConnectionStore(_project.DataDir), _vault, _clock, reachable, runner,
            sqlReader ?? new DatabaseSqlReader());

    private static DatabaseInput Input(string id = "loja", string engine = "postgres", string password = Password) =>
        new(id, engine, false, null, null, "localhost", null, "vendas", "svc_reader", password);

    [Fact]
    public void Salvar_manda_a_senha_para_o_cofre_e_o_resto_para_a_pasta_de_dados()
    {
        var saved = Service().Save(_projectId, Input());

        Assert.Equal(Password, _vault.Secrets[DatabaseSecrets.KeyOf(Stable, "loja")]);
        var view = Assert.Single(saved.Overview.Databases);
        Assert.Equal(("loja", true, true, false), (view.Id, view.PasswordStored, view.Configured, view.Declared));
        Assert.Equal("svc_reader", view.Local!.User);
        Assert.False(saved.DeclarationInSync);
        Assert.Equal(Stable, saved.Overview.StableId);
    }

    // A senha só existe no cofre: nenhum arquivo do projeto nem da pasta de dados a contém, e nenhuma resposta a devolve.
    [Fact]
    public void A_senha_nao_esta_em_arquivo_nenhum_nem_na_resposta()
    {
        var saved = Service().Save(_projectId, Input());

        var everything = string.Join("\n", Directory.EnumerateFiles(_project.Root, "*", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(_project.DataDir, "*", SearchOption.AllDirectories)).Select(File.ReadAllText));
        Assert.DoesNotContain(Password, everything);
        Assert.DoesNotContain(Password, IntegrationJson.Node(saved)!.ToJsonString());
        Assert.DoesNotContain(Password, IntegrationJson.Node(Service().Overview(_projectId))!.ToJsonString());
    }

    [Fact]
    public void Sem_cofre_nada_e_salvo()
    {
        _vault.Available = false;

        var error = Assert.Throws<Mariliz.Application.Execution.EngineException>(() => Service().Save(_projectId, Input()));

        Assert.Equal("DATABASE_VAULT_UNAVAILABLE", error.Code);
        Assert.Empty(new FileDatabaseConnectionStore(_project.DataDir).Read(Stable));
    }

    [Fact]
    public void Projeto_sem_id_no_spock_yaml_pede_o_plano_primeiro()
    {
        _project.Write(HarnessNaming.Spock.Declaration, "schema: 1\nproject:\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\n");
        var id = Workspace().Authorize(_project.Root).Project!.ProjectId;

        var error = Assert.Throws<Mariliz.Application.Execution.EngineException>(() => Service().Save(id, Input()));

        Assert.Equal("DATABASE_PROJECT_WITHOUT_ID", error.Code);
    }

    [Theory]
    [InlineData("loja", "postgres", "localhost/x", "endereço")]
    [InlineData("Loja", "postgres", "localhost", "id do banco")]
    [InlineData("loja", "oracle", "localhost", "engine")]
    [InlineData("loja", "postgres", "localhost", "senha")]
    public void Entrada_invalida_e_recusada_com_a_correcao_e_sem_guardar_nada(string id, string engine, string host, string expected)
    {
        var input = Input(id, engine, password: expected == "senha" ? "" : Password) with { Host = host };

        var error = Assert.Throws<Mariliz.Application.Execution.EngineException>(() => Service().Save(_projectId, input));

        Assert.Equal("DATABASE_INVALID", error.Code);
        Assert.Contains(expected, error.Message);
        Assert.Empty(_vault.Secrets);
    }

    [Fact]
    public void O_banco_declarado_aparece_configurado_so_com_endereco_e_senha_nesta_maquina()
    {
        _project.Write(HarnessNaming.Spock.Declaration,
            $"schema: 1\nproject:\n  id: {Stable}\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\ndatabases:\n- id: loja\n  engine: postgres\n- id: local\n  engine: sqlite\n  path: db/dev.sqlite\n");

        _project.Write("db/dev.sqlite", "");
        var before = Service().Overview(_projectId).Databases;
        Service().Save(_projectId, Input());
        var after = Service().Overview(_projectId).Databases;

        Assert.False(before.Single(view => view.Id == "loja").Configured);
        Assert.True(before.Single(view => view.Id == "local").Configured);
        Assert.True(after.Single(view => view.Id == "loja").Configured);
        Assert.True(after.Single(view => view.Id == "loja").Declared);
        Assert.True(Service().Save(_projectId, Input()).DeclarationInSync);
    }

    [Fact]
    public void Tirar_apaga_o_endereco_e_a_senha_desta_maquina()
    {
        Service().Save(_projectId, Input());

        var overview = Service().Remove(_projectId, "loja");

        Assert.Empty(overview.Databases);
        Assert.Empty(_vault.Secrets);
        Assert.Empty(new FileDatabaseConnectionStore(_project.DataDir).Read(Stable));
        Assert.Equal("DATABASE_NOT_FOUND", Assert.Throws<Mariliz.Application.Execution.EngineException>(() => Service().Remove(_projectId, "loja")).Code);
    }

    [Fact]
    public async Task A_conferencia_so_diz_se_o_endereco_responde_e_avisa_que_a_senha_nao_foi_testada()
    {
        Service().Save(_projectId, Input() with { Port = 5440 });
        (string Host, int Port)? asked = null;

        var up = await Service((host, port, _) =>
        {
            asked = (host, port);
            return Task.FromResult(true);
        }).CheckAsync(_projectId, "loja", CancellationToken.None);
        var down = await Service((_, _, _) => Task.FromResult(false)).CheckAsync(_projectId, "loja", CancellationToken.None);

        Assert.Equal(("localhost", 5440), asked);
        Assert.True(up.Reachable);
        Assert.Contains("senha só é conferida quando a IDE conecta", up.Message);
        Assert.False(down.Reachable);
        Assert.DoesNotContain(Password, up.Message + down.Message);
    }

    private static DatabaseInput Sqlite(string path, string id = "local") => new(id, "sqlite", false, path, null, "", null, "", "", "");

    // O SQLite é um arquivo: não passa pelo cofre, e o que fica na pasta de dados é só o caminho relativo ao projeto.
    [Fact]
    public void Salvar_sqlite_guarda_so_o_caminho_sem_cofre_e_avisa_que_o_arquivo_nao_existe()
    {
        var saved = Service().Save(_projectId, Sqlite("db/dev.sqlite"));

        Assert.Empty(_vault.Secrets);
        var view = Assert.Single(saved.Overview.Databases);
        Assert.Equal(("local", "sqlite", "db/dev.sqlite", true, false, false), (view.Id, view.Engine, view.Path, view.SavedHere, view.FileExists, view.Configured));
        Assert.Null(view.Local);
        Assert.False(view.PasswordStored);
        Assert.False(saved.DeclarationInSync);
        Assert.Contains("ainda não existe", Assert.Single(saved.Warnings!));
        var stored = Assert.Single(new FileDatabaseConnectionStore(_project.DataDir).Read(Stable));
        Assert.Equal(("sqlite", "", "db/dev.sqlite"), (stored.Engine, stored.Host, stored.Path));
    }

    [Fact]
    public void Com_o_arquivo_no_lugar_nao_ha_aviso_e_o_banco_so_fica_pronto_depois_de_declarado()
    {
        _project.Write("db/dev.sqlite", "");

        var saved = Service().Save(_projectId, Sqlite("db/dev.sqlite"));

        Assert.Empty(saved.Warnings!);
        Assert.Equal((true, false), (saved.Overview.Databases.Single().FileExists, saved.Overview.Databases.Single().Configured));

        _project.Write(HarnessNaming.Spock.Declaration,
            $"schema: 1\nproject:\n  id: {Stable}\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\ndatabases:\n- id: local\n  engine: sqlite\n  path: db/dev.sqlite\n");
        var declared = Service().Save(_projectId, Sqlite("db/dev.sqlite"));
        Assert.True(declared.DeclarationInSync);
        Assert.True(declared.Overview.Databases.Single().Configured);
    }

    [Fact]
    public void O_caminho_absoluto_dentro_do_projeto_vira_relativo_e_o_de_fora_e_recusado()
    {
        var inside = Service().Save(_projectId, Sqlite(Path.Combine(_project.Root, "dados", "dev.sqlite")));
        Assert.Equal("dados/dev.sqlite", inside.Overview.Databases.Single().Path);

        var windows = Service().Save(_projectId, Sqlite("db\\outro.db", id: "outro"));
        Assert.Equal("db/outro.db", windows.Overview.Databases.Single(view => view.Id == "outro").Path);

        foreach (var outside in new[] { Path.Combine(Path.GetTempPath(), "fora.sqlite"), "../fora.sqlite", "db/../../fora.sqlite" })
        {
            var error = Assert.Throws<Mariliz.Application.Execution.EngineException>(() => Service().Save(_projectId, Sqlite(outside, id: "fora")));
            Assert.Equal("DATABASE_INVALID", error.Code);
        }
        Assert.DoesNotContain(new FileDatabaseConnectionStore(_project.DataDir).Read(Stable), item => item.Id == "fora");
    }

    [Theory]
    [InlineData("", "arquivo do SQLite")]
    [InlineData("db/dev.txt", ".sqlite")]
    [InlineData("db/de\"v.sqlite", "só aceita")]
    [InlineData("C:\u0000\u001b[31m.sqlite", "não é válido")]
    public void Sqlite_com_caminho_invalido_diz_o_que_corrigir(string path, string expected)
    {
        var error = Assert.Throws<Mariliz.Application.Execution.EngineException>(() => Service().Save(_projectId, Sqlite(path)));

        Assert.Equal("DATABASE_INVALID", error.Code);
        Assert.Contains(expected, error.Message);
        Assert.Empty(new FileDatabaseConnectionStore(_project.DataDir).Read(Stable));
    }

    [Fact]
    public void Sqlite_nao_aceita_endereco_porta_usuario_nem_senha_descartados_em_silencio()
    {
        foreach (var input in new[] { Sqlite("db/dev.sqlite") with { Password = Password }, Sqlite("db/dev.sqlite") with { Host = "localhost" },
                     Sqlite("db/dev.sqlite") with { User = "x" }, Sqlite("db/dev.sqlite") with { Port = 5432 } })
        {
            var error = Assert.Throws<Mariliz.Application.Execution.EngineException>(() => Service().Save(_projectId, input));
            Assert.Contains("SQLite é um arquivo", error.Message);
        }
        Assert.Empty(_vault.Secrets);
        Assert.Empty(new FileDatabaseConnectionStore(_project.DataDir).Read(Stable));
    }

    [Fact]
    public async Task Conferir_e_tirar_um_sqlite_olham_o_arquivo_e_nunca_o_cofre()
    {
        Service().Save(_projectId, Input());
        Service().Save(_projectId, Sqlite("db/dev.sqlite"));

        var absent = await Service().CheckAsync(_projectId, "local", CancellationToken.None);
        _project.Write("db/dev.sqlite", "");
        var present = await Service().CheckAsync(_projectId, "local", CancellationToken.None);
        var overview = Service().Remove(_projectId, "local");

        Assert.False(absent.Reachable);
        Assert.True(present.Reachable);
        Assert.Contains("só conferiu o arquivo", present.Message);
        Assert.Equal(["loja"], overview.Databases.Select(view => view.Id));
        Assert.Equal(Password, _vault.Secrets[DatabaseSecrets.KeyOf(Stable, "loja")]);
    }

    // Um banco que era de rede e passou a ser um arquivo não deixa a senha antiga no cofre.
    [Fact]
    public void Trocar_um_banco_de_rede_por_sqlite_apaga_a_senha_antiga_do_cofre()
    {
        Service().Save(_projectId, Input(id: "local"));
        Assert.Single(_vault.Secrets);

        Service().Save(_projectId, Sqlite("db/dev.sqlite"));

        Assert.Empty(_vault.Secrets);
    }

    [Fact]
    public void O_protocolo_aceita_o_sqlite_e_devolve_o_aviso()
    {
        var session = new EngineSession("test", workspace: Workspace(), databases: Service());

        var saved = session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = "database.save",
            ["params"] = new JsonObject { ["projectId"] = _projectId, ["id"] = "local", ["engine"] = "sqlite", ["path"] = "db/dev.sqlite" }
        }.ToJsonString()).Response.ToJsonString();

        Assert.Contains("\"path\":\"db/dev.sqlite\"", saved);
        Assert.Contains("\"fileExists\":false", saved);
        Assert.Contains("\"warnings\":[\"", saved);
    }

    // O sqlite configurado na tela entra no plano como o resto: só id, engine e caminho.
    [Fact]
    public async Task O_sqlite_salvo_na_tela_entra_no_proximo_plano_com_o_caminho_e_sem_mais_nada()
    {
        var installer = Journey.FakeInstaller(_project);
        var store = new FileDatabaseConnectionStore(_project.DataDir);
        var journey = new Journey(_project, async (spec, ct) => spec.Executable == "spock"
            ? new Mariliz.Application.Ports.ProcessResult(0, "0.1.0\n", "", false, false)
            : await installer(spec, ct),
            pendingDatabases: _ => DatabaseConnectionService.PendingDeclarations(store.Read(Stable)));
        await journey.ApplyAsync(await journey.PlanAsync());
        _project.Write("db/dev.sqlite", "");
        new DatabaseConnectionService(Workspace(), new TestFilesFactory(), store, _vault, _clock).Save(journey.ProjectId, Sqlite("db/dev.sqlite"));

        await journey.ApplyAsync(await journey.PlanAsync());

        var declaration = _project.Read(HarnessNaming.Spock.Declaration)!.Replace("\r\n", "\n");
        Assert.Contains("databases:\n- id: local\n  engine: sqlite\n  path: db/dev.sqlite\n", declaration);
        Assert.Contains("database = \"../db/dev.sqlite\"", _project.Read(HarnessNaming.Spock.DatabaseConfig));
        Assert.All((await journey.PlanAsync()).Changes, change => Assert.Equal(Mariliz.Core.Plan.ChangeAction.Preserve, change.Action));
    }

    [Fact]
    public void Projeto_nao_autorizado_e_recusado()
    {
        var error = Assert.Throws<Mariliz.Application.Execution.EngineException>(() => Service().Overview("p-000000000000"));

        Assert.Equal("PROJECT_NOT_AUTHORIZED", error.Code);
    }

    [Fact]
    public void O_protocolo_aceita_a_senha_e_nunca_a_devolve()
    {
        var session = new EngineSession("test", workspace: Workspace(), databases: Service());

        string Call(string method, JsonObject parameters) => session.Handle(new JsonObject
            { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response.ToJsonString();

        var saved = Call("database.save", new JsonObject
        {
            ["projectId"] = _projectId, ["id"] = "loja", ["engine"] = "postgres", ["host"] = "localhost", ["database"] = "vendas", ["user"] = "svc_reader",
            ["password"] = Password
        });
        var listed = Call("database.list", new JsonObject { ["projectId"] = _projectId });

        Assert.Contains("\"passwordStored\":true", saved);
        Assert.Contains("\"declarationInSync\":false", saved);
        Assert.DoesNotContain(Password, saved + listed);
        Assert.Equal(Password, _vault.Secrets[DatabaseSecrets.KeyOf(Stable, "loja")]);
    }

    [Fact]
    public async Task A_leitura_da_tela_traz_o_estado_do_node_so_quando_ha_bancos()
    {
        var node = new NodeFake("v20.11.1\n");

        var empty = await Service(runner: node).ReadAsync(_projectId, CancellationToken.None);
        Assert.Null(empty.Node);
        Assert.Empty(node.Calls);

        Service().Save(_projectId, Input());
        var withDatabase = await Service(runner: node).ReadAsync(_projectId, CancellationToken.None);
        Assert.Equal((NodeState.TooOld, "20.11.1", "22.5.0"), (withDatabase.Node!.State, withDatabase.Node.Version, withDatabase.Node.Required));
        Assert.Single(node.Calls);
        Assert.Null((await Service().ReadAsync(_projectId, CancellationToken.None)).Node);
    }

    [Fact]
    public void O_protocolo_devolve_o_node_na_listagem_sem_a_senha()
    {
        var session = new EngineSession("test", workspace: Workspace(), databases: Service(runner: new NodeFake("v24.1.0\n")));
        Service().Save(_projectId, Input());

        var listed = session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = "database.list", ["params"] = new JsonObject { ["projectId"] = _projectId }
        }.ToJsonString()).Response.ToJsonString();

        Assert.Contains("\"node\":{\"state\":\"ok\",\"version\":\"24.1.0\",\"required\":\"22.5.0\",\"message\":\"Node 24.1.0, ok\"}", listed);
        Assert.DoesNotContain(Password, listed);
    }

    // A declaração do projeto entra pelo plano, com o diff: nenhuma credencial, só o que a equipe versiona.
    [Fact]
    public async Task O_plano_grava_a_declaracao_dos_bancos_sem_credencial_e_depois_nao_tem_o_que_mudar()
    {
        var installer = Journey.FakeInstaller(_project);
        var journey = new Journey(_project, async (spec, ct) => spec.Executable == "spock"
            ? new Mariliz.Application.Ports.ProcessResult(0, "0.1.0\n", "", false, false)
            : await installer(spec, ct));
        await journey.ApplyAsync(await journey.PlanAsync());
        var databases = new[] { new DatabaseDeclaration { Id = "loja", Engine = "postgres", MaxRows = 200 }, new DatabaseDeclaration { Id = "local", Engine = "sqlite", Path = "db/dev.sqlite" } };

        var plan = await journey.PlanAsync(databases: databases);
        await journey.ApplyAsync(plan);

        var declaration = _project.Read(HarnessNaming.Spock.Declaration)!.Replace("\r\n", "\n");
        Assert.Contains("databases:\n- id: local\n  engine: sqlite\n  path: db/dev.sqlite\n- id: loja\n  engine: postgres\n  maxRows: 200\n", declaration);
        Assert.Equal(Stable.Length, Stable.Length);
        Assert.DoesNotContain("password", declaration, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(plan.Changes, change => change.Path == HarnessNaming.Spock.DatabaseConfig);
        Assert.Contains("\"spock-db\"", _project.Read(Catalog.PathMcpJson));
        Assert.All((await journey.PlanAsync(databases: databases)).Changes, change => Assert.Equal(Mariliz.Core.Plan.ChangeAction.Preserve, change.Action));

        // Lista vazia tira a seção, o trecho e o arquivo.
        var removal = await journey.PlanAsync(databases: []);
        await journey.ApplyAsync(removal);
        Assert.DoesNotContain("databases:", _project.Read(HarnessNaming.Spock.Declaration));
        Assert.False(_project.Exists(HarnessNaming.Spock.DatabaseConfig));
    }

    // O fluxo do usuário: preenche o formulário, a senha vai para o cofre, e o próximo plano do Configurar propõe a declaração (sem
    // credencial) para ele revisar o diff. Depois de aplicada, o banco deixa de estar pendente.
    [Fact]
    public async Task O_banco_salvo_na_tela_entra_sozinho_no_proximo_plano_e_sai_da_pendencia_depois_de_aplicado()
    {
        var installer = Journey.FakeInstaller(_project);
        var store = new FileDatabaseConnectionStore(_project.DataDir);
        var journey = new Journey(_project, async (spec, ct) => spec.Executable == "spock"
            ? new Mariliz.Application.Ports.ProcessResult(0, "0.1.0\n", "", false, false)
            : await installer(spec, ct),
            pendingDatabases: _ => DatabaseConnectionService.PendingDeclarations(store.Read(Stable)));
        await journey.ApplyAsync(await journey.PlanAsync());
        var service = new DatabaseConnectionService(Workspace(), new TestFilesFactory(), store, _vault, _clock);
        service.Save(journey.ProjectId, Input());

        var plan = await journey.PlanAsync();
        await journey.ApplyAsync(plan);

        Assert.Contains(plan.Changes, change => change.Path == HarnessNaming.Spock.Declaration);
        var declaration = _project.Read(HarnessNaming.Spock.Declaration)!.Replace("\r\n", "\n");
        Assert.Contains("databases:\n- id: loja\n  engine: postgres\n", declaration);
        Assert.DoesNotContain("localhost", declaration);
        Assert.DoesNotContain("svc_reader", declaration);
        Assert.DoesNotContain(Password, declaration);
        Assert.Contains("\"spock-db\"", _project.Read(Catalog.PathMcpJson));
        Assert.True(service.Overview(journey.ProjectId).Databases.Single().Declared);
        Assert.All((await journey.PlanAsync()).Changes, change => Assert.Equal(Mariliz.Core.Plan.ChangeAction.Preserve, change.Action));
    }

    [Fact]
    public async Task Consulta_sqlite_devolve_linhas_e_o_esquema_lista_tabelas()
    {
        Directory.CreateDirectory(Path.Combine(_project.Root, "db"));
        var file = Path.Combine(_project.Root, "db", "dev.sqlite");
        await using (var connection = new SqliteConnection($"Data Source={file}"))
        {
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE items (id INTEGER PRIMARY KEY, name TEXT NOT NULL); INSERT INTO items (name) VALUES ('alpha');";
            await command.ExecuteNonQueryAsync();
        }

        _project.Write(HarnessNaming.Spock.Declaration,
            $"schema: 1\nproject:\n  id: {Stable}\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\ndatabases:\n- id: local\n  engine: sqlite\n  path: db/dev.sqlite\n");
        Service().Save(_projectId, Sqlite("db/dev.sqlite"));

        var query = await Service().QueryAsync(_projectId, "local", "SELECT name FROM items", CancellationToken.None);
        Assert.Equal("alpha", Assert.Single(query.Rows).Single());

        var schema = await Service().SchemaAsync(_projectId, "local", CancellationToken.None);
        var table = Assert.Single(schema.Tables);
        Assert.Equal("items", table.Name);
        Assert.Contains(table.Columns, column => column is { Name: "name", PrimaryKey: false });
    }

    private async Task SqliteWithOrdersAsync()
    {
        Directory.CreateDirectory(Path.Combine(_project.Root, "db"));
        var file = Path.Combine(_project.Root, "db", "dev.sqlite");
        await using (var connection = new SqliteConnection($"Data Source={file}"))
        {
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE customers (id INTEGER PRIMARY KEY, email TEXT NOT NULL UNIQUE);
                CREATE TABLE orders (id INTEGER PRIMARY KEY, customer_id INTEGER NOT NULL REFERENCES customers(id), status TEXT);
                CREATE INDEX ix_orders_customer_status ON orders (customer_id, status);
                INSERT INTO customers (email) VALUES ('a@x'), ('b@x');
                INSERT INTO orders (customer_id, status) VALUES (1, 'open'), (1, 'paid'), (2, 'open');
                """;
            await command.ExecuteNonQueryAsync();
        }

        _project.Write(HarnessNaming.Spock.Declaration,
            $"schema: 1\nproject:\n  id: {Stable}\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\ndatabases:\n- id: local\n  engine: sqlite\n  path: db/dev.sqlite\n");
        Service().Save(_projectId, Sqlite("db/dev.sqlite"));
    }

    [Fact]
    public async Task O_esquema_traz_indices_na_ordem_das_colunas_e_a_contagem_de_linhas()
    {
        await SqliteWithOrdersAsync();

        var schema = await Service().SchemaAsync(_projectId, "local", CancellationToken.None);

        Assert.Equal(2, schema.Tables.Single(table => table.Name == "customers").RowEstimate);
        Assert.Equal(3, schema.Tables.Single(table => table.Name == "orders").RowEstimate);
        var composite = schema.Indexes.Single(index => index.Name == "ix_orders_customer_status");
        Assert.Equal(["customer_id", "status"], composite.Columns);
        Assert.Equal("orders", composite.Table);
        Assert.False(composite.Unique);
        Assert.Contains(schema.Indexes, index => index is { Table: "customers", Unique: true, Primary: false } && index.Columns.SequenceEqual(["email"]));
        Assert.Contains(schema.Relations, relation => relation is { FromTable: "orders", ToTable: "customers" });
    }

    [Fact]
    public async Task O_plano_mostra_o_uso_do_indice_sem_executar_a_consulta()
    {
        await SqliteWithOrdersAsync();

        var plan = await Service().ExplainAsync(_projectId, "local", "SELECT * FROM orders WHERE customer_id = 1", CancellationToken.None);

        Assert.Contains(plan.Rows, row => row.Any(cell => cell?.ToString()?.Contains("ix_orders_customer_status", StringComparison.Ordinal) == true));
    }

    [Theory]
    [InlineData("DELETE FROM orders")]
    [InlineData("SELECT 1; DROP TABLE orders")]
    [InlineData("")]
    public async Task O_plano_passa_pela_mesma_guarda_de_leitura(string sql)
    {
        await SqliteWithOrdersAsync();

        var failure = await Assert.ThrowsAsync<EngineException>(() => Service().ExplainAsync(_projectId, "local", sql, CancellationToken.None));

        Assert.Equal("DATABASE_INVALID", failure.Code);
    }

    [Theory]
    [InlineData("postgres", "EXPLAIN SELECT 1")]
    [InlineData("mysql", "EXPLAIN SELECT 1")]
    [InlineData("mariadb", "EXPLAIN SELECT 1")]
    [InlineData("sqlite", "EXPLAIN QUERY PLAN SELECT 1")]
    public void O_plano_nunca_usa_a_variante_que_executa(string engine, string expected)
    {
        Assert.Equal(expected, DatabaseExplain.Wrap(engine, "SELECT 1"));
        Assert.DoesNotContain("ANALYZE", DatabaseExplain.Wrap(engine, "SELECT 1"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void O_plano_do_sql_server_diz_que_ainda_nao_existe()
    {
        var failure = Assert.Throws<EngineException>(() => DatabaseExplain.Wrap("sqlserver", "SELECT 1"));

        Assert.Equal("DATABASE_INVALID", failure.Code);
        Assert.Contains("SQL Server", failure.Message);
    }

    [Fact]
    public void O_editor_preserva_o_resto_do_arquivo_e_a_porta_escrita_a_mao()
    {
        const string text = "# minha equipe\nschema: 1\nproject:\n  name: loja\naiEnvironment: claude-code\ndatabases:\n- id: loja\n  engine: postgres\n  port: 5433\ncomponents:\n  exclude: []\n";

        var edited = DeclarationEditor.WithDatabases(text, [new DatabaseDeclaration { Id = "loja", Engine = "postgres", Port = 5433, Ssl = true }]);

        Assert.Equal("# minha equipe\nschema: 1\nproject:\n  name: loja\naiEnvironment: claude-code\ndatabases:\n- id: loja\n  engine: postgres\n  port: 5433\n  ssl: true\ncomponents:\n  exclude: []\n", edited);
        Assert.Null(DeclarationEditor.WithDatabases("schema: 1\ndatabases: [{id: x}]\n", []));
    }
}
