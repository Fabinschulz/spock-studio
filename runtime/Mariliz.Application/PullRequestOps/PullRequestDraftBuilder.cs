using System.Globalization;
using System.Text;
using Mariliz.Application.Context;
using Mariliz.Application.Integrations;
using Mariliz.Application.Intelligence;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Delivery;

namespace Mariliz.Application.PullRequestOps;

/// <summary>
/// O rascunho do título e do corpo do pull request, feito só do que o Spock já sabe e por regra, sem modelo: a chave e o título da tarefa, os arquivos que a
/// branch mudou (nomes e contagens, nunca o conteúdo), e o que cada passo do ciclo registrou. Cada afirmação diz de onde vem: "observado pelo Spock" é o que o
/// motor leu (<see cref="ArtifactBasis.Observed"/>); "declarado" é o que o agente ou a pessoa afirmou e o motor não conferiu. O que não existe aparece como
/// "não informado" ou "não verificado pelo Spock", nunca como texto de preenchimento. É um ponto de partida: a pessoa edita antes de confirmar.
/// </summary>
public static class PullRequestDraftBuilder
{
    // Cada seção tem teto próprio para o corpo todo caber no limite do provedor, mesmo numa mudança grande.
    private const int MaxFilesListed = 12;
    private const int MaxSourcesListed = 10;
    private const int MaxOmissionsListed = 8;
    private const int MaxAreas = 6;
    private const int MaxLine = 240;
    private const string Truncation = "\n\n_O texto passou do limite do provedor e foi cortado aqui._";

    private static readonly (string Kind, string Label)[] Evidence =
    [
        (ArtifactKinds.PlanApproval, "Plano aprovado"),
        (ArtifactKinds.ContextPackage, "Contexto entregue ao agente"),
        (ArtifactKinds.ReviewReport, "Revisão de código"),
        (ArtifactKinds.TestReport, "Testes"),
        (ArtifactKinds.JudgeVerdict, "Juízes"),
        (ArtifactKinds.EvalReport, "Evals"),
        (ArtifactKinds.DeliveryEvaluation, "Avaliação da entrega pelo Spock")
    ];

