namespace Mariliz.Application.Analysis;

/// <summary>
/// O relatório de arquitetura gravado por revisão do grafo do índice. <paramref name="Version"/> é o formato do arquivo (<see cref="ArchitectureReportFormat.Version"/>) e
/// <paramref name="Fingerprint"/> o que mais entra na análise além da revisão (<see cref="ArchitectureFingerprint"/>): a mesma revisão com outro fingerprint não vale.
/// </summary>
public sealed record StoredArchitectureReport(int Version, int GraphRevision, string Fingerprint, ArchitectureReport Report);

public static class ArchitectureReportFormat
{
    /// <summary>Muda junto com qualquer campo do relatório que um arquivo antigo não saberia dizer: o arquivo de outra versão é ignorado, nunca lido pela metade.</summary>
    public const int Version = 1;
}

public interface IArchitectureReportStore
{
    // Nulo quando não há relatório gravado para a revisão, ele é de outra versão do formato ou está ilegível: nos três casos vale recalcular.
    StoredArchitectureReport? Read(string projectId, int graphRevision);

    // Pode lançar (disco cheio, pasta sem permissão): quem chama não deixa a falha quebrar a consulta.
    void Write(string projectId, StoredArchitectureReport stored);
}
