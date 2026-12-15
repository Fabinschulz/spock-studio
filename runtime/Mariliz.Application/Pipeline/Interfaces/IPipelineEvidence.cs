namespace Mariliz.Application.Pipeline;

/// <summary>Lê o que o Spock já guarda e devolve como artefato do ciclo. Só lê: nenhum adaptador cria, altera ou apaga registro de outro domínio.</summary>
public interface IPipelineEvidence
{
    Task<PipelineEvidence> ReadAsync(PipelineTask task, string source, EvidenceQuery query, CancellationToken ct);
}
