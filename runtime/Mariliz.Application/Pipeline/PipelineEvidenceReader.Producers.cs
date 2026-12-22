using System.Globalization;
using System.Text;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Planning;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Quality.Git;
using Mariliz.Core.Text;

namespace Mariliz.Application.Pipeline;

// Os produtores dos passos que antes só o agente declarava (ou que ninguém produzia). Cada um lê um registro que o Spock já tem e devolve tipo, hash e
// fatos curtos; nenhum cria mecanismo novo, nenhum roda eval, juiz ou teste, e quando o registro não existe o motivo vai na recusa: o passo fica pendente.
public sealed partial class PipelineEvidenceReader
{
    /// <summary>A regra que lê a viabilidade da evidência da entrega de contexto. É uma regra escrita e conferível, não um parecer de modelo nem do agente.</summary>
    public const string FeasibilityMethod = "feasibility-rules/1";

    /// <summary>A regra que monta o plano técnico mínimo (alvos, dependentes e a lista concreta de testes e pontos cegos do mapa) do que o Spock já leu. A versão 2 carrega a lista; a 1 só contava.</summary>
    public const string TechPlanMethod = "tech-plan-rules/2";

    /// <summary>O método que derivou tipo e risco do pedido: o leitor de sinais do Boot, sem o índice (o texto do pedido não é guardado, então a reavaliação com os módulos não se repete).</summary>
    public const string RiskMethod = "task-signals/1";

    private const int MaxImpactTargets = TaskContextService.MaxImpactFiles;
    private const int ImpactPerTarget = 8;

    // ------------------------------------------------------------------------------------------------------------------------------
    // Risco
    // ------------------------------------------------------------------------------------------------------------------------------

