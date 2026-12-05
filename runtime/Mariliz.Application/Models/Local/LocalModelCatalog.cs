namespace Mariliz.Application.Models.Local;

public static class LocalModelCategories
{
    public const string Coding = "coding";
    public const string General = "general";
}

/// <param name="Ref">O nome do modelo no motor (Ollama): é o que vai na chamada e o que identifica o modelo em toda a pilha.</param>
/// <param name="SizeBytes">O que o download ocupa em disco.</param>
/// <param name="RamGb">A memória que o modelo pede para rodar sem sufocar o computador.</param>
public sealed record LocalModelSpec(string Ref, string Name, string Category, string Description, long SizeBytes, int RamGb);

// Catálogo fechado, como o de provedores: só estes nomes são instalados, escolhidos ou chamados, então nem uma pessoa nem um agente
// põe um nome qualquer num comando do motor. Trocar ou somar um modelo é mudar esta lista.
public static class LocalModelCatalog
{
    private const long Gb = 1_000_000_000;

    public static IReadOnlyList<LocalModelSpec> All { get; } =
    [
        new("qwen2.5-coder:1.5b", "Qwen 2.5 Coder 1.5B", LocalModelCategories.Coding,
            "Leve e rápido: explica trechos, escreve testes simples e revisa diffs curtos em máquinas com pouca memória.", 1 * Gb, 4),
        new("qwen2.5-coder:7b", "Qwen 2.5 Coder 7B", LocalModelCategories.Coding,
            "O equilíbrio para ler arquivos, gerar testes, propor refatorações pequenas e revisar código.", 47 * Gb / 10, 8),
        new("qwen2.5-coder:14b", "Qwen 2.5 Coder 14B", LocalModelCategories.Coding,
            "Mais forte para raciocínio de código e revisões maiores, quando a máquina tem memória de sobra.", 9 * Gb, 16),
        new("llama3.2:3b", "Llama 3.2 3B", LocalModelCategories.General,
            "Pequeno e ágil para resumir, reescrever e responder perguntas curtas.", 2 * Gb, 4),
        new("qwen3:4b", "Qwen 3 4B", LocalModelCategories.General,
            "Bom em instruções e raciocínio para o tamanho, em português inclusive.", 25 * Gb / 10, 6),
        new("qwen2.5:7b", "Qwen 2.5 7B", LocalModelCategories.General,
            "Respostas mais completas para análise de texto, planejamento e perguntas abertas.", 47 * Gb / 10, 8),
        new("llama3.1:8b", "Llama 3.1 8B", LocalModelCategories.General,
            "Generalista maduro, com contexto longo, para conversas e documentos.", 49 * Gb / 10, 8)
    ];

    public static LocalModelSpec? Find(string? modelRef) =>
        All.FirstOrDefault(spec => string.Equals(spec.Ref, modelRef, StringComparison.Ordinal));
}
