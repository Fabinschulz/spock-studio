using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

public sealed class FileAuditLogRotationTests : IDisposable
{
    // Pequeno de propósito: cada linha tem uns 90 bytes, então a rotação acontece a cada poucas linhas.
    private static readonly AuditRotationPolicy Small = new(MaxBytes: 1_000, KeepFiles: 100);

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FakeClock _clock = new();

    public void Dispose() => _project.Dispose();

    private string Active => Path.Combine(_project.DataDir, "audit.ndjson");

    private string[] Segments() => [.. Directory.GetFiles(_project.DataDir, "audit.*.ndjson").Select(Path.GetFileName).Order(StringComparer.Ordinal)!];

    private FileAuditLog Log(AuditRotationPolicy? policy = null) => new(_project.DataDir, _clock, policy ?? Small);

    private static JsonObject Detail(int n) => new() { ["n"] = n, ["projectId"] = "p-000000000001" };

    private static int N(AuditRecord record) => record.Detail["n"]!.GetValue<int>();

    [Fact]
    public void Passando_do_tamanho_o_arquivo_gira_e_a_leitura_atravessa_os_arquivos_sem_perder_linha()
    {
        var log = Log();
        for (var i = 1; i <= 60; i++) log.Record("test.event", Detail(i));

        Assert.NotEmpty(Segments());
        var records = log.ReadAll();

        Assert.Equal(Enumerable.Range(1, 60), records.Select(N));
        Assert.All(records, record => Assert.Equal("test.event", record.Action));
    }

    [Fact]
    public void A_numeracao_da_linha_atravessa_a_rotacao_sem_buracos_nem_repeticao()
    {
        var log = Log();
        for (var i = 1; i <= 60; i++) log.Record("test.event", Detail(i));

        var records = log.ReadAll();

        Assert.Equal(Enumerable.Range(1, 60), records.Select(record => record.Line));
        // Cada linha citada continua sendo a linha do conjunto: a n-ésima gravada tem Line = n.
        Assert.All(records, record => Assert.Equal(N(record), record.Line));
    }

    [Fact]
    public void O_nome_do_arquivo_rodado_leva_o_numero_da_primeira_linha_e_a_linha_citada_bate_com_o_arquivo()
    {
        var log = Log();
        for (var i = 1; i <= 60; i++) log.Record("test.event", Detail(i));

        foreach (var name in Segments())
        {
            var first = int.Parse(name.Split('.')[1], System.Globalization.CultureInfo.InvariantCulture);
            var lines = File.ReadAllLines(Path.Combine(_project.DataDir, name));
            Assert.Equal(first, N(log.ReadAll().Single(record => record.Line == first)));
            Assert.Contains($"\"n\":{first}", lines[0]);
        }
    }

    [Fact]
    public void Uma_instancia_nova_continua_a_numeracao_do_que_ja_foi_rodado()
    {
        var first = Log();
        for (var i = 1; i <= 40; i++) first.Record("test.event", Detail(i));
        var reopened = Log();
        for (var i = 41; i <= 80; i++) reopened.Record("test.event", Detail(i));

        var records = reopened.ReadAll();

        Assert.Equal(Enumerable.Range(1, 80), records.Select(record => record.Line));
        Assert.Equal(Enumerable.Range(1, 80), records.Select(N));
    }

    [Fact]
    public void A_retencao_apaga_os_rodados_mais_antigos_sem_mudar_a_linha_dos_que_ficam()
    {
        var log = Log(new AuditRotationPolicy(1_000, KeepFiles: 2));
        for (var i = 1; i <= 120; i++) log.Record("test.event", Detail(i));

        var records = log.ReadAll();

        Assert.True(Segments().Length <= 2, string.Join(", ", Segments()));
        Assert.True(records.Count < 120);
        Assert.Equal(120, records[^1].Line);
        Assert.All(records, record => Assert.Equal(N(record), record.Line));
        // Sem buraco dentro do que sobrou.
        Assert.Equal(records.Select(record => record.Line), Enumerable.Range(records[0].Line, records.Count));
    }

    [Fact]
    public void O_rodado_mais_novo_nunca_e_apagado_nem_com_retencao_de_um_so()
    {
        var log = Log(new AuditRotationPolicy(1_000, KeepFiles: 1));
        for (var i = 1; i <= 120; i++) log.Record("test.event", Detail(i));
        var names = Segments();

        Assert.Single(names);
        // Reabrir não reinicia a numeração: o último arquivo rodado é a âncora.
        var reopened = Log(new AuditRotationPolicy(1_000, KeepFiles: 1));
        reopened.Record("test.event", Detail(121));
        Assert.Equal(121, reopened.ReadAll()[^1].Line);
    }

    [Fact]
    public void Linha_ilegivel_dentro_de_um_arquivo_rodado_nao_impede_ler_nem_muda_a_numeracao()
    {
        var log = Log();
        for (var i = 1; i <= 30; i++) log.Record("test.event", Detail(i));
        var segment = Path.Combine(_project.DataDir, Segments()[0]);
        var lines = File.ReadAllLines(segment).ToList();
        lines[1] = "{ linha cortada no meio";
        File.WriteAllText(segment, string.Join("\n", lines) + "\n", new UTF8Encoding(false));

        var records = log.ReadAll();

        Assert.DoesNotContain(records, record => record.Line == 2);
        Assert.Equal(30 - 1, records.Count);
        Assert.All(records, record => Assert.Equal(N(record), record.Line));
    }

