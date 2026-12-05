using Mariliz.Application.Databases;
using Mariliz.Application.Harness;
using Mariliz.Infrastructure.Databases;

namespace Mariliz.Application.Tests;

// O que a pessoa informa na tela fica na máquina dela (pasta de dados e cofre do sistema). O comando `spock db` o transforma em
// variáveis de ambiente do processo do DBHub e num arquivo com referências, sem nenhum valor de credencial.
public sealed class DatabaseLaunchTests : IDisposable
{
    private const string Stable = "spk-01M7GTEK00ABCDEFGHJKMNPQRS";
    private readonly string _data = Directory.CreateTempSubdirectory("spock-banco-").FullName;

    // Sob carga o antivírus segura o arquivo por um instante: limpar a pasta temporária não pode reprovar o teste.
    public void Dispose()
    {
        try
        {
            Directory.Delete(_data, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static DatabaseDeclaration Declared(string id, string engine, int? port = null, bool ssl = false, string? path = null) =>
        new() { Id = id, Engine = engine, Port = port, Ssl = ssl, Path = path };

    private static DatabaseConnection Connection(string id, string host = "localhost", int? port = null) =>
        new(id, "postgres", host, port, "vendas", "svc_reader", false, null, new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Banco_configurado_vira_variaveis_de_ambiente_e_o_arquivo_so_tem_referencias()
    {
        var plan = DatabaseLaunchPlan.Build([Declared("loja", "postgres")], [Connection("loja")], _ => "s3nh@-do-banco");

        Assert.Equal(["loja"], plan.Configured);
        Assert.Empty(plan.Missing);
        Assert.Equal("localhost", plan.Environment["LOJA_DB_HOST"]);
        Assert.Equal("vendas", plan.Environment["LOJA_DB_NAME"]);
        Assert.Equal("svc_reader", plan.Environment["LOJA_DB_USER"]);
        Assert.Equal("s3nh@-do-banco", plan.Environment["LOJA_DB_PASSWORD"]);
        Assert.Contains("password = \"${LOJA_DB_PASSWORD}\"", plan.Toml);
        Assert.Contains("readonly = true", plan.Toml);
        foreach (var value in plan.Environment.Values) Assert.DoesNotContain(value, plan.Toml);
    }

    [Fact]
    public void Banco_sem_conexao_ou_sem_senha_no_cofre_fica_de_fora_com_o_aviso()
    {
        var plan = DatabaseLaunchPlan.Build([Declared("loja", "postgres"), Declared("estoque", "mysql"), Declared("local", "sqlite", path: "db/dev.sqlite")],
            [Connection("loja"), Connection("estoque")], id => id == "loja" ? "senha" : null);

        Assert.Equal(["local", "loja"], plan.Configured.Order(StringComparer.Ordinal));
        Assert.Equal(["estoque"], plan.Missing);
        Assert.DoesNotContain("estoque", plan.Toml);
        Assert.DoesNotContain("ESTOQUE_DB_PASSWORD", plan.Environment.Keys);
        // O DBHub resolve o caminho relativo a partir da pasta do .toml (.spock/), uma abaixo da raiz do projeto.
        Assert.Contains("database = \"../db/dev.sqlite\"", plan.Toml);
    }

    [Fact]
    public void Com_a_pasta_do_projeto_o_sqlite_vai_por_caminho_absoluto_e_o_que_nao_existe_fica_de_fora()
    {
        var root = Path.Combine(_data, "proj");
        Directory.CreateDirectory(Path.Combine(root, "db"));
        File.WriteAllText(Path.Combine(root, "db", "dev.sqlite"), "");
        var declared = new[] { Declared("local", "sqlite", path: "db/dev.sqlite"), Declared("antigo", "sqlite", path: "db/sumiu.sqlite") };

        var plan = DatabaseLaunchPlan.Build(declared, [], _ => null, root, File.Exists);

        Assert.Equal(["local"], plan.Configured);
        Assert.Equal(["antigo"], plan.MissingFiles);
        Assert.DoesNotContain("sumiu", plan.Toml);
        var absolute = Path.GetFullPath(Path.Combine(root, "db", "dev.sqlite")).Replace('\\', '/');
        Assert.Contains($"database = \"{absolute}\"", plan.Toml);
        Assert.DoesNotContain('\\', plan.Toml);
    }

    // Com o arquivo no lugar, o .toml do projeto (relativo) continua valendo: o caminho absoluto só aparece na cópia filtrada.
    [Fact]
    public void O_arquivo_do_projeto_vale_com_sqlite_existente_e_deixa_de_valer_sem_o_arquivo()
    {
        var root = Path.Combine(_data, "proj");
        Directory.CreateDirectory(Path.Combine(root, "db"));
        File.WriteAllText(Path.Combine(root, "db", "dev.sqlite"), "");
        var declared = new[] { Declared("local", "sqlite", path: "db/dev.sqlite") };
        var projectFile = DatabaseMcp.Toml(declared);

        Assert.True(DatabaseLaunchPlan.Build(declared, [], _ => null, root, File.Exists).CanUseProjectFile(declared, projectFile));
        File.Delete(Path.Combine(root, "db", "dev.sqlite"));
        Assert.False(DatabaseLaunchPlan.Build(declared, [], _ => null, root, File.Exists).CanUseProjectFile(declared, projectFile));
        Assert.False(DatabaseLaunchPlan.ProjectFileDiffers(declared, projectFile));
        Assert.True(DatabaseLaunchPlan.ProjectFileDiffers(declared, projectFile + "# a mais\n"));
    }

    [Fact]
    public void O_caminho_do_sqlite_so_aceita_caracteres_que_nao_mudam_o_sentido_do_yaml_nem_do_toml()
    {
        foreach (var path in new[] { "db/dev\".sqlite", "db/a#b.sqlite", "db/a:b.sqlite", "-db/x.sqlite", "db/x'y.sqlite" })
            Assert.NotNull(DatabaseDeclaration.Validate([Declared("local", "sqlite", path: path)], "spock.yaml"));
        Assert.Null(DatabaseDeclaration.Validate([Declared("local", "sqlite", path: "dados locais/dev-1_a.sqlite3")], "spock.yaml"));
    }

    [Fact]
    public void Nenhum_banco_configurado_nao_gera_arquivo()
    {
        var plan = DatabaseLaunchPlan.Build([Declared("loja", "postgres")], [], _ => null);

        Assert.Empty(plan.Configured);
        Assert.Equal("", plan.Toml);
        Assert.Empty(plan.Environment);
    }

    [Fact]
    public void A_porta_da_maquina_vale_mais_que_a_da_declaracao()
    {
        var withLocal = DatabaseLaunchPlan.Build([Declared("loja", "postgres", port: 5432)], [Connection("loja", port: 5440)], _ => "s");
        var withoutLocal = DatabaseLaunchPlan.Build([Declared("loja", "postgres", port: 5432)], [Connection("loja")], _ => "s");
        var byEngine = DatabaseLaunchPlan.Build([Declared("loja", "sqlserver")], [Connection("loja")], _ => "s");

        Assert.Contains("port = 5440", withLocal.Toml);
        Assert.Contains("port = 5432", withoutLocal.Toml);
        Assert.Contains("port = 1433", byEngine.Toml);
    }

    [Fact]
    public void O_id_com_hifen_vira_prefixo_com_sublinhado_e_cada_banco_tem_as_suas_variaveis()
    {
        var plan = DatabaseLaunchPlan.Build([Declared("estoque-api", "postgres"), Declared("loja", "postgres")], [Connection("estoque-api", "db1"), Connection("loja", "db2")], _ => "x");

        Assert.Equal("db1", plan.Environment["ESTOQUE_API_DB_HOST"]);
        Assert.Equal("db2", plan.Environment["LOJA_DB_HOST"]);
        Assert.Equal(8, plan.Environment.Count);
    }

    [Fact]
    public void A_conexao_local_vai_para_a_pasta_de_dados_por_projeto_e_nunca_leva_a_senha()
    {
        var store = new FileDatabaseConnectionStore(_data);

        store.Save(Stable, Connection("loja"));
        store.Save(Stable, Connection("estoque", "db9"));
        store.Save(Stable, Connection("loja", "outro-host"));

        Assert.Equal(["estoque", "loja"], store.Read(Stable).Select(item => item.Id));
        Assert.Equal("outro-host", store.Read(Stable).Single(item => item.Id == "loja").Host);
        var file = Directory.EnumerateFiles(Path.Combine(_data, "databases")).Single();
        Assert.EndsWith(Stable + ".json", file, StringComparison.Ordinal);
        Assert.DoesNotContain("senha", File.ReadAllText(file), StringComparison.OrdinalIgnoreCase);

        store.Remove(Stable, "loja");
        store.Remove(Stable, "estoque");
        Assert.Empty(store.Read(Stable));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_data, "databases")));
    }

    [Theory]
    [InlineData("../fora")]
    [InlineData("p-123456789012")]
    [InlineData("")]
    public void So_o_id_estavel_do_projeto_serve_de_chave_do_arquivo(string key)
    {
        var store = new FileDatabaseConnectionStore(_data);

        Assert.Throws<ArgumentException>(() => store.Read(key));
        Assert.Throws<ArgumentException>(() => store.Save(key, Connection("loja")));
    }

    // Um repositório clonado pode trazer um .toml que liga escrita ou outras ferramentas: o Spock só entrega credencial a um arquivo
    // idêntico ao que ele mesmo geraria.
    [Fact]
    public void O_arquivo_do_projeto_so_vale_quando_e_identico_ao_que_o_spock_geraria()
    {
        var declared = new[] { Declared("loja", "postgres") };
        var plan = DatabaseLaunchPlan.Build(declared, [Connection("loja")], _ => "s");
        var expected = DatabaseMcp.Toml(declared);

        Assert.True(plan.CanUseProjectFile(declared, expected));
        Assert.True(plan.CanUseProjectFile(declared, expected.Replace("\n", "\r\n")));
        Assert.False(plan.CanUseProjectFile(declared, null));
        Assert.False(plan.CanUseProjectFile(declared, expected.Replace("readonly = true", "readonly = false")));
        Assert.False(plan.CanUseProjectFile(declared, expected + "\n[[tools]]\nname = \"outra\"\nsource = \"loja\"\n"));
    }

    [Fact]
    public void Banco_de_fora_ou_porta_propria_nesta_maquina_fazem_o_spock_usar_a_copia_filtrada()
    {
        var declared = new[] { Declared("loja", "postgres"), Declared("estoque", "mysql") };
        var expected = DatabaseMcp.Toml(declared);

        var missing = DatabaseLaunchPlan.Build(declared, [Connection("loja")], id => id == "loja" ? "s" : null);
        var ownPort = DatabaseLaunchPlan.Build(declared, [Connection("loja", port: 5440), Connection("estoque")], _ => "s");
        var all = DatabaseLaunchPlan.Build(declared, [Connection("loja"), Connection("estoque")], _ => "s");

        Assert.False(missing.CanUseProjectFile(declared, expected));
        Assert.False(ownPort.CanUseProjectFile(declared, expected));
        Assert.True(all.CanUseProjectFile(declared, expected));
    }

    [Fact]
    public void A_senha_tem_chave_propria_no_cofre_por_projeto_e_por_banco()
    {
        Assert.Equal(DatabaseSecrets.KeyOf(Stable, "loja"), DatabaseSecrets.KeyOf(Stable, "loja"));
        Assert.NotEqual(DatabaseSecrets.KeyOf(Stable, "loja"), DatabaseSecrets.KeyOf("outro-projeto", "loja"));
        Assert.NotEqual(DatabaseSecrets.KeyOf(Stable, "loja"), DatabaseSecrets.KeyOf(Stable, "estoque"));
    }

    [Theory]
    [InlineData("localhost", 5432, "vendas", "leitura", "s3nha", null)]
    [InlineData("db.interno.local", null, "vendas", "leitura", "s3nha", null)]
    [InlineData("10.0.0.5", 5432, "vendas", "leitura", "s3nha", null)]
    [InlineData("localhost/x", null, "vendas", "leitura", "s3nha", "endereço")]
    [InlineData("localhost:5432", null, "vendas", "leitura", "s3nha", "endereço")]
    [InlineData("local host", null, "vendas", "leitura", "s3nha", "endereço")]
    [InlineData("localhost", 70000, "vendas", "leitura", "s3nha", "porta")]
    [InlineData("localhost", null, "", "leitura", "s3nha", "nome do banco")]
    [InlineData("localhost", null, "vendas", "le'itura", "s3nha", "usuário")]
    [InlineData("localhost", null, "vendas", "leitura", "", "senha")]
    public void A_validacao_do_formulario_recusa_o_que_nao_serve_e_diz_o_que_corrigir(string host, int? port, string database, string user, string password, string? problem)
    {
        var error = DatabaseConnectionRules.Validate(Declared("loja", "postgres"), host, port, database, user, password);

        if (problem is null) Assert.Null(error);
        else Assert.Contains(problem, error);
    }

    [Fact]
    public void O_sqlite_nao_tem_endereco_nem_senha_para_informar()
    {
        Assert.Contains("SQLite", DatabaseConnectionRules.Validate(Declared("local", "sqlite", path: "db/dev.sqlite"), "localhost", null, "x", "y", "z"));
    }
}
