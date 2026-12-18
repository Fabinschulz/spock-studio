using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Audit;

public sealed partial class ProjectAuditService
{
    // As entradas de auditoria sobre a avaliação e a revisão de qualidade.
    private static IEnumerable<AuditEntry> DescribeQuality(AuditRecord record, Dictionary<string, (bool Feeds, string Kinds, bool Tracks)> state, Dictionary<string, string> names)
    {
        var d = record.Detail;
        var integrationId = Text(d, "integrationId");
        var resource = Clean(Text(d, "resource"));
        AuditEntry Entry(string suffix, string category, string title, string detail) =>
            new($"audit:{record.Line}{suffix}", record.At, category, title, detail, AuditSources.Audit, null, record.Line);

        switch (record.Action)
        {
            case AuditActions.QualityReviewed:
                yield return Entry("", AuditCategories.Read, "Alterações revisadas pelo Spock",
                    $"Revisão de {ReviewModeLabel(Text(d, "mode"))}: {Clean(Text(d, "verdict"))}; {Count(Count(d, "files"), "arquivo", "arquivos")} e {Count(Count(d, "findings"), "achado", "achados")}. Só leitura: nada no projeto foi alterado.{SentPackages(d)}");
                break;
            case AuditActions.QualityFindingDecided:
                yield return Entry("", AuditCategories.Decision, "Decisão sobre um achado da revisão",
                    $"{DecisionLabel(Text(d, "decision"))} ({Clean(Text(d, "ruleId"))}). A justificativa fica só neste computador, junto da revisão.");
                break;
            case AuditActions.QualityDeliveryDecided:
                yield return Entry("", AuditCategories.Decision, Text(d, "decision") == "approved" ? "Entrega aprovada pela pessoa" : "Entrega recusada pela pessoa",
                    "Assinatura humana sobre o relatório da revisão; o veredito do motor não muda.");
                break;
            case AuditActions.QualityCheckAuthorized:
                yield return Entry("", AuditCategories.Decision, "Verificação do projeto autorizada para o agente",
                    $"{Clean(Text(d, "kind"))}: {Clean(Text(d, "command"))}. Vale até a pessoa revogar ou o comando mudar no manifesto do projeto.");
                break;
            case AuditActions.QualityCheckRevoked:
                yield return Entry("", AuditCategories.Decision, "Autorização de verificação do projeto revogada", $"{Clean(Text(d, "kind"))}: {Clean(Text(d, "command"))}.");
                break;
            case AuditActions.QualityCheckRun:
                yield return Entry("", AuditCategories.Change, "Verificação do projeto executada pelo Spock a pedido da IDE",
                    $"{Clean(Text(d, "kind"))}: {Clean(Text(d, "states"))}. O comando é o que a pessoa autorizou; o resultado é o do processo que o Spock iniciou.");
                break;
            case AuditActions.QualityAssessmentCreated:
            case AuditActions.QualityAssessmentChecked:
                yield return Entry("", AuditCategories.Read, record.Action == AuditActions.QualityAssessmentCreated ? "Avaliação do sistema criada" : "Ambiente da avaliação conferido de novo",
                    $"Ambiente {AssessmentKindLabel(Text(d, "kind"))}, {Count(Count(d, "origins"), "origem permitida", "origens permitidas")}. " +
                    (Text(d, "problem").Length > 0 ? $"A conferência parou em {Clean(Text(d, "problem"))}." : "A aplicação respondeu.") +
                    " Só leitura de cabeçalhos: nada foi enviado nem alterado na aplicação.");
                break;
            case AuditActions.QualityAssessmentCredentialsSet:
                yield return Entry("", AuditCategories.Credential, "Credenciais de teste informadas para uma avaliação",
                    "Ficam só na memória do Spock enquanto a avaliação está aberta: não são gravadas em disco e não podem ser recuperadas depois.");
                break;
            case AuditActions.QualityAssessmentCredentialsDiscarded:
                yield return Entry("", AuditCategories.Credential, "Credenciais de teste descartadas", "A pessoa pediu o descarte antes do fim da avaliação.");
                break;
            case AuditActions.QualityAssessmentCancelled:
                yield return Entry("", AuditCategories.Decision, "Avaliação do sistema cancelada", "As credenciais de teste que estivessem na memória foram descartadas.");
                break;
            case AuditActions.QualityAssessmentPlanSet:
                yield return Entry("", AuditCategories.Decision, "Plano de testes registrado na avaliação",
                    $"{Count(Count(d, "scenarios"), "cenário", "cenários")}, plano {Clean(Text(d, "planHash"))}. O plano não leva senha: a credencial entra só por referência.");
                break;
            case AuditActions.QualityAssessmentSurfaceScanned:
                yield return Entry("", AuditCategories.Read, "Rotas e telas lidas do código para a avaliação",
                    $"{Count(d, "pages")} telas, {Count(d, "endpoints")} endpoints, {Count(d, "unresolved")} não resolvidos, em {Count(Count(d, "filesRead"), "arquivo", "arquivos")}. Só leitura: nada foi executado nem alterado no projeto.");
                break;
            case AuditActions.QualityAssessmentSurfaceObserved:
                yield return Entry("", AuditCategories.Read, "Aplicação aberta lida para o mapa da avaliação",
                    $"{Count(Count(d, "pages"), "página", "páginas")} abertas, {Count(Count(d, "brokenLinks"), "link quebrado", "links quebrados")}. Só leitura: o Spock seguiu links, sem clicar em botão, digitar nem escrever.");
                break;
            case AuditActions.QualityAssessmentPlanApproved:
                yield return Entry("", AuditCategories.Decision, "Plano de testes aprovado pela pessoa",
                    $"Versão {Count(d, "version")}, plano {Clean(Text(d, "planHash"))}, {Count(Count(d, "scenarios"), "cenário", "cenários")}. A versão fica guardada como foi aprovada: um plano alterado depois pede nova aprovação.");
                break;
            case AuditActions.QualityAssessmentRunStarted:
                yield return Entry("", AuditCategories.Change, "Execução de testes no navegador iniciada",
                    $"Plano {Clean(Text(d, "planHash"))}, execução {Clean(Text(d, "runId"))}. O Spock executa só o plano aprovado, nas origens listadas, e barra escrita que o cenário não declarou.");
                break;
            case AuditActions.QualityAssessmentRunFinished:
                yield return Entry("", AuditCategories.Read, "Execução de testes no navegador terminou",
                    $"Estado {Clean(Text(d, "state"))}: {Count(d, "passed")} aprovados, {Count(d, "failed")} reprovados, {Count(d, "blocked")} bloqueados, {Count(d, "inconclusive")} inconclusivos, {Count(d, "notRun")} não executados. As credenciais de teste foram descartadas.");
                break;
            case AuditActions.QualityAssessmentRunPaused:
                yield return Entry("", AuditCategories.Change, "Execução de testes pausada pela pessoa",
                    $"Execução {Clean(Text(d, "runId"))}. O passo que estava rodando termina e o seguinte espera; o tempo parado não conta nos prazos.");
                break;
            case AuditActions.QualityPackageExported:
                yield return Entry("", AuditCategories.Change, "Pacote da avaliação salvo em Downloads",
                    $"{Count(Count(d, "files"), "arquivo", "arquivos")}, {Count(Count(d, "omitted"), "fora do pacote", "fora do pacote")}. O pacote fica só neste computador, até a pessoa mandá-lo a alguém.");
                break;
            case AuditActions.QualityEvidenceCommented:
                yield return Entry("", AuditCategories.Change, "Comentário sobre uma evidência da avaliação", "O texto fica só neste computador e passa pela redação de segredos antes de gravar.");
                break;
            case AuditActions.QualityAssessmentRunResumed:
                yield return Entry("", AuditCategories.Change, "Execução de testes retomada pela pessoa", $"Execução {Clean(Text(d, "runId"))}.");
                break;
            case AuditActions.QualityPublicationConfirmed:
                yield return Entry("", AuditCategories.Decision, "Publicação no Jira confirmada pela pessoa",
                    $"{Count(Count(d, "items"), "item", "itens")} e {Count(Count(d, "images"), "imagem", "imagens")} em {Clean(Text(d, "site"))}, prévia {Clean(Text(d, "previewHash"))}. A confirmação vale só para esta prévia.");
                break;
            case AuditActions.QualityPublicationFinished:
                var published = d["sent"] is JsonArray sent ? sent.OfType<JsonObject>().ToList() : [];
                var keys = string.Join(", ", published.Select(item => Clean(Text(item, "key"))).Where(key => key.Length > 0));
                yield return Entry("", AuditCategories.Change, "Resultado da avaliação publicado no Jira",
                    $"Estado {Clean(Text(d, "state"))} em {Clean(Text(d, "site"))}: {Count(published.Count, "item publicado", "itens publicados")}{(keys.Length > 0 ? " (" + keys + ")" : "")}, {Count(Count(d, "failed"), "não enviado", "não enviados")}.");
                break;
            case AuditActions.QualityAssessmentRemoved:
                yield return Entry("", AuditCategories.Decision, "Avaliação do sistema apagada", "O registro e as evidências dela foram apagados deste computador.");
                break;
            case AuditActions.QualityDataTargetSet:
                yield return Entry("", AuditCategories.Decision, "Banco marcado como de teste para uma avaliação",
                    $"Banco {Clean(Text(d, "connectionId"))}, isolamento {Clean(Text(d, "isolation"))}. A partir daqui o Spock pode inserir linhas neste banco, só pelo plano de dados que a pessoa aprovar.");
                break;
            case AuditActions.QualityDataTargetCleared:
                yield return Entry("", AuditCategories.Decision, "Banco de teste desmarcado na avaliação", "O plano de dados e a credencial de escrita dela foram descartados.");
                break;
            case AuditActions.QualityDataCredentialsSet:
                yield return Entry("", AuditCategories.Credential, "Credencial de escrita do banco de teste informada",
                    "Fica só na memória do Spock, separada da senha de leitura do banco: não é gravada em disco e não pode ser recuperada depois.");
                break;
            case AuditActions.QualityDataCredentialsDiscarded:
                yield return Entry("", AuditCategories.Credential, "Credencial de escrita do banco de teste descartada", "Motivo: " + Clean(Text(d, "reason")) + ".");
                break;
            case AuditActions.QualityDataPlanSet:
                yield return Entry("", AuditCategories.Decision, "Plano de dados de teste registrado",
                    $"{Count(Count(d, "operations"), "operação", "operações")}, plano {Clean(Text(d, "planHash"))}. O plano só insere linhas; nenhum valor de coluna vai para esta trilha.");
                break;
            case AuditActions.QualityDataPrepared:
                yield return Entry("", AuditCategories.Change, "Dados de teste criados no banco de teste",
                    $"{Count(Count(d, "created"), "linha criada", "linhas criadas")} de {Count(d, "planned")} previstas" +
                    (Text(d, "code").Length > 0 ? $"; a preparação parou em {Clean(Text(d, "code"))}" : "") + ". Cada linha ficou no inventário, para a limpeza apagar só elas.");
                break;
            case AuditActions.QualityDataCleaned:
                yield return Entry("", AuditCategories.Change, "Dados de teste apagados do banco de teste",
                    $"{Count(Count(d, "cleaned"), "linha apagada", "linhas apagadas")}, {Count(d, "remaining")} ainda no banco" +
                    (Text(d, "code").Length > 0 ? $" ({Clean(Text(d, "code"))})" : "") + ". Só as linhas do inventário foram tocadas.");
                break;
            default:
                yield return Entry("", AuditCategories.Change, $"Operação registrada: {Clean(record.Action)}", "");
                break;
        }
    }
}