    public static (string Title, string Body) Build(PipelineTask? task, string? ticketTitle, string head, IntelligenceCarry? intelligence = null,
        PullRequestDraftSources? sources = null, string? targetBranch = null)
    {
        sources ??= new PullRequestDraftSources();
        var key = task?.Key;
        var summary = Clean(ticketTitle) ?? HumanBranch(head);
        var title = Clip(key is null ? summary : $"{key}: {summary}", PrLimits.MaxTitleChars);

        var body = new StringBuilder();
        if (key is not null) body.Append("## Tarefa\n\n").Append(key).Append(ticketTitle is null ? "" : " - " + Clean(ticketTitle)).Append("\n\n");
        AppendChanges(body, sources.Changes, targetBranch);
        if (IntelligenceNarrative.PullRequestSection(intelligence, sources.CreatedIntelligence) is { } section) body.Append(section).Append('\n');

        if (task is not null)
        {
            AppendTests(body, task, sources);
            AppendReview(body, task, sources);
            AppendContext(body, task, sources);
        }
        AppendIntelligence(body, task, intelligence, sources);
        AppendRisks(body, task, sources);
        if (task is not null) AppendEvidence(body, task);

        body.Append("---\n_Rascunho gerado pelo Spock, por regra e sem modelo, a partir do que o ciclo da tarefa registrou; revisado e enviado por uma pessoa._");
        return (title, Fit(body.ToString()));
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // O que muda
    // ------------------------------------------------------------------------------------------------------------------------------

    private static void AppendChanges(StringBuilder body, DraftChanges? changes, string? targetBranch)
    {
        body.Append("## O que muda\n\n");
        if (targetBranch is not null) body.Append($"Branch de destino: `{Inline(targetBranch)}`, a base escolhida para esta tarefa.\n\n");
        if (changes is null)
        {
            body.Append("Não informado: o Spock não conseguiu ler os arquivos que esta branch muda (sem ambiente da tarefa pronto ou sem o git). Descreva a mudança com as suas palavras.\n\n");
            return;
        }

        var baseName = Inline(changes.Base);
        if (changes.Files.Count == 0)
        {
            body.Append($"Nenhum arquivo difere de `{baseName}`: não há mudança commitada na branch.\n\n");
            return;
        }

        var created = changes.Files.Where(file => file.Status is FileStatuses.Added or FileStatuses.Untracked).ToList();
        var modified = changes.Files.Where(file => file.Status == FileStatuses.Modified).ToList();
        var removed = changes.Files.Where(file => file.Status == FileStatuses.Deleted).ToList();
        var renamed = changes.Files.Where(file => file.Status == FileStatuses.Renamed).ToList();
        var other = changes.Files.Count - created.Count - modified.Count - removed.Count - renamed.Count;

        var counts = new List<string>();
        if (created.Count > 0) counts.Add($"{created.Count} criado(s)");
        if (modified.Count > 0) counts.Add($"{modified.Count} modificado(s)");
        if (removed.Count > 0) counts.Add($"{removed.Count} removido(s)");
        if (renamed.Count > 0) counts.Add($"{renamed.Count} renomeado(s)");
        if (other > 0) counts.Add($"{other} de outro tipo");
        var added = changes.Files.Sum(file => file.Added);
        var deleted = changes.Files.Sum(file => file.Removed);

        body.Append($"{changes.Files.Count} arquivo(s) em relação a `{baseName}`: {string.Join(", ", counts)}; +{added.ToString(CultureInfo.InvariantCulture)} e -{deleted.ToString(CultureInfo.InvariantCulture)} linhas. ")
            .Append("Lido do git pelo Spock; só nomes e contagens, nenhum conteúdo de arquivo.\n\n");

        var areas = changes.Files.GroupBy(file => AreaOf(file.Path)).OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal).ToList();
        body.Append("Áreas tocadas: ")
            .Append(string.Join(", ", areas.Take(MaxAreas).Select(group => $"`{group.Key}` ({group.Count()})")))
            .Append(areas.Count > MaxAreas ? $" e mais {areas.Count - MaxAreas}" : "").Append("\n\n");

        AppendFiles(body, "Criados", created.Select(file => $"`{Inline(file.Path)}`"));
        AppendFiles(body, "Modificados", modified.Select(file => $"`{Inline(file.Path)}`"));
        AppendFiles(body, "Removidos", removed.Select(file => $"`{Inline(file.Path)}`"));
        AppendFiles(body, "Renomeados", renamed.Select(file => $"`{Inline(file.OldPath ?? "?")}` → `{Inline(file.Path)}`"));
        if (changes.Truncated) body.Append("\nO git leu só parte da alteração (arquivos ou diff demais): a lista acima está incompleta.\n");
        body.Append('\n');
    }

    private static void AppendFiles(StringBuilder body, string label, IEnumerable<string> entries)
    {
        var list = entries.ToList();
        if (list.Count == 0) return;
        body.Append("- ").Append(label).Append(": ").Append(string.Join(", ", list.Take(MaxFilesListed)))
            .Append(list.Count > MaxFilesListed ? $" e mais {list.Count - MaxFilesListed}" : "").Append('\n');
    }

