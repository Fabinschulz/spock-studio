namespace Mariliz.Core.Policy;

// Onde mora, num repositório, uma decisão que a equipe vai precisar lembrar: a pasta de ADRs que o projeto já tem ou, sem uma, a do Spock.
// A detecção do que o agente criou e o texto que o orienta leem esta classe: o que se pede é sempre o que se enxerga.
public static class DecisionRecords
{
    private static readonly string[] AdrFolders =
    [
        "docs/adr/", "docs/adrs/", "docs/decisions/", "docs/architecture/adr/", "docs/architecture/adrs/", "docs/architecture/decisions/",
        "doc/adr/", "doc/adrs/", "doc/decisions/", "adr/", "adrs/"
    ];

    /// <summary>Um arquivo Markdown numa pasta de ADRs na raiz do repositório (o caminho já normalizado, com "/").</summary>
    public static bool IsRecord(string path) =>
        path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
        && AdrFolders.Any(folder => path.StartsWith(folder, StringComparison.OrdinalIgnoreCase));

    /// <summary>O que o agente lê, no pedido da tarefa e nas instruções da IDE, sobre onde registrar uma decisão.</summary>
    public static string Guidance =>
        "Decisão que a equipe vai precisar lembrar (regra de negócio, escolha entre duas abordagens): registre-a na pasta de ADRs do projeto " +
        "(`docs/adr`, `adr` ou `docs/decisions`), no modelo dos arquivos que já existem; se o projeto não tiver uma, em " +
        $"`{HarnessNaming.Spock.DecisionsFolder}/AAAA-MM-DD-assunto.md`. Commite-a à parte do código; o Spock a lista no PR.";
}