    [Fact]
    public void Sem_rotacao_o_arquivo_unico_se_comporta_como_antes()
    {
        var log = Log(new AuditRotationPolicy(MaxBytes: 10_000_000, KeepFiles: 10));
        for (var i = 1; i <= 25; i++) log.Record("test.event", Detail(i));

        Assert.Empty(Segments());
        Assert.Equal(25, File.ReadAllLines(Active).Length);
        Assert.Equal(Enumerable.Range(1, 25), log.ReadAll().Select(record => record.Line));
    }

    [Fact]
    public async Task Varios_escritores_no_mesmo_arquivo_nao_perdem_nem_repetem_linha_durante_as_rotacoes()
    {
        // Instâncias separadas, como processos `spock mcp` de IDEs diferentes: cada uma com a própria trava interna. No Linux e no
        // macOS, sem a trava de arquivo, o .NET anexa com deslocamento próprio e as gravações se sobrescrevem.
        const int writers = 4;
        const int each = 100;
        var logs = Enumerable.Range(0, writers).Select(_ => Log()).ToList();

        await Task.WhenAll(logs.Select((log, w) => Task.Run(() =>
        {
            for (var i = 0; i < each; i++) log.Record("test.event", Detail(w * 1_000 + i));
        })));

        var seen = logs[0].ReadAll().Select(N).ToList();
        var expected = Enumerable.Range(0, writers).SelectMany(w => Enumerable.Range(w * 1_000, each)).Order().ToList();
        Assert.Equal(expected.Count, seen.Count);
        Assert.Equal(expected, seen.Order().ToList());
        Assert.NotEmpty(Segments());
        // Cada linha gravada continua inteira e legível: nada foi cortado no meio por outra gravação.
        Assert.All(Directory.GetFiles(_project.DataDir, "audit*.ndjson"), path =>
            Assert.All(File.ReadAllLines(path), text => Assert.NotNull(JsonNode.Parse(text))));
    }

    [Fact]
    public async Task Escritores_sem_rotacao_tambem_nao_se_sobrescrevem()
    {
        var logs = Enumerable.Range(0, 4).Select(_ => Log(new AuditRotationPolicy(MaxBytes: 100_000_000, KeepFiles: 5))).ToList();

        await Task.WhenAll(logs.Select((log, w) => Task.Run(() =>
        {
            for (var i = 0; i < 200; i++) log.Record("test.event", Detail(w * 1_000 + i));
        })));

        Assert.Empty(Segments());
        Assert.Equal(800, File.ReadAllLines(Active).Length);
        Assert.Equal(800, logs[0].ReadAll().Select(N).Distinct().Count());
    }

    [Fact]
    public async Task Ler_durante_a_escrita_com_rotacao_nunca_devolve_linha_repetida_nem_falha()
    {
        var writer = Log();
        var reader = Log();
        var done = false;
        var write = Task.Run(() =>
        {
            for (var i = 0; i < 300; i++) writer.Record("test.event", Detail(i));
            done = true;
        });

        var reads = 0;
        while (!done || reads < 3)
        {
            var seen = reader.ReadAll().Select(N).ToList();
            Assert.Equal(seen.Count, seen.Distinct().Count());
            reads++;
        }
        await write;

        Assert.Equal(300, reader.ReadAll().Count);
    }

    [Fact]
    public void A_politica_padrao_e_conservadora_e_o_ambiente_so_a_ajusta_com_valor_valido()
    {
        var standard = AuditRotationPolicy.FromEnvironment(_ => null);
        Assert.Equal(AuditRetention.DefaultMaxBytes, standard.MaxBytes);
        Assert.Equal(AuditRetention.DefaultKeepFiles, standard.KeepFiles);
        Assert.True(standard.MaxBytes >= 5L * 1024 * 1024);
        Assert.True(standard.KeepFiles >= 5);

        var custom = AuditRotationPolicy.FromEnvironment(name => name switch { "MARILIZ_AUDIT_MAX_MB" => "2", "MARILIZ_AUDIT_KEEP_FILES" => "3", _ => null });
        Assert.Equal(2L * 1024 * 1024, custom.MaxBytes);
        Assert.Equal(3, custom.KeepFiles);

        foreach (var bad in new[] { "", "0", "-4", "abc", "1.5" })
            Assert.Equal(standard, AuditRotationPolicy.FromEnvironment(name => name is "MARILIZ_AUDIT_MAX_MB" or "MARILIZ_AUDIT_KEEP_FILES" ? bad : null));
    }

    [Fact]
    public void A_conexao_so_carimba_identificadores_curtos_e_nunca_pedido_codigo_segredo_ou_caminho()
    {
        var inner = new MemoryAudit();
        var connection = new McpConnection();
        connection.Remember("claude-code");

        new ConnectionAuditLog(inner, connection).Record("ide.context_read", new JsonObject { ["projectId"] = "p-000000000001" });

        var detail = inner.ReadAll().Single().Detail;
        Assert.Equal(["projectId", "connectionId", "origin", "client"], detail.Select(pair => pair.Key));
        foreach (var key in new[] { "connectionId", "origin", "client" })
        {
            var value = detail[key]!.GetValue<string>();
            Assert.InRange(value.Length, 1, 64);
            Assert.DoesNotContain('/', value);
            Assert.DoesNotContain('\\', value);
            Assert.DoesNotContain(' ', value);
        }
    }
}
