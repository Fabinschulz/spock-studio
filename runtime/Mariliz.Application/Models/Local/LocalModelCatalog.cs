namespace Mariliz.Application.Models.Local;

public static class LocalModelCategories
{
    public const string Coding = "coding";
    public const string General = "general";
}

/// <param name="Ref">O nome do modelo no motor: identifica o modelo em toda a pilha.</param>
/// <param name="SizeBytes">O que o download ocupa em disco (blob pinado).</param>
/// <param name="RamGb">A memória que o modelo pede para rodar sem sufocar o computador.</param>
/// <param name="Digest">SHA-256 do blob no registry Ollama; download só fecha se bater.</param>
/// <param name="ContextSize">Contexto pedido ao llama-server no perfil padrão.</param>
public sealed record LocalModelSpec(
    string Ref,
    string Name,
    string Category,
    string Description,
    long SizeBytes,
    int RamGb,
    string Digest,
    int ContextSize = 16384);

// Catálogo fechado: só estes nomes são instalados. Digest+tamanho pinados (mesmo critério do Kaivor / llama.cpp).
public static class LocalModelCatalog
{
    private const string Registry = "https://registry.ollama.ai";

    public static IReadOnlyList<LocalModelSpec> All { get; } =
    [
        new("qwen2.5-coder:1.5b", "Qwen 2.5 Coder 1.5B", LocalModelCategories.Coding,
            "Leve e rápido: explica trechos, escreve testes simples e revisa diffs curtos em máquinas com pouca memória.",
            986_048_576, 4, "29d8c98fa6b098e200069bfb88b9508dc3e85586d20cba59f8dda9a808165104"),
        new("qwen2.5-coder:7b", "Qwen 2.5 Coder 7B", LocalModelCategories.Coding,
            "O equilíbrio para ler arquivos, gerar testes, propor refatorações pequenas e revisar código.",
            4_683_074_048, 8, "60e05f2100071479f596b964f89f510f057ce397ea22f2833a0cfe029bfc2463"),
        new("qwen2.5-coder:14b", "Qwen 2.5 Coder 14B", LocalModelCategories.Coding,
            "Mais forte para raciocínio de código e revisões maiores, quando a máquina tem memória de sobra.",
            8_988_118_784, 16, "ac9bc7a69dab38da1c790838955f1293420b55ab555ef6b4615efa1c1507b1ed"),
        new("qwen3-coder:30b", "Qwen 3 Coder 30B", LocalModelCategories.Coding,
            "Agente de código com 30B (3B ativos por vez): tarefas longas no projeto quando há muita memória.",
            18_556_688_736, 32, "1194192cf2a187eb02722edcc3f77b11d21f537048ce04b67ccf8ba78863006a"),
        new("llama3.2:3b", "Llama 3.2 3B", LocalModelCategories.General,
            "Pequeno e ágil para resumir, reescrever e responder perguntas curtas.",
            2_019_377_376, 6, "dde5aa3fc5ffc17176b5e8bdc82f587b24b2678c6c66101bf7da77af9f7ccdff"),
        new("qwen3:4b", "Qwen 3 4B", LocalModelCategories.General,
            "Bom em instruções e raciocínio para o tamanho, em português inclusive.",
            2_497_280_480, 6, "3e4cb14174460404e7a233e531675303b2fbf7749c02f91864fe311ab6344e4f"),
        new("qwen2.5:7b", "Qwen 2.5 7B", LocalModelCategories.General,
            "Respostas mais completas para análise de texto, planejamento e perguntas abertas.",
            4_683_073_952, 8, "2bada8a7450677000f678be90653b85d364de7db25eb5ea54136ada5f3933730"),
        new("llama3.1:8b", "Llama 3.1 8B", LocalModelCategories.General,
            "Generalista maduro, com contexto longo, para conversas e documentos.",
            4_920_738_944, 10, "667b0c1932bc6ffc593ed1d03f895bf2dc8dc6df21db3042284a6f4416b06a29"),
        new("qwen3.5:9b", "Qwen 3.5 9B", LocalModelCategories.General,
            "Equilíbrio geral: raciocina antes de responder e escreve bem em português.",
            5_629_109_120, 12, "02d45dc1cf451ba2475ac33b301c2dd8f985abe4c182ce04a1f2f5bf0260278d"),
        new("gemma4:12b", "Gemma 4 12B", LocalModelCategories.General,
            "Código e raciocínio geral com respostas mais elaboradas, para máquinas com 16 GB ou mais.",
            7_381_383_680, 16, "bb722270d54346adc198f213851dbe0207e87c3ecf2a0aff4d92262726215391")
    ];

    public static LocalModelSpec? Find(string? modelRef) =>
        All.FirstOrDefault(spec => string.Equals(spec.Ref, modelRef, StringComparison.Ordinal));

    public static Uri BlobUrl(LocalModelSpec spec)
    {
        var name = spec.Ref[..spec.Ref.IndexOf(':')];
        return new Uri($"{Registry}/v2/library/{Uri.EscapeDataString(name)}/blobs/sha256:{spec.Digest}");
    }

    public static string FileName(string modelRef) =>
        modelRef.Replace(':', '_').Replace('/', '_') + ".gguf";
}
