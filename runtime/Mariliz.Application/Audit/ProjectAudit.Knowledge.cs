using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Audit;

public sealed partial class ProjectAuditService
{
    // As entradas de auditoria sobre decisões e conhecimento.
    private static IEnumerable<AuditEntry> DescribeKnowledge(AuditRecord record, Dictionary<string, (bool Feeds, string Kinds, bool Tracks)> state, Dictionary<string, string> names)
    {
        var d = record.Detail;
        var integrationId = Text(d, "integrationId");
        var resource = Clean(Text(d, "resource"));
        AuditEntry Entry(string suffix, string category, string title, string detail) =>
            new($"audit:{record.Line}{suffix}", record.At, category, title, detail, AuditSources.Audit, null, record.Line);

        switch (record.Action)
        {
            case AuditActions.DecisionRecorded:
                yield return Entry("", AuditCategories.Decision, "Decisão gerencial registrada",
                    $"{Count(Count(d, "facts"), "fato do momento", "fatos do momento")} e {Count(Count(d, "runs"), "execução relacionada", "execuções relacionadas")}." + (Flag(d, "redacted") ? " Houve redação de segredo no texto." : ""));
                break;
            case AuditActions.KnowledgeProposed:
                yield return Entry("", AuditCategories.Decision, "Conhecimento proposto como candidato",
                    $"Origem: {Clean(Text(d, "source"))}; {Count(Count(d, "conflicts"), "conflito", "conflitos")}. Um candidato não entra no contexto até uma pessoa aprovar.");
                break;
            case AuditActions.KnowledgeApproved:
                yield return Entry("", AuditCategories.Decision, "Conhecimento aprovado por uma pessoa",
                    "Passa a valer no contexto do projeto." + (Text(d, "supersedes").Length > 0 ? " Substituiu um conhecimento anterior." : "") + (Flag(d, "edited") ? " O texto foi editado na aprovação." : ""));
                break;
            case AuditActions.KnowledgeRejected:
                yield return Entry("", AuditCategories.Decision, "Candidato de conhecimento recusado", "O candidato ficou guardado, fora do contexto.");
                break;
            case AuditActions.KnowledgeInvalidated:
                yield return Entry("", AuditCategories.Decision, "Conhecimento invalidado por uma pessoa", "Saiu do contexto do projeto e continua guardado.");
                break;
            case AuditActions.KnowledgePublished:
                yield return Entry("", AuditCategories.Decision, "Conhecimento gravado no repositório",
                    "Uma pessoa aprovou a gravação de um arquivo em .spock/knowledge. Ele viaja com o clone e continua sujeito à revisão do repositório.");
                break;
            case AuditActions.KnowledgeUnpublished:
                yield return Entry("", AuditCategories.Decision, "Conhecimento retirado do repositório", "O arquivo foi apagado; o registro do conhecimento continua guardado.");
                break;
            case AuditActions.KnowledgeImported:
                yield return Entry("", AuditCategories.Decision, "Conhecimento do repositório trazido como candidato",
                    $"{Count(Count(d, "proposed"), "arquivo virou candidato", "arquivos viraram candidatos")}. Um candidato não entra no contexto até uma pessoa aprovar.");
                break;
            case AuditActions.SharedKnowledgePromoted:
                yield return Entry("", AuditCategories.Decision, "Conhecimento do projeto promovido à biblioteca",
                    "Passou a valer, como referência, nos outros projetos seus da mesma stack que ligaram o consumo.");
                break;
            case AuditActions.SharedKnowledgeDemoted:
                yield return Entry("", AuditCategories.Decision, "Conhecimento da biblioteca despromovido",
                    "Sai do contexto de todos os projetos na próxima atualização do índice e continua guardado.");
                break;
            case AuditActions.SharedKnowledgeConsumption:
                yield return Entry("", AuditCategories.Context, Flag(d, "enabled") ? "Projeto passou a usar a biblioteca compartilhada" : "Projeto deixou de usar a biblioteca compartilhada",
                    Flag(d, "enabled") ? "Conhecimento promovido de outros projetos seus, da mesma stack, entra como referência." : "O conhecimento compartilhado sai do contexto na próxima atualização do índice.");
                break;
            case AuditActions.SharedKnowledgeRead:
                yield return Entry("", AuditCategories.Context, "Conhecimento compartilhado entregue ao contexto",
                    "Um conhecimento promovido de outro projeto seu foi lido por uma busca neste projeto, como referência.");
                break;
            default:
                yield return Entry("", AuditCategories.Change, $"Operação registrada: {Clean(record.Action)}", "");
                break;
        }
    }
}
