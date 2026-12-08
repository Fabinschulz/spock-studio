using System.Net;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Databases;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Application.Integrations;
using Mariliz.Application.Network;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Assessment.Data;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Databases;
using Microsoft.Data.Sqlite;

namespace Mariliz.Application.Tests;

// Dados de teste (T6): o Spock escreve num banco que a pessoa marcou como de teste, só por operações tipadas, só com o plano aprovado, e
// limpa só o que criou. Aqui o banco é um SQLite de verdade (arquivo na pasta do projeto): o que o motor diz ter criado e apagado é
// conferido lendo o arquivo por fora. O banco de rede é um dublê, para a credencial de escrita e para as falhas que o SQLite não dá.
public sealed class AssessmentDataTests : IDisposable
{
    private const string Stable = "spk-01M7GTEK00ABCDEFGHJKMNPQRS";
    private const string ReadPassword = "Zx9-senha-de-leitura-do-banco";
    private const string WriteUser = "svc_escrita";
    private const string WritePassword = "Qw7-senha-de-escrita-do-teste";
    private const string SyntheticEmail = "sintetica.teste@exemplo.test";

    private const string Home = """
        { "contract": "quality.plan.v1", "scenarios": [ { "id": "home", "title": "Abrir o painel", "steps": [
            { "kind": "open", "path": "/" },
            { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Painel" } } ] } ] }
        """;

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FakeClock _clock = new();
    private readonly MemoryAudit _audit = new();
    private readonly MemoryVault _vault = new();
    private readonly FakeResolver _resolver = new();
    private readonly FakeProbe _probe = new();
    private readonly FakeBrowserDriver _browser = new();
    private readonly AssessmentSecrets _appSecrets;
    private readonly AssessmentSecrets _writeSecrets;
    private readonly FileAssessmentStore _store;
    private readonly FileAssessmentDataStore _dataStore;
    private readonly QualityAssessmentService _service;
    private readonly DatabaseConnectionService _databases;
    private readonly RunTracker _tracker = new();
    private readonly FileRunStore _runs;
    private readonly string _projectId;
    private readonly string _sqlitePath;

