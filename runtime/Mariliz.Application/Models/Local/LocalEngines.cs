namespace Mariliz.Application.Models.Local;

/// <param name="Endpoint">Sempre em loopback e com porta fixa: o motor local nunca é um endereço que alguém digitou.</param>
/// <param name="DownloadUrl">Onde a pessoa instala o motor, quando ele não está no computador.</param>
public sealed record LocalEngineSpec(string Id, string Name, Uri Endpoint, string DownloadUrl)
{
    // O mesmo formato OpenAI dos gateways compatíveis; a chave não existe, então o transporte não manda cabeçalho de autenticação.
    public Uri ChatEndpoint => new(Endpoint, "/v1/chat/completions");
}

// Motores locais allowlisted. O embutido (llama.cpp) não exige Ollama; o Ollama continua como alternativa externa.
public static class LocalEngines
{
    public const string OllamaId = "ollama";
    public const string EmbeddedId = "embedded";

    /// <summary>Porta fixa do llama-server do Spock (só loopback).</summary>
    public const int EmbeddedPort = 17834;

    public static readonly LocalEngineSpec Ollama = new(OllamaId, "Ollama", new Uri("http://127.0.0.1:11434"), "https://ollama.com/download");

    // Sem URL externa: o binário vem com o app / script de instalação. DownloadUrl vazio = UI não oferece "Instalar Ollama".
    public static readonly LocalEngineSpec Embedded = new(
        EmbeddedId,
        "Motor local do Spock",
        new Uri($"http://127.0.0.1:{EmbeddedPort}"),
        "");

    public static IReadOnlyList<LocalEngineSpec> All { get; } = [Embedded, Ollama];

    public static LocalEngineSpec? Find(string? id) => All.FirstOrDefault(engine => string.Equals(engine.Id, id, StringComparison.Ordinal));

    // Esquema, servidor, porta e caminho precisam bater: é a barreira do transporte, como a allowlist dos provedores de nuvem.
    public static LocalEngineSpec? ByEndpoint(Uri endpoint) => All.FirstOrDefault(engine =>
        string.Equals(endpoint.Scheme, engine.Endpoint.Scheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(endpoint.Host, engine.Endpoint.Host, StringComparison.OrdinalIgnoreCase)
        && endpoint.Port == engine.Endpoint.Port
        && string.Equals(endpoint.AbsolutePath, engine.ChatEndpoint.AbsolutePath, StringComparison.Ordinal));
}