    private static string AreaOf(string path)
    {
        var cut = path.IndexOf('/');
        return cut < 0 ? "(raiz)" : Inline(path[..cut]);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Testes
    // ------------------------------------------------------------------------------------------------------------------------------

    private static void AppendTests(StringBuilder body, PipelineTask task, PullRequestDraftSources sources)
    {
        body.Append("## Testes\n\n");
        var artifact = PipelineGuard.LatestOf(task, ArtifactKinds.TestReport);
        if (artifact is null)
        {
            body.Append("Não verificado pelo Spock: nenhum resultado de testes foi registrado para esta tarefa.\n\n");
            return;
        }
        if (artifact.Basis != ArtifactBasis.Observed)
        {
            body.Append($"{Origin(artifact)}; o Spock não observou a execução: {Facts(artifact)}.\n\n");
            return;
        }

        var runs = IntFact(artifact, "runs");
        var failed = IntFact(artifact, "failed");
        if (runs is null || failed is null)
        {
            body.Append($"Observado pelo Spock: {Facts(artifact)}.\n\n");
            return;
        }

        body.Append($"Observado pelo Spock: {runs} execução(ões) de teste, {Math.Max(0, runs.Value - failed.Value)} aprovada(s) e {failed} falha(s); resultado {(failed > 0 ? "com falha" : "aprovado")}.\n");
        if (sources.ReviewOf(artifact) is { } review)
        {
            foreach (var gate in (review.Gates ?? []).Where(gate => gate.Kind == GateKinds.Test && (gate.State is GateStates.Passed or GateStates.Failed)).OrderBy(gate => gate.Id, StringComparer.Ordinal))
                body.Append($"- {Inline(gate.Tool)}: {(gate.State == GateStates.Passed ? "passou" : "falhou")}" + (gate.ExitCode is { } code ? $" (código de saída {code})" : "") + "\n");
        }
        body.Append('\n');
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Revisão e juízes
    // ------------------------------------------------------------------------------------------------------------------------------

    private static void AppendReview(StringBuilder body, PipelineTask task, PullRequestDraftSources sources)
    {
        body.Append("## Revisão e juízes\n\n");
        var review = PipelineGuard.LatestOf(task, ArtifactKinds.ReviewReport);
        var judges = PipelineGuard.LatestOf(task, ArtifactKinds.JudgeVerdict);
        if (review is null && judges is null)
        {
            body.Append("Não verificado pelo Spock: nenhuma revisão de código nem parecer de juízes foi registrado para esta tarefa.\n\n");
            return;
        }

        if (review is not null)
        {
            var record = sources.ReviewOf(review);
            if (record is null)
                body.Append($"- Revisão de código: {Origin(review)}{(review.Basis == ArtifactBasis.Observed ? "" : "; o Spock não conferiu")}: {Facts(review)}.\n");
            else
                body.Append($"- Revisão de código `{Inline(record.Id)}`, observada pelo Spock: {Verdict(record.Verdict)}; {record.Counts.Findings} achado(s), {record.Counts.Confirmed} confirmado(s) e {record.Counts.NeedsCheck} a conferir"
                    + (record.HeadCommit is { Length: >= 7 } commit ? $"; sobre o commit `{commit[..7]}`" : "") + ".\n");
        }
        else
        {
            body.Append("- Revisão de código: não verificado pelo Spock (só o parecer dos juízes foi registrado).\n");
        }

        if (judges is null)
        {
            body.Append("- Juízes: não verificado pelo Spock.\n\n");
            return;
        }

        var judgeRecord = sources.ReviewOf(judges);
        if (judgeRecord is null)
        {
            body.Append($"- Juízes: {Origin(judges)}{(judges.Basis == ArtifactBasis.Observed ? "" : "; o Spock não conferiu")}: {Facts(judges)}.\n\n");
            return;
        }

        body.Append("- Juízes, observados pelo Spock:\n");
        foreach (var judge in judgeRecord.Judges.OrderBy(item => item.Id, StringComparer.Ordinal))
        {
            body.Append($"  - **{Inline(judge.Name)}** ({(judge.Deterministic ? "regra do Spock" : "modelo de IA")}): {Verdict(judge.Verdict)}");
            if (judge.Reason.Length > 0) body.Append(" - ").Append(Inline(judge.Reason, MaxLine));
            body.Append('\n');
            if (judge.Criteria.Count > 0) body.Append("    Critérios: ").Append(string.Join("; ", judge.Criteria.Take(5).Select(criterion => Inline(criterion, MaxLine)))).Append('\n');
        }
        body.Append('\n');
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Contexto usado
    // ------------------------------------------------------------------------------------------------------------------------------

    private static void AppendContext(StringBuilder body, PipelineTask task, PullRequestDraftSources sources)
    {
        body.Append("## Contexto usado\n\n");
        var artifact = PipelineGuard.LatestOf(task, ArtifactKinds.ContextPackage);
        if (artifact is null)
        {
            body.Append("Não informado: nenhuma entrega de contexto foi registrada para esta tarefa.\n\n");
            return;
        }
        if (artifact.Basis != ArtifactBasis.Observed || sources.Delivery is not { } delivery || delivery.Id != artifact.Ref)
        {
            body.Append(artifact.Basis == ArtifactBasis.Observed
                ? $"Entrega `{Inline(artifact.Ref)}` registrada pelo Spock, mas o registro dela não pôde ser lido agora: {Facts(artifact)}.\n\n"
                : $"{Origin(artifact)}; o Spock não confirma o que foi entregue: {Facts(artifact)}.\n\n");
            return;
        }

        var bySection = delivery.Sources.GroupBy(item => item.Section).OrderBy(group => group.Key, StringComparer.Ordinal).Select(group => $"{SectionLabel(group.Key)} ({group.Count()})");
        body.Append($"Entrega `{Inline(delivery.Id)}`, observada pelo Spock: {delivery.Sources.Count} fonte(s) entregue(s) ao agente"
            + (delivery.Sources.Count > 0 ? $" - {string.Join(", ", bySection)}" : "") + $"; {delivery.UsedTokens} de {delivery.BudgetTokens} tokens do orçamento.\n");
        foreach (var source in delivery.Sources.Take(MaxSourcesListed)) body.Append($"- {SectionLabel(source.Section)}: `{Inline(source.Ref)}`\n");
        if (delivery.Sources.Count > MaxSourcesListed) body.Append($"- e mais {delivery.Sources.Count - MaxSourcesListed} fonte(s)\n");

        var omitted = delivery.OmittedItems ?? [];
        if (omitted.Count > 0)
        {
            body.Append("\nFicou de fora do contexto:\n");
            foreach (var item in omitted.Take(MaxOmissionsListed)) body.Append($"- {SectionLabel(item.Section)} `{Inline(item.Ref)}`: {Inline(item.Reason, MaxLine)}\n");
            if (omitted.Count > MaxOmissionsListed) body.Append($"- e mais {omitted.Count - MaxOmissionsListed} item(ns)\n");
        }
        else if (delivery.Omitted > 0)
        {
            body.Append($"\n{delivery.Omitted} item(ns) ficaram de fora do contexto pelo orçamento (o registro não guarda qual nem o motivo de cada um).\n");
        }
        body.Append('\n');
    }

    private static string SectionLabel(string section) => section switch
    {
        "evidence" => "evidência do projeto",
        "knowledge" => "conhecimento",
        "decisions" => "decisão",
        _ => Inline(section)
    };

    // ------------------------------------------------------------------------------------------------------------------------------
    // Ativos de inteligência
    // ------------------------------------------------------------------------------------------------------------------------------

    // Só o que o motor prova: o que ele gravou na branch (registro do preparo) e o que entregou ao agente (registro da entrega). O que o agente leu ou chamou
    // por conta própria (regras, skills, ferramentas MCP) o Spock não rastreia hoje, e o texto diz isso em vez de listar.
    private static void AppendIntelligence(StringBuilder body, PipelineTask? task, IntelligenceCarry? carry, PullRequestDraftSources sources)
    {
        body.Append("## Ativos de inteligência usados na tarefa\n\n");
        var lines = new List<string>();

        if (carry is null || carry.State == CarryStates.NotApplied)
        {
            lines.Add("Gravados na branch pelo Spock: não informado (sem registro do preparo, ou o projeto não tem o Harness aplicado).");
        }
        else
        {
            var perCategory = carry.Items.Where(item => item.Action is CarryActions.Carry or CarryActions.Update)
                .GroupBy(item => item.Category).OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => $"{CategoryLabel(group.Key)} ({group.Count()})").ToList();
            lines.Add(perCategory.Count == 0
                ? "Gravados na branch pelo Spock: nenhum arquivo novo" + (carry.Counts.Reused > 0 ? $"; {carry.Counts.Reused} já estavam na base." : ".")
                : $"Gravados na branch pelo Spock (registro do preparo): {string.Join(", ", perCategory)}.");
        }

        if (sources.CreatedIntelligence is { HasContent: true } created)
        {
            var counts = created.Counts;
            lines.Add($"Criados ou alterados durante a tarefa, fora do lock do Spock: {counts.Created} criado(s), {counts.Modified} alterado(s), {counts.Removed} removido(s); {counts.InPullRequest} já commitado(s) neste PR.");
        }

        if (task is not null && sources.Delivery is { } delivery)
        {
            var knowledge = delivery.Sources.Count(item => item.Section == "knowledge");
            var decisions = delivery.Sources.Count(item => item.Section == "decisions");
            lines.Add($"Entregues ao agente na entrega `{Inline(delivery.Id)}`: {knowledge} item(ns) de conhecimento e {decisions} decisão(ões).");
        }

        lines.Add("Regras, skills do Harness e ferramentas MCP que o agente de fato consultou ou chamou: não rastreado pelo Spock hoje.");
        foreach (var line in lines) body.Append("- ").Append(line).Append('\n');
        body.Append('\n');
    }

    private static string CategoryLabel(string category) => category switch
    {
        IntelligenceCategories.Declaration => "declaração e lock",
        IntelligenceCategories.Harness => "regras, skills e agentes",
        IntelligenceCategories.Integration => "integração com IDEs e MCP",
        IntelligenceCategories.Knowledge => "conhecimento e decisões",
        IntelligenceCategories.Local => "arquivos locais",
        _ => Inline(category)
    };

    // ------------------------------------------------------------------------------------------------------------------------------
    // Riscos e pendências
    // ------------------------------------------------------------------------------------------------------------------------------

    private static void AppendRisks(StringBuilder body, PipelineTask? task, PullRequestDraftSources sources)
    {
        body.Append("## Riscos e pendências\n\n");
        var items = new List<string>();

        if (task is null)
        {
            items.Add("Esta branch não está ligada a uma tarefa do ciclo: testes, revisão, juízes e avaliação da entrega não foram verificados pelo Spock.");
        }
        else
        {
            foreach (var (kind, label) in Evidence.Where(item => item.Kind is ArtifactKinds.TestReport or ArtifactKinds.ReviewReport or ArtifactKinds.JudgeVerdict or ArtifactKinds.EvalReport or ArtifactKinds.DeliveryEvaluation))
            {
                var artifact = PipelineGuard.LatestOf(task, kind);
                if (artifact is null) items.Add($"{label}: não verificado pelo Spock (nada registrado).");
                else if (artifact.Basis != ArtifactBasis.Observed) items.Add($"{label}: {Origin(artifact)} e não verificado pelo Spock.");
            }

            if (PipelineGuard.LatestOf(task, ArtifactKinds.TestReport) is { Basis: ArtifactBasis.Observed } tests && IntFact(tests, "failed") is > 0 and var failed)
                items.Add($"Testes: {failed} execução(ões) falharam.");

            if (PipelineGuard.LatestOf(task, ArtifactKinds.ReviewReport) is { } reviewed && sources.ReviewOf(reviewed) is { } review)
            {
                if (review.Verdict is ReviewVerdicts.Rejected or ReviewVerdicts.Inconclusive) items.Add($"Revisão de código: {Verdict(review.Verdict)}.");
                if (review.Counts.NeedsCheck > 0) items.Add($"Revisão de código: {review.Counts.NeedsCheck} achado(s) a conferir.");
                if (sources.Changes?.HeadCommit is { Length: > 0 } now && review.HeadCommit is { Length: > 0 } reviewedCommit && !string.Equals(now, reviewedCommit, StringComparison.OrdinalIgnoreCase))
                    items.Add($"A revisão foi feita sobre o commit `{Short(reviewedCommit)}` e a branch está em `{Short(now)}`: a revisão pode não cobrir a mudança inteira.");
            }

            if (PipelineGuard.LatestOf(task, ArtifactKinds.JudgeVerdict) is { } judged && sources.ReviewOf(judged) is { } judgesOf)
            {
                // O juiz de modelo só roda se a pessoa pediu: não rodar não é pendência. Regra que não rodou é.
                var notRun = judgesOf.Judges.Where(judge => judge is { Verdict: ReviewVerdicts.NotRun, Deterministic: true }).Select(judge => Inline(judge.Name)).ToList();
                if (notRun.Count > 0) items.Add($"Juízes que não rodaram: {string.Join(", ", notRun)}.");
            }

            if (PipelineGuard.LatestOf(task, ArtifactKinds.EvalReport) is { Basis: ArtifactBasis.Observed } evals && evals.Facts.GetValueOrDefault(FactKeys.Result) is { } evalResult and not "passed")
                items.Add($"Evals do Harness: {EvalResult(evalResult)} (avaliação do projeto, não da mudança).");

            if (PipelineGuard.LatestOf(task, ArtifactKinds.DeliveryEvaluation) is { Basis: ArtifactBasis.Observed } delivery)
            {
                var gates = delivery.Facts.GetValueOrDefault(FactKeys.Gates);
                if (gates is not null and not DeliveryGateStatuses.Passed)
                    items.Add($"Avaliação da entrega incompleta ou bloqueada ({GatesLabel(gates)}){(delivery.Facts.GetValueOrDefault("blocks_completion") == "true" ? ": ela impede a conclusão automática" : "")}.");
                if (delivery.Facts.GetValueOrDefault("freshness") is { } freshness and not DeliveryFreshnessValues.Fresh)
                    items.Add($"A avaliação da entrega não está fresca ({freshness}): a pasta de trabalho mudou depois da revisão ou o Spock não conseguiu conferir.");
            }
        }

        if (sources.Changes is null) items.Add("Os arquivos alterados não foram lidos pelo Spock: a seção \"O que muda\" está sem eles.");
        else if (sources.Changes.Truncated) items.Add("A leitura do diff foi parcial: há arquivos que o Spock não listou.");

        if (items.Count == 0) body.Append("Nenhum risco ou pendência nas evidências que o Spock leu. Isso não substitui a revisão de uma pessoa.\n\n");
        else
        {
            foreach (var item in items) body.Append("- ").Append(item).Append('\n');
            body.Append('\n');
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Evidências (referências)
    // ------------------------------------------------------------------------------------------------------------------------------

    private static void AppendEvidence(StringBuilder body, PipelineTask task)
    {
        var lines = Evidence
            .Select(item => (item.Label, Artifact: PipelineGuard.LatestOf(task, item.Kind)))
            .Where(item => item.Artifact is not null)
            .Select(item => $"- {item.Label}: {Origin(item.Artifact!)}; {Facts(item.Artifact!)} (hash {item.Artifact!.Hash[..12]})")
            .ToList();
        body.Append("## Evidências do ciclo\n\n");
        body.Append(lines.Count == 0 ? "_Nenhuma evidência registrada para esta tarefa ainda._\n\n" : string.Join('\n', lines) + "\n\n");
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Apoio
    // ------------------------------------------------------------------------------------------------------------------------------

    private static string Origin(PipelineArtifact artifact) => artifact.Basis == ArtifactBasis.Observed
        ? "observado pelo Spock"
        : artifact.RegisteredBy == PipelineActors.Person ? "declarado pela pessoa" : "declarado pelo agente";

    private static string Facts(PipelineArtifact artifact) =>
        artifact.Facts.Count == 0 ? "registrado" : string.Join(", ", artifact.Facts.OrderBy(fact => fact.Key, StringComparer.Ordinal).Select(fact => $"{Inline(fact.Key)}={Inline(fact.Value)}"));

    private static int? IntFact(PipelineArtifact artifact, string key) =>
        artifact.Facts.TryGetValue(key, out var raw) && int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static string Verdict(string verdict) => verdict switch
    {
        ReviewVerdicts.Approved => "aprovado",
        ReviewVerdicts.ApprovedWithWarnings => "aprovado com ressalvas",
        ReviewVerdicts.Rejected => "reprovado",
        ReviewVerdicts.Inconclusive => "inconclusivo",
        ReviewVerdicts.NotRun => "não rodou",
        _ => Inline(verdict)
    };

    private static string EvalResult(string result) => result switch
    {
        "failed" => "falharam",
        "incomplete" => "incompletos (há eval obrigatório sem resultado)",
        _ => Inline(result)
    };

    private static string GatesLabel(string gates) => gates switch
    {
        DeliveryGateStatuses.Blocked => "bloqueada por um gate",
        DeliveryGateStatuses.NeedsInput => "falta informação para decidir",
        _ => Inline(gates)
    };

    private static string Short(string sha) => sha.Length > 7 ? sha[..7] : sha;

    private static string HumanBranch(string head)
    {
        var last = head[(head.LastIndexOf('/') + 1)..].Replace('-', ' ').Replace('_', ' ').Trim();
        return last.Length == 0 ? head : char.ToUpperInvariant(last[0]) + last[1..];
    }

    // O título da tarefa vem de fora: sem caracteres de controle e com o tamanho cortado.
    private static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var cleaned = new string(text.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return cleaned.Length == 0 ? null : Clip(cleaned, 160);
    }

    // Nomes de arquivo, de juiz e razões vêm de registros: uma linha só, sem controle e sem o acento grave que fecharia o código do Markdown.
    private static string Inline(string text, int max = 120)
    {
        var cleaned = new string(text.Select(c => char.IsControl(c) ? ' ' : c == '`' ? '\'' : c).ToArray()).Trim();
        return Clip(cleaned, max);
    }

    private static string Fit(string body) =>
        body.Length <= PrLimits.MaxBodyChars ? body : body[..(PrLimits.MaxBodyChars - Truncation.Length)] + Truncation;

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