    public AssessmentDataTests()
    {
        _project.Write(HarnessNaming.Spock.Declaration, $"schema: 1\nproject:\n  id: {Stable}\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\n");
        _appSecrets = new AssessmentSecrets(_clock);
        _writeSecrets = new AssessmentSecrets(_clock);
        _store = new FileAssessmentStore(_project.DataDir);
        _dataStore = new FileAssessmentDataStore(_project.DataDir);
        _runs = new FileRunStore(_project.DataDir);
        _projectId = Workspace().Authorize(_project.Root).Project!.ProjectId;
        _resolver.Hosts["localhost"] = [IPAddress.Loopback];
        _service = new QualityAssessmentService(Workspace(), new GitRepositoryReader(new InterceptingRunner()), _store, new EnvironmentPolicy(_resolver),
            new EnvironmentChecker(new NetworkScopeGuard(_resolver), _probe, _clock), _appSecrets, _clock, _audit);
        _databases = new DatabaseConnectionService(Workspace(), new TestFilesFactory(), new FileDatabaseConnectionStore(_project.DataDir), _vault, _clock);
        _sqlitePath = Path.Combine(_project.Root, "db", "dev.sqlite");
        CreateSqlite();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _project.Dispose();
    }

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    // Um banco de loja pequeno: chave que o banco gera, chave estrangeira, coluna única, coluna de senha e uma tabela sem chave.
    private void CreateSqlite()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_sqlitePath)!);
        Sql("""
            CREATE TABLE customers (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL, email TEXT UNIQUE, password_hash TEXT, active INTEGER NOT NULL DEFAULT 1);
            CREATE TABLE orders (id INTEGER PRIMARY KEY AUTOINCREMENT, customer_id INTEGER NOT NULL REFERENCES customers(id), total NUMERIC NOT NULL, status TEXT NOT NULL DEFAULT 'open');
            CREATE TABLE notes (body TEXT);
            INSERT INTO customers (name, email) VALUES ('Cliente que ja existia', 'existente@exemplo.test');
            INSERT INTO notes (body) VALUES ('nota que ja existia');
            """);
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection($"Data Source={_sqlitePath};Pooling=False");
        connection.Open();
        using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON";
        pragma.ExecuteNonQuery();
        return connection;
    }

    private void Sql(string text)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = text;
        command.ExecuteNonQuery();
    }

    private long Count(string table)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table}";
        return (long)command.ExecuteScalar()!;
    }

    private string Everything()
    {
        SqliteConnection.ClearAllPools();
        return string.Join("\n", Directory.EnumerateFiles(_project.DataDir, "*", SearchOption.AllDirectories).Select(File.ReadAllText))
            + "\n" + string.Join("\n", _audit.Entries.Select(entry => entry.Action + " " + entry.Detail));
    }

    private TestDataService Data(ITestDataDatabase? driver = null) =>
        new TestDataService(_service, _databases, driver ?? new TestDataDatabase(), _dataStore, _appSecrets, _writeSecrets, _clock, _audit).Protect();

    private AssessmentExecutionService Execution(TestDataService data) => new(_service, _store,
        new ScenarioExecutor(_browser, new NetworkScopeGuard(_resolver), _store, _appSecrets, _clock), _tracker, _runs, _appSecrets, _clock, _audit, data);

    private async Task<string> NewAssessment() =>
        (await _service.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, "http://localhost:3000", [], [], false), CancellationToken.None)).Assessment.Id;

    private void SaveSqliteConnection() => _databases.Save(_projectId, new DatabaseInput("local", "sqlite", false, "db/dev.sqlite", null, "", null, "", "", ""));

    private void SaveNetworkConnection() => _databases.Save(_projectId, new DatabaseInput("loja", "postgres", false, null, null, "localhost", null, "vendas", "svc_leitura", ReadPassword));

    private static JsonObject Insert(string id, string table, params (string Column, string Value)[] fields) => new()
    {
        ["id"] = id, ["kind"] = "insert", ["table"] = table,
        ["fields"] = new JsonArray([.. fields.Select(field => (JsonNode?)new JsonObject { ["column"] = field.Column, ["value"] = new JsonObject { ["kind"] = "literal", ["value"] = field.Value } })])
    };

    private static JsonNode Plan(params JsonObject[] operations) => new JsonObject { ["contract"] = DataContract.Version, ["operations"] = new JsonArray([.. operations]) };

    private static JsonObject WithRef(JsonObject operation, string column, string op, string opColumn)
    {
        ((JsonArray)operation["fields"]!).Add(new JsonObject { ["column"] = column, ["value"] = new JsonObject { ["kind"] = "ref", ["op"] = op, ["column"] = opColumn } });
        return operation;
    }

    private static JsonNode OneCustomer(string email = SyntheticEmail) => Plan(Insert("c1", "customers", ("name", "Cliente sintetico"), ("email", email)));

    private static JsonNode CustomerAndOrder() => Plan(
        Insert("c1", "customers", ("name", "Cliente sintetico"), ("email", SyntheticEmail)),
        WithRef(Insert("o1", "orders", ("total", "49.90")), "customer_id", "c1", "id"));

    private async Task<(TestDataService Data, AssessmentExecutionService Execution, string Id, StoredDataPlan Plan)> Ready(JsonNode? plan = null, string isolation = DataIsolation.Database, bool network = false,
        ITestDataDatabase? driver = null)
    {
        var data = Data(driver);
        var execution = Execution(data);
        var id = await NewAssessment();
        Assert.True(execution.SetPlan(_projectId, id, JsonNode.Parse(Home)).Accepted);
        if (network) SaveNetworkConnection(); else SaveSqliteConnection();
        data.SetTarget(_projectId, id, network ? "loja" : "local", true, isolation, "banco so de teste");
        if (network) data.SetWriteCredentials(_projectId, id, WriteUser, WritePassword);
        var submission = await data.SetPlanAsync(_projectId, id, plan ?? CustomerAndOrder(), CancellationToken.None);
        Assert.True(submission.Accepted, string.Join("; ", submission.Problems.Select(problem => $"{problem.Code} {problem.Where}")));
        return (data, execution, id, submission.Stored!);
    }

    private async Task<ExecutionRecord> Run(AssessmentExecutionService execution, string id, DataApproval? approval)
    {
        var plan = execution.GetPlan(_projectId, id)!;
        var run = execution.Start(_projectId, id, plan.Hash, [], approval);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        return execution.GetExecution(_projectId, id)!;
    }

    private static T Throws<T>(Func<T> act, string code)
    {
        var error = Assert.Throws<EngineException>(() => act());
        Assert.Equal(code, error.Code);
        return default!;
    }

    // ---- marcar o banco de teste ----

    [Fact]
    public async Task Sem_marcar_como_teste_ou_sem_dizer_o_isolamento_o_alvo_nao_e_gravado()
    {
        var data = Data();
        var id = await NewAssessment();
        SaveSqliteConnection();

        Throws(() => data.SetTarget(_projectId, id, "local", false, DataIsolation.Database, null), DataErrors.NotMarkedAsTest);
        Throws(() => data.SetTarget(_projectId, id, "local", true, "talvez", null), DataErrors.IsolationUnknown);
        Throws(() => data.SetTarget(_projectId, id, "nao-existe", true, DataIsolation.Database, null), DataErrors.ConnectionUnavailable);

        Assert.Null(_dataStore.FindTarget(_projectId, id));
    }

    [Fact]
    public async Task Marcar_um_banco_de_teste_grava_o_alvo_repete_o_isolamento_e_deixa_rastro_na_auditoria()
    {
        var data = Data();
        var id = await NewAssessment();
        SaveSqliteConnection();

        var view = data.SetTarget(_projectId, id, "local", true, DataIsolation.Shared, "banco da loja");

        Assert.Equal("local", view.Target!.ConnectionId);
        Assert.Equal("sqlite", view.Engine);
        Assert.False(view.WriteCredentialRequired);
        Assert.Contains("Nada separa", view.IsolationStatement);
        Assert.Contains(view.Limitations, text => text.Contains("SQL livre"));
        Assert.Contains(_audit.Entries, entry => entry.Action == AuditActions.QualityDataTargetSet);
    }

    [Fact]
    public async Task Um_banco_de_um_engine_sem_suporte_e_recusado_com_o_caminho_alternativo()
    {
        var data = Data();
        var id = await NewAssessment();
        _databases.Save(_projectId, new DatabaseInput("loja", "mysql", false, null, null, "localhost", null, "vendas", "svc", ReadPassword));

        var error = Assert.Throws<EngineException>(() => data.SetTarget(_projectId, id, "loja", true, DataIsolation.Database, null));

        Assert.Equal(DataErrors.EngineUnsupported, error.Code);
        Assert.Contains("passo de preparação", error.Message);
    }

    [Fact]
    public async Task Um_banco_sqlite_nao_tem_credencial_de_escrita()
    {
        var data = Data();
        var id = await NewAssessment();
        SaveSqliteConnection();
        data.SetTarget(_projectId, id, "local", true, DataIsolation.Database, null);

        Throws(() => data.SetWriteCredentials(_projectId, id, "x", WritePassword), DataErrors.CredentialsNotApplicable);
    }

    // ---- o schema e o plano ----

    [Fact]
    public async Task O_schema_lido_do_banco_diz_chave_padrao_e_coluna_sensivel()
    {
        var (data, _, id, _) = await Ready();

        var schema = await data.SchemaAsync(_projectId, id, CancellationToken.None);

        var customers = schema.Find("customers")!;
        Assert.Equal(["id"], customers.Key.Select(column => column.Name));
        Assert.True(customers.Find("id")!.HasDefault);
        Assert.True(customers.Find("password_hash")!.Sensitive);
        Assert.False(customers.Find("email")!.Sensitive);
        Assert.Equal(DataCategories.Decimal, schema.Find("orders")!.Find("total")!.Category);
        Assert.Empty(schema.Find("notes")!.Key);
    }

    [Theory]
    [InlineData("tabela", DataPlanProblems.TableUnknown)]
    [InlineData("coluna", DataPlanProblems.ColumnUnknown)]
    [InlineData("sensivel", DataPlanProblems.ColumnSensitive)]
    [InlineData("faltando", DataPlanProblems.ColumnMissing)]
    [InlineData("valor", DataPlanProblems.ValueInvalid)]
    [InlineData("sem-chave", DataPlanProblems.TableWithoutKey)]
    [InlineData("senha-de-escrita", DataPlanProblems.SecretInValue)]
    public async Task Um_plano_que_nao_confere_com_o_schema_nao_e_gravado(string defect, string code)
    {
        var (data, _, id, _) = await Ready();
        var bad = defect switch
        {
            "tabela" => Plan(Insert("a", "clientes", ("name", "x"))),
            "coluna" => Plan(Insert("a", "customers", ("name", "x"), ("apelido", "y"))),
            "sensivel" => Plan(Insert("a", "customers", ("name", "x"), ("password_hash", "abc"))),
            "faltando" => Plan(Insert("a", "orders", ("total", "1"))),
            "valor" => Plan(Insert("a", "orders", ("customer_id", "um"), ("total", "1"))),
            "sem-chave" => Plan(Insert("a", "notes", ("body", "x"))),
            _ => Plan(Insert("a", "customers", ("name", WritePassword)))
        };
        if (defect == "senha-de-escrita") _writeSecrets.Set(id, new AssessmentCredentials(WriteUser, WritePassword));

        var submission = await data.SetPlanAsync(_projectId, id, bad, CancellationToken.None);

        Assert.False(submission.Accepted);
        Assert.Contains(submission.Problems, problem => problem.Code == code);
        Assert.Equal(1, Count("customers"));
    }

    [Fact]
    public async Task Um_plano_com_referencia_a_uma_operacao_que_ainda_nao_existe_e_recusado()
    {
        var (data, _, id, _) = await Ready();
        var plan = Plan(
            WithRef(Insert("o1", "orders", ("total", "1")), "customer_id", "c1", "id"),
            Insert("c1", "customers", ("name", "x")));

        var submission = await data.SetPlanAsync(_projectId, id, plan, CancellationToken.None);

        Assert.Contains(submission.Problems, problem => problem.Code == DataPlanProblems.RefInvalid);
    }

    [Fact]
    public async Task O_mesmo_plano_tem_o_mesmo_hash_e_um_valor_diferente_muda_o_hash()
    {
        var (data, _, id, first) = await Ready();

        var again = await data.SetPlanAsync(_projectId, id, CustomerAndOrder(), CancellationToken.None);
        var other = await data.SetPlanAsync(_projectId, id, OneCustomer("outra@exemplo.test"), CancellationToken.None);

        Assert.Equal(first.Hash, again.Stored!.Hash);
        Assert.NotEqual(first.Hash, other.Stored!.Hash);
        Assert.Equal(64, first.Hash.Length);
    }

    [Fact]
    public async Task Um_texto_que_nao_e_um_plano_volta_so_com_o_caminho_do_campo()
    {
        var (data, _, id, _) = await Ready();
        var plan = new JsonObject { ["contract"] = DataContract.Version, ["operations"] = new JsonArray(new JsonObject { ["id"] = "a", ["sql"] = $"DELETE FROM customers -- {WritePassword}" }) };

        var submission = await data.SetPlanAsync(_projectId, id, plan, CancellationToken.None);

        Assert.False(submission.Accepted);
        Assert.Equal(DataPlanProblems.Unreadable, submission.Problems.Single().Code);
        Assert.DoesNotContain("DELETE", string.Join(" ", submission.Problems.Select(problem => problem.Message + problem.Where)));
        Assert.Equal(1, Count("customers"));
    }

    // ---- a aprovação ----

    [Fact]
    public async Task Sem_a_aprovacao_do_plano_de_dados_a_execucao_nao_roda_e_nada_e_escrito()
    {
        var (_, execution, id, _) = await Ready();

        Throws(() => execution.Start(_projectId, id, execution.GetPlan(_projectId, id)!.Hash, [], null), DataErrors.PlanNotApproved);

        Assert.Equal(1, Count("customers"));
        Assert.Equal(0, _browser.Opened);
    }

    [Fact]
    public async Task Uma_aprovacao_de_outro_plano_nao_vale()
    {
        var (data, execution, id, first) = await Ready();
        await data.SetPlanAsync(_projectId, id, OneCustomer("outra@exemplo.test"), CancellationToken.None);

        Throws(() => execution.Start(_projectId, id, execution.GetPlan(_projectId, id)!.Hash, [], new DataApproval(first.Hash, false)), DataErrors.PlanChanged);

        Assert.Equal(1, Count("customers"));
    }

    [Fact]
    public async Task Com_isolamento_compartilhado_a_pessoa_tem_de_aceitar_que_nada_separa_os_dados()
    {
        var (_, execution, id, plan) = await Ready(isolation: DataIsolation.Shared);

        Throws(() => execution.Start(_projectId, id, execution.GetPlan(_projectId, id)!.Hash, [], new DataApproval(plan.Hash, false)), DataErrors.IsolationNotAccepted);
        var finished = await Run(execution, id, new DataApproval(plan.Hash, true));

        Assert.Equal(ExecutionStates.Finished, finished.State);
    }

    [Fact]
    public async Task Um_plano_de_dados_adulterado_no_disco_nao_e_lido()
    {
        var (_, execution, id, _) = await Ready();
        var file = Directory.EnumerateFiles(_project.DataDir, "data-plan.json", SearchOption.AllDirectories).Single();
        File.WriteAllText(file, File.ReadAllText(file).Replace(SyntheticEmail, "adulterado@exemplo.test"));

        Assert.Null(_dataStore.FindPlan(_projectId, id));
        var run = execution.Start(_projectId, id, execution.GetPlan(_projectId, id)!.Hash, [], null);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));

        Assert.Equal(1, Count("customers"));
    }

    // ---- a execução de ponta a ponta, num SQLite de verdade ----

    [Fact]
    public async Task A_execucao_cria_as_linhas_roda_os_cenarios_e_limpa_so_o_que_criou()
    {
        var (_, execution, id, plan) = await Ready();
        var during = new List<(long Customers, long Orders)>();
        _browser.OnStep = (_, _, _) =>
        {
            during.Add((Count("customers"), Count("orders")));
            return Task.FromResult(new BrowserStepResult(StepStates.Done));
        };

        var finished = await Run(execution, id, new DataApproval(plan.Hash, false));

        Assert.Equal(ExecutionStates.Finished, finished.State);
        Assert.All(during, seen => Assert.Equal((2L, 1L), seen));
        Assert.Equal(1, Count("customers"));
        Assert.Equal(0, Count("orders"));
        using (var connection = Open())
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT email FROM customers";
            Assert.Equal("existente@exemplo.test", command.ExecuteScalar());
        }
        var inventory = _dataStore.FindInventory(_projectId, id)!;
        Assert.Equal(2, inventory.Created);
        Assert.Equal(2, inventory.Cleaned);
        Assert.Equal(0, inventory.Remaining);
        // A ordem da limpeza (pedido antes do cliente) é provada pelo próprio banco: a chave estrangeira recusaria apagar o cliente primeiro.
        Assert.Equal(["c1", "o1"], inventory.Entries.OrderBy(entry => entry.Seq).Select(entry => entry.OpId));
        Assert.All(inventory.Entries, entry => Assert.Equal(InventoryStates.Cleaned, entry.State));
        var stages = _service.Detail(_projectId, id).Assessment.Stages.ToDictionary(stage => stage.Name, stage => stage.State);
        Assert.Equal(StageStates.Done, stages[StageNames.Data]);
    }

    [Fact]
    public async Task O_relatorio_diz_o_que_foi_criado_o_que_foi_limpo_e_o_isolamento_sem_valores()
    {
        var (_, execution, id, plan) = await Ready(isolation: DataIsolation.Schema);

        await Run(execution, id, new DataApproval(plan.Hash, false));
        var report = execution.GetReport(_projectId, id)!.Markdown;

        Assert.Contains("## Dados de teste", report);
        Assert.Contains("customers", report);
        Assert.Contains("orders", report);
        Assert.Contains("schema", report);
        Assert.Contains("Criadas: 2. Apagadas: 2. Ainda no banco: 0.", report);
        Assert.DoesNotContain(SyntheticEmail, report);
        Assert.DoesNotContain("49.90", report);
    }

    [Fact]
    public async Task Nem_o_arquivo_nem_a_auditoria_nem_a_resposta_levam_o_valor_de_uma_coluna()
    {
        var (data, execution, id, plan) = await Ready();

        await Run(execution, id, new DataApproval(plan.Hash, false));
        var view = IntegrationJson.Node(data.View(_projectId, id))!.ToJsonString();

        // O plano guarda os valores porque a pessoa os aprovou; o inventário, o relatório e a auditoria só têm tabela e chave.
        var inventoryFile = File.ReadAllText(Directory.EnumerateFiles(_project.DataDir, "data-inventory.json", SearchOption.AllDirectories).Single());
        Assert.DoesNotContain(SyntheticEmail, inventoryFile);
        Assert.DoesNotContain("Cliente sintetico", inventoryFile);
        Assert.DoesNotContain(SyntheticEmail, string.Join("\n", _audit.Entries.Select(entry => entry.Detail)));
        Assert.DoesNotContain("Cliente sintetico", string.Join("\n", _audit.Entries.Select(entry => entry.Detail)));
        Assert.Contains(_audit.Entries, entry => entry.Action == AuditActions.QualityDataPlanSet);
        Assert.Contains(_audit.Entries, entry => entry.Action == AuditActions.QualityDataPrepared);
        Assert.Contains(_audit.Entries, entry => entry.Action == AuditActions.QualityDataCleaned);
        Assert.NotEmpty(view);
    }

    [Fact]
    public async Task Se_uma_operacao_falha_o_que_entrou_e_limpo_e_nenhum_cenario_roda()
    {
        var plan = Plan(
            Insert("c1", "customers", ("name", "Primeira"), ("email", SyntheticEmail)),
            Insert("c2", "customers", ("name", "Duplicada"), ("email", "existente@exemplo.test")));
        var (_, execution, id, stored) = await Ready(plan);

        var finished = await Run(execution, id, new DataApproval(stored.Hash, false));

        Assert.Equal(ExecutionStates.Failed, finished.State);
        Assert.Equal(DataWriteCodes.Unique, finished.Code);
        Assert.Equal(0, _browser.Opened);
        Assert.Equal(1, Count("customers"));
        var inventory = _dataStore.FindInventory(_projectId, id)!;
        Assert.Equal(DataWriteCodes.Unique, inventory.PrepareCode);
        Assert.Equal([InventoryStates.Cleaned, InventoryStates.Failed], inventory.Entries.OrderBy(entry => entry.Seq).Select(entry => entry.State));
        Assert.Equal(DataWriteCodes.Unique, inventory.Entries.Single(entry => entry.State == InventoryStates.Failed).Code);
        // O detalhe do erro do SQLite traz o nome da coluna e da tabela; o valor da linha nunca sai do driver.
        // O plano guarda os valores porque a pessoa os aprovou; o inventário, o relatório e a auditoria não.
        var inventoryFile = File.ReadAllText(Directory.EnumerateFiles(_project.DataDir, "data-inventory.json", SearchOption.AllDirectories).Single());
        var elsewhere = inventoryFile + string.Join("\n", _audit.Entries.Select(entry => entry.Detail)) + execution.GetReport(_projectId, id)!.Markdown;
        Assert.DoesNotContain("existente@exemplo.test", elsewhere);
        Assert.DoesNotContain("Duplicada", elsewhere);
        Assert.Equal(StageStates.Failed, _service.Detail(_projectId, id).Assessment.Stages.Single(stage => stage.Name == StageNames.Data).State);
    }

    [Fact]
    public async Task A_limpeza_nunca_apaga_uma_linha_que_nao_esta_no_inventario()
    {
        var (data, _, id, _) = await Ready();
        var record = _service.Detail(_projectId, id).Assessment;
        var preparation = await data.PrepareAsync(record, "run-1", CancellationToken.None);
        // A aplicação em teste criou uma linha parecida com a do Spock, na mesma tabela: ela tem de ficar.
        Sql("INSERT INTO customers (name, email) VALUES ('Criada pela aplicacao', 'app@exemplo.test')");

        await data.CleanupAsync(preparation, CancellationToken.None);

        Assert.Equal(2, Count("customers"));
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT email FROM customers ORDER BY id";
        using var reader = command.ExecuteReader();
        var emails = new List<string>();
        while (reader.Read()) emails.Add(reader.GetString(0));
        Assert.Equal(["existente@exemplo.test", "app@exemplo.test"], emails);
    }

    [Fact]
    public async Task Uma_linha_que_a_aplicacao_apagou_fica_como_ausente_e_nada_mais_e_tocado()
    {
        var (data, _, id, _) = await Ready();
        var record = _service.Detail(_projectId, id).Assessment;
        var preparation = await data.PrepareAsync(record, "run-1", CancellationToken.None);
        Sql("DELETE FROM orders");

        await data.CleanupAsync(preparation, CancellationToken.None);

        var inventory = _dataStore.FindInventory(_projectId, id)!;
        Assert.Equal(InventoryStates.Missing, inventory.Entries.Single(entry => entry.OpId == "o1").State);
        Assert.Equal(InventoryStates.Cleaned, inventory.Entries.Single(entry => entry.OpId == "c1").State);
        Assert.Equal(0, inventory.Remaining);
        Assert.Equal(1, Count("customers"));
    }

    [Fact]
    public async Task Quando_o_banco_recusa_a_exclusao_a_linha_fica_no_inventario_e_a_pessoa_limpa_depois()
    {
        var (data, execution, id, _) = await Ready(OneCustomerPlan());
        var record = _service.Detail(_projectId, id).Assessment;
        var preparation = await data.PrepareAsync(record, "run-1", CancellationToken.None);
        var customerId = preparation.Inventory.Entries.Single().Key.Single().Value;
        // A aplicação criou um pedido que aponta para a linha do Spock: o banco recusa apagá-la, e o Spock não apaga em cascata.
        Sql($"INSERT INTO orders (customer_id, total) VALUES ({customerId}, 10)");

        await data.CleanupAsync(preparation, CancellationToken.None);

        var inventory = _dataStore.FindInventory(_projectId, id)!;
        Assert.Equal(InventoryStates.CleanupFailed, inventory.Entries.Single().State);
        Assert.Equal(DataWriteCodes.ForeignKey, inventory.CleanupCode);
        Assert.Equal(1, TestDataService.Cleanable(inventory));
        Assert.Equal(2, Count("customers"));
        Assert.Equal(1, Count("orders"));
        // Com linha por limpar, a avaliação não sai da lista e o alvo não muda.
        Assert.Equal(DataErrors.CleanupPending, Assert.Throws<EngineException>(() => execution.Remove(_projectId, id)).Code);
        Throws(() => data.ClearTarget(_projectId, id), DataErrors.CleanupPending);
        Throws(() => execution.Start(_projectId, id, execution.GetPlan(_projectId, id)!.Hash, [], new DataApproval(_dataStore.FindPlan(_projectId, id)!.Hash, false)), DataErrors.CleanupPending);

        Sql("DELETE FROM orders");
        var view = await data.CleanNowAsync(_projectId, id, CancellationToken.None);

        Assert.Equal(0, view.Cleanable);
        Assert.Equal(1, Count("customers"));
        Assert.Null(view.Inventory!.CleanupCode);
        execution.Remove(_projectId, id);
    }

    private static JsonNode OneCustomerPlan() => OneCustomer();

    [Fact]
    public async Task Sem_nada_a_limpar_o_pedido_de_limpeza_e_recusado()
    {
        var (data, _, id, _) = await Ready();

        Assert.Equal(DataErrors.NothingToClean, (await Assert.ThrowsAsync<EngineException>(() => data.CleanNowAsync(_projectId, id, CancellationToken.None))).Code);
    }

    [Fact]
    public async Task Uma_chave_parcial_no_inventario_nao_apaga_nada()
    {
        var (data, _, id, _) = await Ready(OneCustomerPlan());
        var record = _service.Detail(_projectId, id).Assessment;
        var preparation = await data.PrepareAsync(record, "run-1", CancellationToken.None);
        // Um inventário editado à mão com a chave vazia apagaria todas as linhas se o motor confiasse nele.
        var tampered = preparation.Inventory with { Entries = [.. preparation.Inventory.Entries.Select(entry => entry with { Key = [] })] };
        _dataStore.SaveInventory(_projectId, id, tampered);
        preparation.Inventory = tampered;

        await data.CleanupAsync(preparation, CancellationToken.None);

        Assert.Equal(2, Count("customers"));
        var inventory = _dataStore.FindInventory(_projectId, id)!;
        Assert.Equal(InventoryStates.CleanupFailed, inventory.Entries.Single().State);
        Assert.Equal(DataWriteCodes.SchemaChanged, inventory.Entries.Single().Code);
    }

    [Fact]
    public async Task Cancelar_a_execucao_no_meio_tambem_limpa()
    {
        var (_, execution, id, plan) = await Ready();
        var started = new TaskCompletionSource();
        _browser.OnStep = async (_, _, token) =>
        {
            started.TrySetResult();
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return new BrowserStepResult(StepStates.Done);
        };

        var run = execution.Start(_projectId, id, execution.GetPlan(_projectId, id)!.Hash, [], new DataApproval(plan.Hash, false));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(2, Count("customers"));
        execution.Cancel(_projectId, id);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));

        Assert.Equal(1, Count("customers"));
        Assert.Equal(0, Count("orders"));
        Assert.Equal(0, _dataStore.FindInventory(_projectId, id)!.Remaining);
    }

    [Fact]
    public async Task A_queda_do_motor_no_meio_deixa_o_relatorio_dizendo_o_que_ficou_no_banco()
    {
        var (data, execution, id, plan) = await Ready();
        var record = _service.Detail(_projectId, id).Assessment;
        // O motor caiu depois de criar as linhas e antes de limpar: o diário e a execução ficaram "em andamento".
        var preparation = await data.PrepareAsync(record, "run-aaaaaaaaaaaa", CancellationToken.None);
        var stored = execution.GetPlan(_projectId, id)!;
        _store.SaveExecution(_projectId, id, new ExecutionRecord(ExecutionContract.Version, id, "run-aaaaaaaaaaaa", stored.Hash, ExecutionStates.Running, _clock.UtcNow, null, null,
            [], ExecutionTotals.Of([]), []));
        _runs.SaveJournal(new RunJournal { RunId = "run-aaaaaaaaaaaa", ProjectId = _projectId, Kind = RunKinds.Assessment, State = RunStates.Running, StartedAt = _clock.UtcNow });

        AssessmentRecovery.MarkInterrupted(_runs, _store, _store, _clock, null, _dataStore);

        var report = _store.FindReport(_projectId, id)!;
        Assert.Contains("## Dados de teste", report);
        Assert.Contains("Ainda no banco: 2", report);
        Assert.Equal(2, TestDataService.Cleanable(_dataStore.FindInventory(_projectId, id)));
        Assert.Equal(2, Count("customers"));
        Assert.True(preparation.Inventory.Entries.Count == 2 && plan.Hash.Length > 0);
    }

    // ---- o banco de rede e a credencial de escrita (dublê) ----

    [Fact]
    public async Task Num_banco_de_rede_a_execucao_pede_a_credencial_de_escrita_e_o_motor_a_usa_so_da_memoria()
    {
        var driver = new FakeNetworkData();
        var (data, execution, id, plan) = await Ready(OneCustomerPlan(), network: true, driver: driver);
        _writeSecrets.Discard(id);

        Throws(() => execution.Start(_projectId, id, execution.GetPlan(_projectId, id)!.Hash, [], new DataApproval(plan.Hash, false)), DataErrors.CredentialsMissing);
        data.SetWriteCredentials(_projectId, id, WriteUser, WritePassword);
        var finished = await Run(execution, id, new DataApproval(plan.Hash, false));

        Assert.Equal(ExecutionStates.Finished, finished.State);
        Assert.Equal((WriteUser, WritePassword), driver.OpenedWith);
        Assert.Equal(ReadPassword, driver.ReadPasswordSeen);
        Assert.Empty(driver.Rows);
        // Limpo, a credencial sai da memória.
        Assert.False(data.View(_projectId, id).WriteCredentials.Provided);
        Assert.Contains(_audit.Entries, entry => entry.Action == AuditActions.QualityDataCredentialsDiscarded);
    }

    [Fact]
    public async Task Nenhuma_das_senhas_chega_a_arquivo_auditoria_relatorio_ou_resposta()
    {
        var driver = new FakeNetworkData();
        var (data, execution, id, plan) = await Ready(OneCustomerPlan(), network: true, driver: driver);

        await Run(execution, id, new DataApproval(plan.Hash, false));
        var texts = new[]
        {
            Everything(), execution.GetReport(_projectId, id)!.Markdown, IntegrationJson.Node(data.View(_projectId, id))!.ToJsonString(),
            IntegrationJson.Node(await data.SchemaAsync(_projectId, id, CancellationToken.None))!.ToJsonString()
        };

        foreach (var text in texts)
        {
            Assert.DoesNotContain(WritePassword, text);
            Assert.DoesNotContain(ReadPassword, text);
        }
        Assert.DoesNotContain(WritePassword, string.Join("\n", Directory.EnumerateFiles(_project.Root, "*", SearchOption.AllDirectories).Select(File.ReadAllText)));
    }

    [Fact]
    public async Task A_senha_de_escrita_nao_pode_aparecer_nem_na_nota_nem_nos_valores_do_plano()
    {
        var (data, _, id, _) = await Ready(OneCustomerPlan(), network: true, driver: new FakeNetworkData());

        Throws(() => data.SetTarget(_projectId, id, "loja", true, DataIsolation.Database, $"banco {WritePassword}"), DataErrors.IsolationUnknown);
        var submission = await data.SetPlanAsync(_projectId, id, Plan(Insert("a", "customers", ("name", $"x {WritePassword} y"))), CancellationToken.None);

        Assert.Contains(submission.Problems, problem => problem.Code == DataPlanProblems.SecretInValue);
    }

    [Fact]
    public async Task Uma_credencial_de_escrita_curta_ou_com_aspas_e_recusada()
    {
        var (data, _, id, _) = await Ready(OneCustomerPlan(), network: true, driver: new FakeNetworkData());

        Throws(() => data.SetWriteCredentials(_projectId, id, WriteUser, "abc"), DataErrors.CredentialsInvalid);
        Throws(() => data.SetWriteCredentials(_projectId, id, "usuario\"; DROP", WritePassword), DataErrors.CredentialsInvalid);
    }

    [Fact]
    public async Task Se_a_limpeza_falha_a_credencial_de_escrita_fica_para_a_pessoa_limpar_e_depois_sai()
    {
        var driver = new FakeNetworkData { FailDeletes = true };
        var (data, execution, id, plan) = await Ready(OneCustomerPlan(), network: true, driver: driver);

        var finished = await Run(execution, id, new DataApproval(plan.Hash, false));

        Assert.Equal(ExecutionStates.Finished, finished.State);
        Assert.Equal(1, TestDataService.Cleanable(_dataStore.FindInventory(_projectId, id)));
        Assert.True(data.View(_projectId, id).WriteCredentials.Provided);
        Assert.Equal(StageStates.Failed, _service.Detail(_projectId, id).Assessment.Stages.Single(stage => stage.Name == StageNames.Data).State);
        Assert.Contains("Ainda no banco: 1", execution.GetReport(_projectId, id)!.Markdown);
        Assert.Contains("continuam no banco", execution.GetReport(_projectId, id)!.Markdown);

        driver.FailDeletes = false;
        var cleaned = await data.CleanNowAsync(_projectId, id, CancellationToken.None);
        execution.RefreshReport(_projectId, id);

        Assert.Equal(0, cleaned.Cleanable);
        Assert.Empty(driver.Rows);
        Assert.Contains("Apagadas: 1", execution.GetReport(_projectId, id)!.Markdown);
        data.ReleaseWriteCredentials(_projectId, id);
        Assert.False(data.View(_projectId, id).WriteCredentials.Provided);
    }

    [Fact]
    public async Task Uma_insercao_cortada_pelo_prazo_fica_pendente_sem_chave_e_a_limpeza_nao_a_toca()
    {
        var driver = new FakeNetworkData { TimeoutAt = 2 };
        var plan = Plan(Insert("c1", "customers", ("name", "Primeira")), Insert("c2", "customers", ("name", "Segunda")));
        var (data, _, id, _) = await Ready(plan, network: true, driver: driver);
        var preparation = await data.PrepareAsync(_service.Detail(_projectId, id).Assessment, "run-1", CancellationToken.None);

        Assert.Equal(DataWriteCodes.Timeout, preparation.FailureCode);
        await data.CleanupAsync(preparation, CancellationToken.None);

        var inventory = _dataStore.FindInventory(_projectId, id)!;
        Assert.Equal([InventoryStates.Cleaned, InventoryStates.Pending], inventory.Entries.OrderBy(entry => entry.Seq).Select(entry => entry.State));
        Assert.Empty(inventory.Entries.Single(entry => entry.State == InventoryStates.Pending).Key);
        Assert.Equal(1, inventory.Remaining);
        Assert.Equal(0, TestDataService.Cleanable(inventory));
        Assert.Equal(1, driver.DeleteCalls);
    }

    [Fact]
    public async Task Preparar_e_limpar_ao_mesmo_tempo_e_recusado()
    {
        var driver = new FakeNetworkData { Gate = new TaskCompletionSource() };
        var (data, _, id, _) = await Ready(OneCustomerPlan(), network: true, driver: driver);
        var record = _service.Detail(_projectId, id).Assessment;

        var first = data.PrepareAsync(record, "run-1", CancellationToken.None);
        await driver.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var second = await Assert.ThrowsAsync<EngineException>(() => data.PrepareAsync(record, "run-2", CancellationToken.None));
        driver.Gate.SetResult();
        var preparation = await first;
        await data.CleanupAsync(preparation, CancellationToken.None);

        Assert.Equal(DataErrors.RunInProgress, second.Code);
        Assert.Empty(driver.Rows);
    }

    [Fact]
    public async Task Mudar_de_banco_apaga_o_plano_e_a_credencial_de_escrita()
    {
        var driver = new FakeNetworkData();
        var (data, _, id, _) = await Ready(OneCustomerPlan(), network: true, driver: driver);
        _databases.Save(_projectId, new DatabaseInput("outra", "postgres", false, null, null, "localhost", null, "vendas", "svc_leitura", ReadPassword));

        data.SetTarget(_projectId, id, "outra", true, DataIsolation.Database, null);

        Assert.Null(_dataStore.FindPlan(_projectId, id));
        Assert.False(data.View(_projectId, id).WriteCredentials.Provided);
    }

    [Fact]
    public async Task Apagar_a_avaliacao_sem_linhas_pendentes_leva_o_alvo_o_plano_e_o_inventario()
    {
        var (_, execution, id, plan) = await Ready();
        await Run(execution, id, new DataApproval(plan.Hash, false));

        execution.Remove(_projectId, id);

        Assert.Empty(Directory.EnumerateFiles(_project.DataDir, "data-*.json", SearchOption.AllDirectories));
    }

    // ---- o protocolo ----

    private EngineSession Session(TestDataService data, AssessmentExecutionService execution) => new("test", workspace: Workspace(), qualityAssessment: _service,
        qualityExecution: execution, qualityData: data, tracker: _tracker, runs: new RunQueries(_tracker, _runs, new RunCatalog(_runs, Workspace(), _tracker, null)));

    private static JsonObject Call(EngineSession session, string method, JsonObject parameters) =>
        session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    private JsonNode Scrub(JsonNode node)
    {
        var text = GoldenFixtures.Normalize(node.AsObject(), _projectId, Path.GetFileName(_project.Root)).ToJsonString();
        text = System.Text.RegularExpressions.Regex.Replace(text, "asm-[0-9a-f]{12}", "asm-000000000000");
        return JsonNode.Parse(text)!;
    }

    [Fact]
    public async Task O_protocolo_marca_o_banco_confere_o_plano_executa_com_a_aprovacao_e_devolve_o_inventario()
    {
        var data = Data();
        var execution = Execution(data);
        var session = Session(data, execution);
        var id = await NewAssessment();
        Assert.True(execution.SetPlan(_projectId, id, JsonNode.Parse(Home)).Accepted);
        SaveSqliteConnection();
        JsonObject Target(params (string Key, JsonNode? Value)[] extra)
        {
            var parameters = new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id };
            foreach (var (key, value) in extra) parameters[key] = value;
            return parameters;
        }

        var notMarked = Call(session, ProtocolMethods.QualityDataTargetSet, Target(("connectionId", "local"), ("markedAsTest", false), ("isolation", "database")));
        var marked = Call(session, ProtocolMethods.QualityDataTargetSet, Target(("connectionId", "local"), ("markedAsTest", true), ("isolation", "database"), ("note", "banco so de teste")));
        var schema = Call(session, ProtocolMethods.QualityDataSchema, Target());
        var rejected = Call(session, ProtocolMethods.QualityDataPlanSet, Target(("plan", Plan(Insert("a", "clientes", ("name", "x"))))));
        var accepted = Call(session, ProtocolMethods.QualityDataPlanSet, Target(("plan", CustomerAndOrder())));
        var hash = accepted["result"]!["plan"]!["hash"]!.GetValue<string>();
        var unapproved = Call(session, ProtocolMethods.QualityAssessmentRun, Target(("planHash", execution.GetPlan(_projectId, id)!.Hash)));
        var started = Call(session, ProtocolMethods.QualityAssessmentRun, Target(("planHash", execution.GetPlan(_projectId, id)!.Hash), ("dataPlanHash", hash)));
        await _tracker.Find(started["result"]!["runId"]!.GetValue<string>())!.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        var after = Call(session, ProtocolMethods.QualityDataGet, Target());
        var nothing = Call(session, ProtocolMethods.QualityDataCleanup, Target());
        var cleared = Call(session, ProtocolMethods.QualityDataPlanClear, Target());
        var untarget = Call(session, ProtocolMethods.QualityDataTargetClear, Target());

        Assert.Equal(DataErrors.NotMarkedAsTest, notMarked["error"]!["code"]!.GetValue<string>());
        Assert.Equal("local", marked["result"]!["data"]!["target"]!["connectionId"]!.GetValue<string>());
        Assert.Equal("customers", schema["result"]!["schema"]!["tables"]!.AsArray().Select(table => table!["name"]!.GetValue<string>()).Order().First());
        Assert.False(rejected["result"]!["accepted"]!.GetValue<bool>());
        Assert.Equal(DataPlanProblems.TableUnknown, rejected["result"]!["problems"]![0]!["code"]!.GetValue<string>());
        Assert.True(accepted["result"]!["accepted"]!.GetValue<bool>());
        Assert.Equal(DataErrors.PlanNotApproved, unapproved["error"]!["code"]!.GetValue<string>());
        Assert.Equal(0, after["result"]!["data"]!["cleanable"]!.GetValue<int>());
        Assert.Equal(2, after["result"]!["data"]!["inventory"]!["entries"]!.AsArray().Count);
        Assert.Equal(DataErrors.NothingToClean, nothing["error"]!["code"]!.GetValue<string>());
        Assert.Null(cleared["result"]!["data"]!["plan"]);
        Assert.Null(untarget["result"]!["data"]!["target"]);
        GoldenFixtures.Check("quality-assessment-data-target", Scrub(marked["result"]!));
        GoldenFixtures.Check("quality-assessment-data-schema", Scrub(schema["result"]!));
        GoldenFixtures.Check("quality-assessment-data-plan-rejected", Scrub(rejected["result"]!));
        GoldenFixtures.Check("quality-assessment-data-plan", Scrub(accepted["result"]!));
        GoldenFixtures.Check("quality-assessment-data", Scrub(after["result"]!));
    }

    [Fact]
    public void Os_metodos_de_dados_so_a_interface_chama_e_so_o_que_toca_o_banco_e_lento()
    {
        Assert.Equal(9, ProtocolMethods.QualityData.Count);
        Assert.All(ProtocolMethods.QualityData, method => Assert.StartsWith("quality.assessment.data.", method));
        string[] touchDatabase = [ProtocolMethods.QualityDataSchema, ProtocolMethods.QualityDataPlanSet, ProtocolMethods.QualityDataCleanup];
        Assert.All(touchDatabase, method => Assert.Contains(method, ProtocolMethods.Slow));
        Assert.All(ProtocolMethods.QualityData.Except(touchDatabase), method => Assert.DoesNotContain(method, ProtocolMethods.Slow));
    }

    // Um banco de rede de mentira: guarda as linhas na memória, anota com que credencial foi aberto e falha quando o teste manda.
    private sealed class FakeNetworkData : ITestDataDatabase
    {
        private static readonly DataSchema Schema = new("postgres",
        [
            new DataTableInfo("customers",
            [
                new DataColumnInfo("id", "integer", DataCategories.Integer, false, true, true, false, false),
                new DataColumnInfo("name", "text", DataCategories.Text, false, false, false, false, false),
                new DataColumnInfo("email", "text", DataCategories.Text, true, false, false, false, false)
            ])
        ]);

        private int _next;

        public List<long> Rows { get; } = [];

        public (string User, string Password)? OpenedWith { get; private set; }

        public string? ReadPasswordSeen { get; private set; }

        public bool FailDeletes { get; set; }

        public int TimeoutAt { get; set; }

        public int DeleteCalls { get; private set; }

        public TaskCompletionSource? Gate { get; set; }

        public TaskCompletionSource Entered { get; } = new();

        public bool Supports(string engine) => engine == "postgres";

        public Task<DataSchema> ReadSchemaAsync(DatabaseConnection connection, string? readPassword, string projectRoot, CancellationToken ct)
        {
            ReadPasswordSeen = readPassword;
            return Task.FromResult(Schema);
        }

        public Task<ITestDataSession> OpenWriterAsync(DatabaseConnection connection, AssessmentCredentials? write, string projectRoot, CancellationToken ct)
        {
            if (write is null) throw new DataWriteException(DataErrors.CredentialsMissing);
            OpenedWith = (write.Username, write.Password);
            return Task.FromResult<ITestDataSession>(new Session(this));
        }

        private sealed class Session(FakeNetworkData owner) : ITestDataSession
        {
            public async Task<IReadOnlyList<KeyPart>> InsertAsync(DataTableInfo table, IReadOnlyList<TypedValue> values, CancellationToken ct)
            {
                owner.Entered.TrySetResult();
                if (owner.Gate is not null) await owner.Gate.Task;
                var number = ++owner._next;
                if (owner.TimeoutAt == number) throw new OperationCanceledException();
                owner.Rows.Add(number);
                return [new KeyPart("id", number.ToString())];
            }

            public Task<DeleteOutcome> DeleteAsync(DataTableInfo table, IReadOnlyList<KeyPart> key, CancellationToken ct)
            {
                owner.DeleteCalls++;
                if (owner.FailDeletes) throw new DataWriteException(DataWriteCodes.ForeignKey);
                return Task.FromResult(owner.Rows.Remove(long.Parse(key.Single().Value)) ? DeleteOutcome.Deleted : DeleteOutcome.Missing);
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