    // A classificação é do motor, mas só vale como avaliação quando ele a derivou do pedido: tipo e risco declarados na criação, ou o padrão sem pedido
    // nenhum, não são leitura de nada.
    private static PipelineEvidence ReadRisk(PipelineTask task)
    {
        var classification = task.Classification;
        if (classification.Basis != "derived")
            throw NotFound(classification.Basis == "declared"
                ? "O tipo e o risco desta tarefa foram declarados na criação, não avaliados: registre a avaliação de risco (tipo e risco) pelo passo de risco."
                : "A tarefa foi aberta sem pedido: o tipo e o risco são o padrão (other/medium), não uma avaliação. Abra a tarefa com o pedido ou registre a avaliação de risco.");

        var hash = Hashing.Sha256($"{RiskMethod}\n{task.TaskId}\n{classification.Kind}\n{classification.Risk}\n{classification.Basis}");
        return new(StepIds.Risk, ArtifactKinds.RiskAssessment, hash, $"classification:{task.TaskId}",
            Facts(("kind", classification.Kind), ("risk", classification.Risk), ("basis", classification.Basis), ("rule", RiskMethod)));
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Viabilidade e plano técnico (regras escritas sobre a entrega de contexto)
    // ------------------------------------------------------------------------------------------------------------------------------

    // Só afirma "viável" quando o projeto tem evidência para a tarefa: a entrega trouxe arquivos do projeto que a tarefa toca. Sem evidência o Spock não sabe, e o
    // motivo vai na recusa: nunca sai "inviável" por regra, porque a ausência de evidência não prova que a tarefa não cabe (uma funcionalidade nova também não tem).
    private PipelineEvidence ReadFeasibility(PipelineTask task, EvidenceQuery query)
    {
        var delivery = DeliveryOf(task, query);
        var evidence = delivery.Sources.Where(item => item.Section == "evidence").OrderBy(item => item.Ref, StringComparer.Ordinal).ToList();
        if (evidence.Count == 0)
            throw NotFound("A entrega de contexto desta tarefa não trouxe evidência do projeto (arquivos que a tarefa toca): a regra não tem de onde ler a viabilidade. O agente declara o parecer (spock_task_register).");

        var approved = delivery.Sources.Count(item => item is { Section: "knowledge", Classification: ContextClassifications.Approved });
        var hash = Hashing.Sha256($"{FeasibilityMethod}\n{task.TaskId}\n" + string.Join('\n', evidence.Select(item => $"{item.Ref}|{item.Hash}")));
        return new(StepIds.Feasibility, ArtifactKinds.FeasibilityAssessment, hash, delivery.Id,
            Facts(("feasible", "true"), ("evidence", evidence.Count), ("knowledge", approved), ("rule", FeasibilityMethod)));
    }

    // O plano mínimo que o Spock consegue afirmar sem inventar: mudar os arquivos que a evidência aponta, conferir quem os usa e rodar os testes do mapa. Não detalha
    // linhas nem passos de código (isso é do agente); o que a pessoa aprova na validação do plano é este esqueleto, com o hash dele.
    private PipelineEvidence ReadTechPlan(PipelineTask task, EvidenceQuery query)
    {
        var delivery = DeliveryOf(task, query);
        var targets = EvidenceTargets(delivery);
        if (targets.Count == 0)
            throw NotFound("A entrega de contexto desta tarefa não apontou arquivo na evidência: sem alvo não há plano a derivar. O agente declara o plano técnico (spock_task_register).");

        var map = PipelineGuard.LatestOf(task, ArtifactKinds.ImpactMap);
        var impact = map?.Impact;
        var hash = Hashing.Sha256($"{TechPlanMethod}\n{task.TaskId}\n{string.Join('\n', targets.Order(StringComparer.Ordinal))}\n{map?.Hash ?? "no-impact-map"}");
        // Sem mapa registrado, "0 testes" seria dizer que não há teste: o que o plano não sabe sai como "unknown", nunca como zero.
        return new(StepIds.TechPlan, ArtifactKinds.TechnicalPlan, hash, delivery.Id,
            Facts(("files", targets.Count), ("tests", TestsKnown(map, impact)), ("blind_spots", impact is null ? "unknown" : impact.BlindSpots.Count), ("steps", 3), ("rule", TechPlanMethod)),
            Impact: impact);
    }

    // O mapa que o agente declarou não traz a lista, só o fato de contagem que a política aceita; o que o Spock leu traz a lista.
    private static object TestsKnown(PipelineArtifact? map, ItemImpact? impact) =>
        impact is not null ? impact.Tests.Count
            : map is not null && map.Facts.TryGetValue("tests", out var found) && int.TryParse(found, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed
            : "unknown";

    // ------------------------------------------------------------------------------------------------------------------------------
    // Conhecimento e impacto (da entrega de contexto da tarefa)
    // ------------------------------------------------------------------------------------------------------------------------------

    // A entrega que o passo de contexto registrou é a que vale: conhecimento e impacto partem do mesmo pacote que o agente recebeu.
    private ContextDeliveryRecord DeliveryOf(PipelineTask task, EvidenceQuery query)
    {
        var registered = PipelineGuard.LatestOf(task, ArtifactKinds.ContextPackage)?.Ref;
        return FindDelivery(task, query.SourceId ?? (ContextDeliveryIds.IsValid(registered) ? registered : null));
    }

    private PipelineEvidence ReadKnowledge(PipelineTask task, EvidenceQuery query)
    {
        var delivery = DeliveryOf(task, query);
        var sources = delivery.Sources
            .Where(item => item is { Section: "knowledge", Classification: ContextClassifications.Approved } or { Section: "decisions", Source: "decision" })
            .OrderBy(item => item.Section, StringComparer.Ordinal).ThenBy(item => item.Ref, StringComparer.Ordinal).ToList();
        if (sources.Count == 0)
            throw NotFound("A entrega de contexto desta tarefa não trouxe conhecimento aprovado nem decisão registrada para a área: se o agente consultou por outro caminho, ele registra o passo (spock_task_register).");

        var hash = Hashing.Sha256(string.Join('\n', sources.Select(item => $"{item.Section}|{item.Ref}|{item.Hash}")));
        return new(StepIds.Knowledge, ArtifactKinds.KnowledgeRefs, hash, delivery.Id,
            Facts(("knowledge", sources.Count(item => item.Section == "knowledge")), ("decisions", sources.Count(item => item.Section == "decisions"))));
    }

    // O mapa de quem usa e dos testes, para os arquivos que a evidência da entrega apontou: o mesmo que spock_impact devolve (dois saltos, testes à parte), lido do
    // índice agora. Leva a lista concreta de testes a rodar e os pontos cegos, não só contagens. Só lê.
    private async Task<PipelineEvidence> ReadImpactAsync(PipelineTask task, EvidenceQuery query, CancellationToken ct)
    {
        if (impact is null || workspace is null) throw Unavailable("o mapa de dependentes");
        var delivery = DeliveryOf(task, query);
        var targets = EvidenceTargets(delivery);
        if (targets.Count == 0)
            throw NotFound("A entrega de contexto desta tarefa não apontou arquivo na evidência: sem alvo o mapa não se calcula. Chame spock_impact para o arquivo que vai mudar e registre o passo (spock_task_register).");

        var asked = ImpactReading.QueryFor(ImpactPerTarget);
        var reading = new ImpactReading();
        foreach (var target in targets)
        {
            try
            {
                reading.Add(await impact.AnalyzeAsync(workspace, task.ProjectId, target, asked, ct));
            }
            catch (Exception ex) when (ex is EngineException or IOException or HttpRequestException)
            {
                reading.Silent(target);
            }
        }
        if (reading.Answered == 0)
            throw NotFound("O índice não tem o mapa dos arquivos da evidência (sem índice, ou o arquivo é novo): atualize o índice ou chame spock_impact e registre o passo.");

        var summary = reading.Build(targets);
        var reach = summary.Reach;
        return new(StepIds.Impact, ArtifactKinds.ImpactMap, Hashing.Sha256(Canonical(reading.Answered, summary)), delivery.Id,
            Facts(("targets", reading.Answered), ("dependents", reach.Dependents.Count), ("tests", summary.Tests.Count), ("blind_spots", summary.BlindSpots.Count),
                ("depth", reach.Depth), ("omitted", reach.Omitted), ("stale", reach.StaleFiles)),
            Impact: summary);
    }

    // O que o mapa respondeu, em ordem estável: mudar um teste listado, a distância de um dependente ou um ponto cego muda o hash, e o passo é registrado de novo.
    private static string Canonical(int answered, ItemImpact summary)
    {
        var text = new StringBuilder().Append("targets|").Append(answered).Append("|depth|").Append(summary.Reach.Depth).Append("|omitted|").Append(summary.Reach.Omitted)
            .Append("|stale|").Append(summary.Reach.StaleFiles).Append('\n');
        foreach (var file in summary.Reach.Dependents) text.Append("D|").Append(file.Path).Append('|').Append(file.Distance).Append('|').Append(file.Strength).Append('\n');
        foreach (var file in summary.Tests) text.Append("T|").Append(file.Path).Append('|').Append(file.Distance).Append('|').Append(file.Strength).Append('\n');
        foreach (var spot in summary.BlindSpots.OrderBy(item => item.Kind, StringComparer.Ordinal).ThenBy(item => item.Where, StringComparer.Ordinal))
            text.Append("B|").Append(spot.Kind).Append('|').Append(spot.Where).Append('\n');
        return text.ToString();
    }

    private static List<string> EvidenceTargets(ContextDeliveryRecord delivery) =>
        [.. delivery.Sources.Where(item => item.Section == "evidence").Select(item => PathOf(item.Ref)).OfType<string>()
            .Where(path => ProjectImpact.Check(path) is null).Distinct(StringComparer.Ordinal).Take(MaxImpactTargets)];

    private static string? PathOf(string reference)
    {
        var cut = reference.LastIndexOf("#L", StringComparison.Ordinal);
        return cut > 0 ? reference[..cut] : null;
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Mudança (do git da branch da tarefa)
    // ------------------------------------------------------------------------------------------------------------------------------

    // O que a branch da tarefa tem a mais que a base (commits) e o que a worktree ainda não commitou. Só comandos de leitura do git.
    private async Task<PipelineEvidence> ReadChangesAsync(PipelineTask task, CancellationToken ct)
    {
        if (git is null || environments is null || workspace is null) throw Unavailable("a leitura do git da tarefa");
        var branch = task.Branch ?? throw NotFound("A tarefa ainda não tem branch ligada: prepare o ambiente da tarefa antes de ler a mudança.");
        var environment = await environments.StatusAsync(task.ProjectId, branch, ct);
        if (environment is not { State: "ready", WorktreePath: { } worktree, Base: { } baseRef })
            throw NotFound("A worktree desta branch não existe (ou o ambiente não guardou a base): prepare o ambiente da tarefa antes.");

        var root = workspace.RequireRoot(task.ProjectId);
        ChangeSet committed;
        ChangeSet pending;
        try
        {
            committed = await git.ReadBranchAsync(root, baseRef, branch, ct);
            pending = await git.ReadWorkingTreeAsync(worktree, ct);
        }
        catch (EngineException ex)
        {
            throw NotFound($"Não foi possível ler a mudança da branch agora ({ex.Code}).");
        }
        if (committed.Files.Count + pending.Files.Count == 0)
            throw NotFound("A branch da tarefa não tem mudança em relação à base, nem alteração na worktree: o agente ainda não implementou nada que o git veja.");

        var hash = Hashing.Sha256($"{committed.HeadCommit}\n{DeliveryHash.OfChanges(committed.Files)}\n{DeliveryHash.OfChanges(pending.Files)}");
        var head = committed.HeadCommit is { Length: >= 12 } sha ? sha[..12] : "none";
        return new(StepIds.Implementation, ArtifactKinds.ChangeSet, hash, branch,
            Facts(("committed", committed.Files.Count), ("uncommitted", pending.Files.Count), ("head", head)));
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Testes e juízes (da revisão da tarefa)
    // ------------------------------------------------------------------------------------------------------------------------------

    private ReviewRecord ReviewOf(PipelineTask task, EvidenceQuery query) =>
        FindReview(task, query.SourceId ?? PipelineGuard.LatestOf(task, ArtifactKinds.ReviewReport)?.Ref);

    // A execução que a pessoa autorizou na revisão é a única fonte de "os testes passaram": sem ela o Spock não infere nada (o mesmo estado da avaliação da entrega, tests_not_observed).
    private PipelineEvidence ReadTests(PipelineTask task, EvidenceQuery query)
    {
        var review = ReviewOf(task, query);
        var runs = (review.Gates ?? []).Where(gate => gate.Kind == GateKinds.Test && gate.State is GateStates.Passed or GateStates.Failed)
            .OrderBy(gate => gate.Id, StringComparer.Ordinal).ToList();
        if (runs.Count == 0)
            throw NotFound($"A revisão {review.Id} não observou execução de testes (tests_not_observed): autorize as verificações do projeto ao rodar a revisão, ou o agente registra o resultado (spock_task_register).");

        var failed = runs.Count(gate => gate.State == GateStates.Failed);
        var hash = Hashing.Sha256(review.Id + "\n" + string.Join('\n', runs.Select(gate => $"{gate.Id}|{gate.State}|{gate.ExitCode}|{gate.Command}")));
        return new(StepIds.Tests, ArtifactKinds.TestReport, hash, review.Id,
            Facts((FactKeys.Result, failed > 0 ? "failed" : "passed"), ("runs", runs.Count), ("failed", failed)));
    }

    // Os juízes da revisão são determinísticos (regras escritas e conferíveis); o de modelo só entra se a pessoa pediu, e vem marcado. O parecer é o que ficou
    // gravado: o motor não pede opinião nova a ninguém.
    private PipelineEvidence ReadJudges(PipelineTask task, EvidenceQuery query)
    {
        var review = ReviewOf(task, query);
        var ran = review.Judges.Where(judge => judge.Verdict != ReviewVerdicts.NotRun).ToList();
        var final = review.Judges.FirstOrDefault(judge => judge.Id == JudgeIds.Final);
        if (ran.Count == 0 || final is null || final.Verdict == ReviewVerdicts.NotRun)
            throw NotFound($"Nenhum juiz opinou na revisão {review.Id} (sem alteração lida): rode a revisão sobre a mudança da tarefa.");

        var model = ran.Count(judge => !judge.Deterministic);
        var hash = Hashing.Sha256(review.Id + "\n" + string.Join('\n', review.Judges.OrderBy(judge => judge.Id, StringComparer.Ordinal).Select(judge => $"{judge.Id}|{judge.Verdict}|{judge.Deterministic}")));
        return new(StepIds.Judges, ArtifactKinds.JudgeVerdict, hash, review.Id,
            Facts(("verdict", Token(final.Verdict)), ("ran", ran.Count), ("not_run", review.Judges.Count - ran.Count), ("model", model),
                ("independence", model == 0 ? "deterministic" : "deterministic_and_model")));
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Evals (do diário do Harness)
    // ------------------------------------------------------------------------------------------------------------------------------

    // Os evals de conformidade do Harness, como a última validação ou aplicação os deixou. Não roda nenhum: quem roda é o fluxo Validar (harness.validate).
    // São evals do projeto, não da mudança: por isso só valem se rodaram depois de a mudança da tarefa ser registrada, e o fato diz "scope=project".
    private PipelineEvidence ReadEvals(PipelineTask task)
    {
        if (harness is null) throw Unavailable("os evals do Harness");
        var read = harness.Read(task.ProjectId);
        if (read.Run is null)
            throw EvalNotRun("eval não executado: nenhuma validação do Harness rodou neste projeto. Execute Validar (harness.validate) e sincronize a tarefa de novo.");
        var change = PipelineGuard.LatestOf(task, ArtifactKinds.ChangeSet)
            ?? throw EvalNotRun("eval não executado sobre a mudança: a tarefa ainda não tem a mudança registrada (change_set). Registre a mudança, execute Validar (harness.validate) e sincronize.");
        if (read.Run.At < change.RegisteredAt)
            throw EvalNotRun("eval não executado depois da mudança da tarefa: a última validação do Harness é anterior ao registro da mudança. Execute Validar (harness.validate) e sincronize.");

        var required = read.Evals.Where(eval => eval.Required).ToList();
        var failed = required.Count(eval => eval.Status is "failed" or "blocked");
        var notRun = required.Count(eval => eval.Status is not ("passed" or "failed" or "blocked"));
        var passed = read.Evals.Count(eval => eval.Status == "passed");
        // Sem nenhum eval que tenha passado não há o que afirmar: "passou" exige ao menos um resultado e nenhuma falha ou pendência obrigatória.
        var result = failed > 0 ? "failed" : notRun > 0 || passed == 0 ? "incomplete" : "passed";

        var hash = Hashing.Sha256(read.Run.RunId + "\n" + string.Join('\n', read.Evals.OrderBy(eval => eval.Id, StringComparer.Ordinal).Select(eval => $"{eval.Id}={eval.Status}|{eval.Required}")));
        var reference = read.Run.RunId.Length is > 0 and <= 100 && read.Run.RunId.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or ':') ? read.Run.RunId : $"harness-{hash[..12]}";
        return new(StepIds.Evals, ArtifactKinds.EvalReport, hash, reference,
            Facts((FactKeys.Result, result), ("scope", "project"), ("passed", passed), ("failed", failed), ("not_run", notRun)));
    }

    private static EngineException EvalNotRun(string message) => new(PipelineErrors.EvalNotRun, message);
}
