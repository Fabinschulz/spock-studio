using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// Contrato do catálogo com o GitHub, sobre HTTP simulado: prova o que o Spock pede e como lê a resposta, não o comportamento do GitHub real.
public sealed class GitHubRepositoryCatalogTests
{
    private const string Token = "ghp_TokenDeTeste0123456789";

    private static JsonObject Repo(string name, bool isPrivate = false, string? description = null, string pushed = "2026-12-01T10:00:00Z", bool disabled = false) => new()
    {
        ["full_name"] = name, ["private"] = isPrivate, ["default_branch"] = "develop", ["description"] = description, ["pushed_at"] = pushed,
        ["html_url"] = "https://github.com/" + name, ["disabled"] = disabled
    };

    private static (GitHubRepositoryCatalog Catalog, FakeConnectorTransport Transport) Build(string? token, params JsonObject[] repos)
    {
        var transport = new FakeConnectorTransport { Handler = _ => FakeConnectorTransport.Json(new JsonArray(repos.Select(repo => (JsonNode)repo.DeepClone()).ToArray())) };
        return (new GitHubRepositoryCatalog(new FakeAccessSource(token), new ConnectorClient(transport, new FakeClock())), transport);
    }

    // 5
    [Fact]
    public async Task Conectado_com_repositorio_que_combina_com_a_tarefa_sugere_o_certo_primeiro()
    {
        var (catalog, transport) = Build(Token,
            Repo("acme/site-institucional", pushed: "2026-12-10T10:00:00Z"),
            Repo("acme/loja-pedidos", isPrivate: true, description: "Serviço de pedidos da loja", pushed: "2026-11-01T10:00:00Z"),
            Repo("acme/infra"));

        var result = await catalog.ListAsync("corrigir cálculo do frete nos pedidos da loja", CancellationToken.None);

        Assert.Equal(CatalogStates.Ok, result.State);
        Assert.Equal("acme/loja-pedidos", result.Repositories[0].FullName);
        Assert.True(result.Repositories[0].Private);
        Assert.Equal("develop", result.Repositories[0].DefaultBranch);
        // O pedido usa o token só no cabeçalho, nunca na URL, e só lê.
        var request = transport.Requests.Single();
        Assert.Equal("Bearer " + Token, request.Headers["Authorization"]);
        Assert.DoesNotContain(Token, request.Url.ToString());
        Assert.StartsWith("https://api.github.com/user/repos?", request.Url.ToString());
    }

    // 6
    [Fact]
    public async Task Conectado_sem_repositorio_que_combine_devolve_lista_vazia_e_nao_inventa()
    {
        var (catalog, _) = Build(Token, Repo("acme/site-institucional"), Repo("acme/infra"));

        var result = await catalog.ListAsync("faturamento", CancellationToken.None);

        Assert.Equal(CatalogStates.Ok, result.State);
        Assert.Empty(result.Repositories);
    }

    [Fact]
    public async Task Sem_texto_lista_os_mais_recentes_e_ignora_repositorio_desativado()
    {
        var (catalog, _) = Build(Token, Repo("acme/antigo", pushed: "2025-01-01T00:00:00Z"), Repo("acme/novo", pushed: "2026-12-01T00:00:00Z"), Repo("acme/desativado", disabled: true));

        var result = await catalog.ListAsync(null, CancellationToken.None);

        Assert.Equal(["acme/novo", "acme/antigo"], result.Repositories.Select(repo => repo.FullName));
    }

    // 7
    [Fact]
    public async Task Sem_conexao_nem_login_do_gh_diz_para_informar_o_endereco()
    {
        var (catalog, transport) = Build(null);

        var result = await catalog.ListAsync(null, CancellationToken.None);

        Assert.Equal(CatalogStates.NotConnected, result.State);
        Assert.Contains("endereço", result.Reason);
        Assert.Empty(transport.Requests);
    }

    [Fact]
    public async Task Credencial_recusada_pelo_github_pede_reconexao()
    {
        var (catalog, transport) = Build(Token);
        transport.Handler = _ => new ConnectorResponse(401, new Dictionary<string, string>(), "{}");

        var result = await catalog.ListAsync(null, CancellationToken.None);

        Assert.Equal(CatalogStates.Unauthorized, result.State);
        Assert.Empty(result.Repositories);
    }

    [Fact]
    public async Task Mais_de_tres_paginas_marca_a_lista_como_incompleta()
    {
        var (catalog, transport) = Build(Token);
        transport.Handler = _ => new ConnectorResponse(200, new Dictionary<string, string> { ["link"] = "<https://api.github.com/x?page=9>; rel=\"next\"" },
            new JsonArray(Repo("acme/a").DeepClone()).ToJsonString());

        var result = await catalog.ListAsync(null, CancellationToken.None);

        Assert.True(result.Truncated);
        Assert.Equal(GitHubRepositoryCatalog.MaxPages, transport.Requests.Count);
    }
}
