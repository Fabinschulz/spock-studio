using System.Text.Json;
using Mariliz.Application.Cloud;
using Mariliz.Application.Iac;

namespace Mariliz.Application.Context;

// Intenção infrastructure: o que a IDE pode saber da infraestrutura sem tocar a nuvem. As leituras que o projeto liberou aos agentes, a
// situação das conexões e o que a pessoa já fez no Spock (validação, plano, drift, aplicação). O pacote nunca roda ferramenta nem lê a
// conta: o resultado de cada operação é o que ficou gravado, com a data.
public sealed partial class ContextEngine
{
    private const int MaxCapabilitiesListed = 10;
    private const int MaxFoldersListed = 6;
    private const int MaxDriftListed = 5;
    private const int MaxIacError = 200;

    private IntentComposition Infrastructure(IntentScope s)
    {
        var items = new List<ContextItem>();
        var limitations = new List<string>();

        if (cloud is null)
            limitations.Add("As conexões cloud não estão disponíveis nesta sessão do motor.");
        else if (s.CloudLinks.Count > 0)
        {
            items.AddRange(s.CloudLinks.Select(CloudAccess));
            items.AddRange(Connections([], s.CloudLinks, 0, s.Now));
        }
        else
            limitations.Add("Nenhuma conexão cloud vinculada a este projeto.");

        Iac(s, items, limitations);
        return new IntentComposition(InfrastructureSections, items, limitations);
    }

    // O que o vínculo declara; o agente só lê o que está na lista, e só se o vínculo liberar agentes.
    private ContextItem CloudAccess(CloudProjectLink link)
    {
        var count = $"{link.Capabilities.Count} {(link.Capabilities.Count == 1 ? "leitura declarada" : "leituras declaradas")}";
        var text = link.AgentAccess
            ? $"{CloudName(link)} ({link.Provider}): agentes podem ler {count}{Listed(link.Capabilities)}."
            : $"{CloudName(link)} ({link.Provider}): agentes não leem; {count} no vínculo, nenhuma oferecida à IDE.";
        return Item("policies", text, "spock", link.Id, ContextClassifications.Declared, link.LinkedAt, ContextFreshness.Fresh);
    }

    private static string Listed(IReadOnlyList<string> capabilities)
    {
        if (capabilities.Count == 0) return "";
        var shown = capabilities.Order(StringComparer.Ordinal).Take(MaxCapabilitiesListed).ToList();
        return $": {string.Join(", ", shown)}{(capabilities.Count > shown.Count ? $" e mais {capabilities.Count - shown.Count}" : "")}";
    }

