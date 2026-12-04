using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Runtime.IntegrationTests;

// A busca da IDE com o aplicativo fechado, no processo real e com o Python que ele sobe. As regras (quando confere, quanto espera, o que
// faz na falha) estão em IdeIndexRefreshTests; aqui entra o que só o processo prova: a ligação em McpEntry e os arquivos gravados.
public sealed class McpIndexRefreshProcessTests : IAsyncLifetime
{
    private readonly List<McpClient> _clients = [];
    private readonly string _data = Directory.CreateTempSubdirectory("spock-mcp-dados-").FullName;
    private readonly string _project = Directory.CreateTempSubdirectory("spock-mcp-projeto-").FullName;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients) await client.DisposeAsync();
        foreach (var folder in new[] { _data, _project })
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // O Windows solta os arquivos do processo morto com um pequeno atraso.
                    Thread.Sleep(200);
                }
            }
        }
    }

    private void Write(string relative, string content)
    {
        var full = Path.Combine(_project, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new UTF8Encoding(false));
    }

    private string ProjectFingerprint() => string.Concat(Directory.EnumerateFiles(_project, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal)
        .Select(file => $"{Path.GetRelativePath(_project, file)}={Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))}\n"));

    [Fact]
    public async Task Com_o_aplicativo_fechado_a_busca_monta_o_indice_acha_o_arquivo_registra_na_auditoria_e_nao_toca_o_projeto()
    {
        Write("spock.yaml", "schema: 1\nproject:\n  id: spk-01M7GTEK00ABCDEFGHJKMNPQRS\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\n");
        Write("src/Frete.cs", "public class Frete\n{\n    // calculo de frete do carrinho\n}\n");
        // O aplicativo só abriu a pasta: nunca indexou nada.
        var projectId = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_data)).Authorize(_project).Project!.ProjectId;
        var before = ProjectFingerprint();
        var index = Path.Combine(_data, "projects", projectId, "knowledge");
        Assert.False(Directory.Exists(index));

        var client = McpClient.Start(_data, "--project-dir", _project);
        _clients.Add(client);
        await client.InitializeAsync("teste-processo");

        // Numa máquina lenta o Python pode não subir dentro da espera da primeira busca: a resposta manda repetir, e o teste repete.
        JsonObject found;
        var attempts = 0;
        do
        {
            found = await client.ToolAsync("search_project", new JsonObject { ["query"] = "calculo de frete do carrinho" });
            Assert.False(found["isError"]!.GetValue<bool>(), found.ToJsonString() + Environment.NewLine + client.Stderr);
        } while (!found["structuredContent"]!["indexed"]!.GetValue<bool>() && ++attempts < 6);

        var results = found["structuredContent"]!["results"]!.AsArray();
        var hit = Assert.Single(results, item => item!["path"]!.GetValue<string>() == "src/Frete.cs")!;
        Assert.False(hit["stale"]!.GetValue<bool>());
        Assert.Contains("calculo de frete do carrinho", hit["body"]!.GetValue<string>());
        Assert.True(File.Exists(Path.Combine(index, "index.sqlite")));
        Assert.True(File.Exists(Path.Combine(index, "refresh.json")));

        var audit = File.ReadAllLines(Path.Combine(_data, "audit.ndjson")).Select(line => JsonNode.Parse(line)!).ToList();
        var refreshed = Assert.Single(audit, record => record["action"]!.GetValue<string>() == "ide.index_refreshed");
        Assert.Equal(projectId, refreshed["detail"]!["projectId"]!.GetValue<string>());
        Assert.Equal("updated", refreshed["detail"]!["outcome"]!.GetValue<string>());
        Assert.DoesNotContain("Frete", refreshed.ToJsonString(), StringComparison.Ordinal);

        Assert.Equal(before, ProjectFingerprint());
        Assert.Equal(0, await client.CloseAsync());
    }
}