    private void Iac(IntentScope s, List<ContextItem> items, List<string> limitations)
    {
        if (sources?.IacLayout is not { } layoutOf || sources.IacHistory is not { } historyOf)
        {
            limitations.Add("O estado da infraestrutura como código não está disponível nesta montagem do motor.");
            return;
        }

        IacProjectLayout layout;
        IReadOnlyList<IacOperation> history;
        try
        {
            layout = layoutOf(s.ProjectId);
            history = historyOf(s.ProjectId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            limitations.Add("Não foi possível ler a infraestrutura como código agora.");
            s.Failures.Note();
            return;
        }

        if (layout.Folders.Count == 0 && history.Count == 0)
        {
            limitations.Add(s.CloudLinks.Count == 0
                ? "Este projeto não tem conexão cloud nem infraestrutura como código (pasta com arquivos .tf): nada de infraestrutura a informar."
                : "Nenhuma raiz de infraestrutura como código (pasta com arquivos .tf) nem operação registrada neste projeto.");
            return;
        }

        if (layout.Folders.Count > 0)
        {
            var folders = layout.Folders.Take(MaxFoldersListed).Select(Display).ToList();
            var more = layout.Folders.Count > folders.Count ? $" e mais {layout.Folders.Count - folders.Count}" : "";
            items.Add(Item("iac", $"Raiz {Display(layout.Root ?? "")}; {layout.Folders.Count} {(layout.Folders.Count == 1 ? "pasta" : "pastas")} com .tf: {string.Join(", ", folders)}{more}.",
                "iac", "iac.layout", ContextClassifications.Discovered, s.Now, ContextFreshness.Fresh));
        }
        items.Add(Item("iac",
            "Planejar, verificar drift e aplicar são ações da pessoa na tela Infraestrutura do Spock, com a aprovação dela; a IDE lê o resultado e valida a configuração (spock_iac_validate), e não aplica.",
            "spock", "iac.policy", ContextClassifications.Declared, s.Now, ContextFreshness.Fresh));

        // O histórico vem do mais recente para o mais antigo: a primeira de cada tipo é a última que a pessoa fez.
        if (history.FirstOrDefault(operation => operation.Kind == IacOperationKind.Plan) is { } plan)
            items.Add(Operation(plan, PlanText(plan, history, s.Now), AgeFreshness(plan.FinishedAt, s.Now, IacApplyPolicy.PlanLifetime)));
        if (history.FirstOrDefault(operation => operation.Kind == IacOperationKind.Drift) is { } drift)
            items.Add(Operation(drift, DriftText(drift), AgeFreshness(drift.FinishedAt, s.Now, IacFreshFor)));
        if (history.FirstOrDefault(operation => operation.Kind == IacOperationKind.Apply) is { } apply)
            items.Add(Operation(apply, ApplyText(apply), AgeFreshness(apply.FinishedAt, s.Now, IacFreshFor)));
        if (history.FirstOrDefault(operation => operation.Kind == IacOperationKind.Validate) is { } validate)
            items.Add(Operation(validate, ValidateText(validate), AgeFreshness(validate.FinishedAt, s.Now, IacFreshFor)));
        if (history.Count == 0)
            limitations.Add("Nenhuma operação de infraestrutura registrada: nada foi validado, planejado nem verificado pelo Spock.");

        limitations.Add("State, backend e travas: spock_iac_state; o plano inteiro: spock_iac_plan_summary; o drift: spock_iac_drift_summary. A leitura do state pode rodar git, por isso não entra aqui.");
    }

    private static ContextItem Operation(IacOperation operation, string text, string freshness) =>
        Item("iac", text, "iac", operation.Id, ContextClassifications.Calculated, operation.FinishedAt, freshness);

    private static string Reason(string? error) => string.IsNullOrWhiteSpace(error) ? "A ferramenta não deixou mensagem." : Quoted(error, MaxIacError);

    private static string Display(string folder) => folder.Length == 0 ? "raiz do projeto" : folder;

    private static string Head(string label, IacOperation operation)
    {
        var where = $"pasta {Display(operation.Folder ?? operation.Root)}{(operation.Workspace is { } workspace ? $", ambiente {Cleaned(workspace, 40)}" : "")}";
        return $"{label} {operation.Id} ({IacRuntimeService.NameOf(operation.Engine)} {operation.Version}, {where}) de {Stamp(operation.FinishedAt)}";
    }

    private static string PlanText(IacOperation plan, IReadOnlyList<IacOperation> history, DateTimeOffset now)
    {
        var head = Head("Plano", plan);
        if (plan.Status == IacOperationStatus.Failed) return $"{head}: falhou. {Reason(plan.Error)}";
        if (plan.Summary is not { } summary) return $"{head}: sem resumo gravado.";

        var findings = plan.Findings ?? [];
        var danger = findings.Count(finding => finding.Severity == IacFindingSeverity.Danger);
        var text = $"{head}: criar {summary.Create}, alterar {summary.Update}, substituir {summary.Replace}, destruir {summary.Delete}; " +
                   $"achados: {danger} {(danger == 1 ? "grave" : "graves")} e {findings.Count - danger} de atenção.";
        if (plan.AppliedBy is not null) return text + " Já foi aplicado.";
        if (IacApplyPolicy.Refusal(history, plan, now) is { } refusal) return text + $" O Spock não aplicaria agora: {Redacted(refusal.Message)}";
        var requirements = IacApplyPolicy.For(plan);
        return text + $" Aplicar exige a aprovação da pessoa na tela Infraestrutura (ela confirma o que será destruído ou substituído, {requirements.Destructive}, e os " +
               $"riscos graves, {requirements.Risks}; o plano vale até {Stamp(requirements.ExpiresAt)}). Agentes não aplicam.";
    }

    private static string DriftText(IacOperation drift)
    {
        var head = Head("Drift", drift);
        if (drift.Status == IacOperationStatus.Failed) return $"{head}: a verificação falhou. {Reason(drift.Error)}";
        var changed = drift.Drift ?? [];
        var unmanaged = drift.Unmanaged?.Count ?? 0;
        if (changed.Count == 0 && unmanaged == 0) return $"{head}: sem drift, a nuvem está como o state registra.";

        var shown = changed.Take(MaxDriftListed).Select(item => Cleaned(item.Address, 100)).ToList();
        var list = shown.Count == 0 ? "" : $": {string.Join(", ", shown)}{(changed.Count > shown.Count ? $" e mais {changed.Count - shown.Count}" : "")}";
        var outside = unmanaged > 0 ? $"; {unmanaged} na conta e fora do state" : "";
        return $"{head}: {changed.Count} {(changed.Count == 1 ? "recurso alterado ou apagado" : "recursos alterados ou apagados")} fora da ferramenta{list}{outside}.";
    }

    private static string ApplyText(IacOperation apply)
    {
        var head = Head("Aplicação", apply);
        if (apply.Status == IacOperationStatus.Failed) return $"{head}: falhou. {Reason(apply.Error)}";
        return apply.Apply switch
        {
            { Applied: true, Verified: true } => $"{head}: aplicada e verificada, o plano seguinte não tem mudanças.",
            { Applied: true } => $"{head}: aplicada, com pendências na verificação.",
            _ => $"{head}: não concluída."
        };
    }

    private static string ValidateText(IacOperation validate) =>
        validate.Status == IacOperationStatus.Succeeded
            ? $"{Head("Validação", validate)}: tudo válido e formatado."
            : $"{Head("Validação", validate)}: com problemas. {Reason(validate.Error)}";
}
