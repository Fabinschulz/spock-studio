using System.Diagnostics;
using System.Text;
using Mariliz.Application.Network;
using Mariliz.Application.Ports;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Quality.Assessment;

/// <param name="MaxEvidenceBytes">O que uma avaliação pode ocupar em evidências. Passou disso, a evidência não é gravada e o cenário fica inconclusivo.</param>
public sealed record ExecutionLimits(TimeSpan Step, TimeSpan Scenario, TimeSpan Total, int MaxEvidenceBytes, int MaxSnapshotChars)
{
    public static readonly ExecutionLimits Default = new(TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(15), 20 * 1024 * 1024, 200_000);
}

public interface IExecutionProgress
{
    void ScenarioStarted(int index, int total, PlanScenario scenario);

    void ScenarioFinished(ScenarioResult result);
}

/// <param name="Frames">Só quando a pessoa pediu a visualização ao vivo: recebe um quadro da página depois de cada passo do navegador.</param>
/// <param name="ReleaseCredentials">Chamado assim que o último passo termina, antes de fechar o navegador: a credencial não espera o navegador fechar.</param>
/// <param name="Pause">Quando a pessoa pode pausar: antes de cada passo o executor espera aqui, e o tempo parado não conta nos prazos.</param>
/// <param name="Viewport">O tamanho da janela do navegador nesta execução; nulo vale o padrão.</param>
/// <param name="EvidenceImages">Guardar uma imagem da tela (PNG) depois de cada passo do navegador que não usa a credencial, como evidência. Nunca vídeo.</param>
/// <param name="Timeline">Onde o executor anota o que acontece; a pausa da pessoa escreve nela por fora. Nulo: o executor cria a sua.</param>
public sealed record ExecutionRequest(
    AssessmentRecord Assessment, StoredPlan Plan, string RunId, IReadOnlySet<string> ConfirmedScenarios, IExecutionProgress? Progress, Action? ReleaseCredentials = null,
    ILiveFrameSink? Frames = null, IExecutionPause? Pause = null, BrowserViewport? Viewport = null, ExecutionTimeline? Timeline = null, bool EvidenceImages = false);

/// <summary>
/// Executa o plano aprovado, um cenário por vez, cada um num contexto de navegador novo. O motor dirige: nenhum modelo participa,
/// o segredo é resolvido aqui na hora de usar, e tudo o que sai do navegador passa pelo redator antes de ser gravado.
/// </summary>
public sealed class ScenarioExecutor(
    IBrowserDriver driver,
    NetworkScopeGuard guard,
    IAssessmentArtifacts artifacts,
    AssessmentSecrets secrets,
    IClock clock,
    ExecutionLimits? limits = null,
    ApiStepRunner? api = null)
{
    private static readonly string[] BlockingTypes = ["document", "fetch", "xhr", "websocket", "eventsource"];
    private const int MaxNotes = 20;
    private const int MaxDetail = 300;
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(5);
    private static readonly System.Text.RegularExpressions.Regex ClosedCode = new(@"\A[A-Z][A-Z0-9_]{0,39}\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private readonly ExecutionLimits _limits = limits ?? ExecutionLimits.Default;

    public BrowserAvailability BrowserAvailability => driver.Availability();

    // Um plano só de API não precisa do navegador: o motor fala com a aplicação por conta própria.
    public static bool NeedsBrowser(AssessmentPlan plan) => plan.Scenarios.Any(scenario => scenario.Steps.Any(step => step.Kind != StepKinds.Request));

    public async Task<ExecutionRecord> RunAsync(ExecutionRequest request, CancellationToken ct)
    {
        var assessment = request.Assessment;
        var plan = request.Plan.Plan;
        var started = clock.UtcNow;
        // O redator nasce da mesma leitura da credencial; a senha em si é buscada na memória a cada passo que a usa, de modo que
        // descartá-la no meio da execução bloqueia os passos seguintes em vez de seguirem digitando.
        var valueRedactor = secrets.Find(assessment.Id) is { } initial
            ? new ValueRedactor([initial.Password, $"{initial.Username}:{initial.Password}"])
            : new ValueRedactor([]);
        string Redact(string text) => SecretScanner.Redact(valueRedactor.Redact(text), ValueRedactor.Marker);

        artifacts.ClearExecution(assessment.ProjectId, assessment.Id);
        var timeline = request.Timeline ?? new ExecutionTimeline(clock);
        timeline.Add(TimelineKinds.RunStarted);
        var results = new List<ScenarioResult>();
        ExecutionRecord Record(string state, DateTimeOffset? finished, string? code, IReadOnlyList<ScenarioResult>? scenarios = null) => new(
            ExecutionContract.Version, assessment.Id, request.RunId, request.Plan.Hash, state, started, finished, code, scenarios ?? results,
            ExecutionTotals.Of(scenarios ?? results), Limitations(assessment, plan, request.Frames is not null, request.Viewport, request.EvidenceImages), timeline.Snapshot());
        void Save(ExecutionRecord record) => artifacts.SaveExecution(assessment.ProjectId, assessment.Id, record);

        ExecutionRecord Close(string state, string? code, string? notRunCode)
        {
            foreach (var scenario in plan.Scenarios.Skip(results.Count))
                results.Add(NotRun(scenario, notRunCode));
            timeline.Finish(state, code);
            var record = Record(state, clock.UtcNow, code);
            Save(record);
            return record;
        }

        Save(Record(ExecutionStates.Running, null, null));
        IBrowserSession? session = null;
        try
        {
            var launch = await LaunchAsync(assessment, request.Viewport, ct);
            if (launch.Denial is { } denial) return Close(ExecutionStates.Failed, denial.Code, denial.Code);
            if (NeedsBrowser(plan))
            {
                try
                {
                    session = await driver.OpenAsync(launch.Launch!, ct);
                }
                catch (BrowserDriverException failure)
                {
                    return Close(ExecutionStates.Failed, Closed(failure.Code, ExecutionCodes.BrowserFailed), ExecutionCodes.BrowserUnavailable);
                }
            }

            using var total = CancellationTokenSource.CreateLinkedTokenSource(ct);
            total.CancelAfter(_limits.Total);
            // O relógio do prazo total para enquanto a execução está pausada: o tempo parado não é tempo de teste.
            var totalClock = Stopwatch.StartNew();
            string? stop = null;
            var evidenceBytes = 0L;
            for (var index = 0; index < plan.Scenarios.Count; index++)
            {
                if (total.IsCancellationRequested)
                {
                    stop = ct.IsCancellationRequested ? ExecutionCodes.RunCancelled : ExecutionCodes.TotalTimeout;
                    break;
                }
                var scenario = plan.Scenarios[index];
                request.Progress?.ScenarioStarted(index, plan.Scenarios.Count, scenario);
                timeline.Add(TimelineKinds.ScenarioStarted, scenario.Id);
                var result = await RunScenarioAsync(request, session, scenario, index, Redact, total, totalClock, ct, evidenceBytes, timeline);
                evidenceBytes += result.Evidence.Sum(item => (long)item.Bytes);
                results.Add(result);
                timeline.Add(TimelineKinds.ScenarioFinished, scenario.Id, null, result.State, result.Code);
                request.Progress?.ScenarioFinished(result);
                Save(Record(ExecutionStates.Running, null, null));
            }
            return ct.IsCancellationRequested
                ? Close(ExecutionStates.Cancelled, ExecutionCodes.RunCancelled, ExecutionCodes.RunCancelled)
                : Close(ExecutionStates.Finished, stop, stop);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Close(ExecutionStates.Cancelled, ExecutionCodes.RunCancelled, ExecutionCodes.RunCancelled);
        }
        finally
        {
            request.ReleaseCredentials?.Invoke();
            if (session is not null) await CloseAsync(session.DisposeAsync());
        }
    }

    /// <param name="Code">Quando a sessão não abriu: o código fechado do motivo (rede barrada ou navegador indisponível).</param>
    public sealed record OpenedBrowser(IBrowserSession? Session, string? Code);

    /// <summary>
    /// Abre o navegador com a mesma conferência de rede de uma execução (IPs de agora, só as origens da avaliação). Quem chama fecha a
    /// sessão. Serve a quem lê a aplicação sem rodar plano.
    /// </summary>
    public async Task<OpenedBrowser> OpenBrowserAsync(AssessmentRecord assessment, CancellationToken ct)
    {
        var launch = await LaunchAsync(assessment, null, ct);
        if (launch.Denial is { } denial) return new OpenedBrowser(null, denial.Code);
        try
        {
            return new OpenedBrowser(await driver.OpenAsync(launch.Launch!, ct), null);
        }
        catch (BrowserDriverException failure)
        {
            return new OpenedBrowser(null, Closed(failure.Code, ExecutionCodes.BrowserFailed));
        }
    }

    public TimeSpan StepTimeout => _limits.Step;

    // O navegador que não fecha direito não muda o resultado já gravado, nem pode segurar a execução para sempre.
    private static async Task CloseAsync(ValueTask closing)
    {
        try
        {
            await closing.AsTask().WaitAsync(CloseTimeout);
        }
        catch (Exception)
        {
        }
    }

    // O código que o adaptador devolve vai para o disco e para o histórico: só o formato fechado passa.
    // Um passo que deu certo não tem código de motivo: quem lê o resultado não pode confundir "feito" com erro.
    private static string? CodeOf(string state, string? code) => state == StepStates.Done ? null : Closed(code, ExecutionCodes.StepError);

    private static string Closed(string? code, string fallback) => code is not null && ClosedCode.IsMatch(code) ? code : fallback;

    private sealed record Launched(BrowserLaunch? Launch, NetworkDecision? Denial);

    // A conferência de rede é refeita aqui, com os IPs de agora: um nome que passou a apontar para outro lugar desde a criação
    // da avaliação é barrado antes de abrir o navegador. Os IPs conferidos são os que o navegador recebe.
    private async Task<Launched> LaunchAsync(AssessmentRecord assessment, BrowserViewport? viewport, CancellationToken ct)
    {
        var scope = assessment.Environment.Scope();
        var rules = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var origin in scope.AllOrigins)
        {
            var url = new Uri(origin);
            var decision = await guard.CheckAsync(scope, url, write: false, ct);
            if (!decision.Allowed) return new Launched(null, decision);
            var host = NetworkOrigins.HostOf(url);
            if (!rules.ContainsKey(host))
            {
                var address = decision.Addresses.FirstOrDefault(candidate => AddressGuard.Canonical(candidate) is var text && !text.Contains(':')) ?? decision.Addresses[0];
                rules[host] = AddressGuard.Canonical(address);
            }
        }
        return new Launched(new BrowserLaunch(assessment.Environment.BaseUrl, scope, [.. rules.Select(rule => new BrowserHostRule(rule.Key, rule.Value))], _limits.Step, viewport), null);
    }

    private async Task<ScenarioResult> RunScenarioAsync(
        ExecutionRequest request,
        IBrowserSession? session,
        PlanScenario scenario,
        int scenarioIndex,
        Func<string, string> redact,
        CancellationTokenSource total,
        Stopwatch totalClock,
        CancellationToken ct,
        long evidenceBytes,
        ExecutionTimeline timeline)
    {
        var assessment = request.Assessment;
        var steps = new List<StepResult>();
        var evidence = new List<EvidenceRef>();
        var notes = new List<string>();
        var writes = scenario.Writes ?? [];

        // Escrever fora do ambiente local pede a confirmação da pessoa para este cenário, além da aprovação do plano.
        if (writes.Count > 0 && assessment.Environment.Kind != EnvironmentKinds.Local && !request.ConfirmedScenarios.Contains(scenario.Id))
        {
            steps.AddRange(scenario.Steps.Select((step, index) => Skipped(index, step)));
            return new ScenarioResult(scenario.Id, scenario.Title, ScenarioStates.Blocked, ExecutionCodes.WriteNotConfirmed,
                ScenarioJudge.Reason(ExecutionCodes.WriteNotConfirmed), steps, evidence, notes);
        }

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(total.Token);
        budget.CancelAfter(_limits.Scenario);
        var scenarioClock = Stopwatch.StartNew();
        string? interruption = null;
        IBrowserScenario? browser = null;
        var images = new ImageTally();
        try
        {
            for (var index = 0; index < scenario.Steps.Count; index++)
            {
                await HoldWhilePausedAsync(request.Pause, total, totalClock, budget, scenarioClock, ct);
                var plan = scenario.Steps[index];
                var timer = Stopwatch.StartNew();
                BrowserStepResult outcome;
                (string Kind, string File, string Text)? ownEvidence = null;
                IReadOnlyList<A11yRuleResult>? accessibility = null;
                if (plan.Kind == StepKinds.Request)
                {
                    // A requisição de API é do motor: não abre página nem passa pelo navegador.
                    var (requested, apiEvidence) = await RequestAsync(assessment, scenario, plan, budget.Token);
                    outcome = requested;
                    if (apiEvidence is not null) ownEvidence = ("api", $"{index + 1:00}-api.txt", apiEvidence);
                }
                else if (plan.Kind == StepKinds.A11y)
                {
                    // A conferência é do motor, sobre o retrato da página: o navegador só entrega o texto.
                    browser ??= await session!.BeginScenarioAsync(writes, budget.Token);
                    (outcome, accessibility) = await AccessibilityAsync(browser, plan, notes, redact, budget.Token);
                    outcome = Settle(outcome, browser.TakeViolations(), notes, redact);
                    if (accessibility is not null) ownEvidence = ("a11y", $"{index + 1:00}-acessibilidade.txt", AccessibilityText(accessibility));
                }
                else
                {
                    browser ??= await session!.BeginScenarioAsync(writes, budget.Token);
                    var (command, refusal) = Build(plan, assessment, plan.Secret is not null ? secrets.Find(assessment.Id) : null);
                    outcome = refusal ?? await browser.ExecuteAsync(command!, budget.Token);
                    outcome = Settle(outcome, browser.TakeViolations(), notes, redact);
                }
                steps.Add(new StepResult(index, plan.Kind, outcome.State, CodeOf(outcome.State, outcome.Code), outcome.Detail is { } detail ? Trim(redact(detail)) : null, timer.ElapsedMilliseconds, accessibility));
                timeline.Add(TimelineKinds.StepFinished, scenario.Id, index, outcome.State, CodeOf(outcome.State, outcome.Code));
                if (request.Frames is { } frames && browser is not null && plan.Kind != StepKinds.Request)
                    await PublishFrameAsync(frames, browser, scenario, scenarioIndex, index, plan.Kind, redact, budget.Token);

                // Só as expectativas deixam evidência. Um passo do navegador que usa a credencial nunca deixa: é onde a senha está na
                // tela. A evidência de uma requisição de API é o resumo dela (status, tipo e forma), sem o corpo da resposta; a de
                // acessibilidade é o resultado por regra, sem o retrato da página.
                var observable = StepKinds.IsExpectation(plan.Kind) && (outcome.State == StepStates.Done || outcome.State == StepStates.Unmet);
                var used = evidenceBytes + evidence.Sum(item => (long)item.Bytes);
                EvidenceRef? captured = !observable ? null
                    : ownEvidence is { } own ? WriteStepEvidence(assessment, scenario, index, own, redact, used)
                    : browser is not null ? await CaptureAsync(assessment, browser, scenario, index, plan.Kind, redact, used, budget.Token) : null;
                if (captured is not null) evidence.Add(captured);

                // Um passo que usa a credencial nunca deixa imagem: é onde a senha está na tela.
                if (request.EvidenceImages && browser is not null && plan.Kind != StepKinds.Request && plan.Kind != StepKinds.A11y && plan.Secret is null
                    && outcome.State is StepStates.Done or StepStates.Unmet)
                {
                    var shot = await CaptureImageAsync(assessment, browser, scenario, index, images, notes, evidenceBytes + evidence.Sum(item => (long)item.Bytes), budget.Token);
                    if (shot is not null) evidence.Add(shot);
                }

                if (outcome.State != StepStates.Done) break;
            }

            // Uma escrita que a página dispara logo depois do último passo ainda reprova o cenário.
            if (browser is not null && steps.Count == scenario.Steps.Count && steps.All(step => step.State == StepStates.Done))
            {
                var late = Settle(new BrowserStepResult(StepStates.Done), browser.TakeViolations(), notes, redact);
                if (late.State != StepStates.Done)
                    steps[^1] = steps[^1] with { State = late.State, Code = CodeOf(late.State, late.Code), Detail = late.Detail is { } lateDetail ? Trim(redact(lateDetail)) : null };
            }
        }
        catch (OperationCanceledException) when (budget.IsCancellationRequested)
        {
            interruption = ct.IsCancellationRequested ? ExecutionCodes.RunCancelled : total.IsCancellationRequested ? ExecutionCodes.TotalTimeout : ExecutionCodes.ScenarioTimeout;
        }
        catch (Exception)
        {
            // A mensagem do navegador pode trazer o que estava na tela: só o código sobe. Um cancelamento que não é nosso
            // (prazo interno do adaptador) também é falha do navegador, e não derruba a execução inteira.
            interruption = ExecutionCodes.BrowserFailed;
        }
        finally
        {
            if (browser is not null) await CloseAsync(browser.DisposeAsync());
        }

        for (var index = steps.Count; index < scenario.Steps.Count; index++) steps.Add(Skipped(index, scenario.Steps[index]));
        return ScenarioJudge.Judge(scenario, steps, evidence, notes, interruption, item => artifacts.VerifyEvidence(assessment.ProjectId, assessment.Id, item));
    }

    // Pausar é parar antes do próximo passo, nunca no meio de um: o passo em curso termina. Os dois prazos (do cenário e da execução)
    // param junto e voltam com o que restava, para uma pausa longa não virar tempo esgotado. Só o cancelamento da execução (ct) interrompe
    // a espera, de modo que parar uma execução pausada funciona.
    private async Task HoldWhilePausedAsync(IExecutionPause? pause, CancellationTokenSource total, Stopwatch totalClock, CancellationTokenSource budget, Stopwatch scenarioClock, CancellationToken ct)
    {
        if (pause is not { IsPaused: true }) return;
        totalClock.Stop();
        scenarioClock.Stop();
        total.CancelAfter(Timeout.InfiniteTimeSpan);
        budget.CancelAfter(Timeout.InfiniteTimeSpan);
        try
        {
            await pause.WaitUntilResumedAsync(ct);
        }
        finally
        {
            totalClock.Start();
            scenarioClock.Start();
            total.CancelAfter(Remaining(_limits.Total, totalClock));
            budget.CancelAfter(Remaining(_limits.Scenario, scenarioClock));
        }
    }

    private static TimeSpan Remaining(TimeSpan limit, Stopwatch clock) => limit - clock.Elapsed is { } left && left > TimeSpan.Zero ? left : TimeSpan.FromMilliseconds(1);

    // O quadro é só para quem acompanha: se não saiu, a visualização perde um quadro e o passo fica como está. O prazo do quadro é do
    // adaptador; um cancelamento daqui derrubaria o navegador inteiro.
    private static async Task PublishFrameAsync(ILiveFrameSink frames, IBrowserScenario browser, PlanScenario scenario, int scenarioIndex, int stepIndex, string kind, Func<string, string> redact, CancellationToken ct)
    {
        try
        {
            if (await browser.CaptureFrameAsync(ct) is { Length: > 0 } jpeg) frames.Publish(scenario.Id, scenarioIndex, stepIndex, kind, jpeg, browser.LastFrameUrl is { } address ? redact(address) : null);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
        }
    }

    // O corpo e a autenticação trazem a credencial só por marcador: o valor sai da memória aqui, no instante do passo.
    private async Task<(BrowserStepResult Outcome, string? Evidence)> RequestAsync(AssessmentRecord assessment, PlanScenario scenario, PlanStep step, CancellationToken ct)
    {
        if (api is null)
            return (new BrowserStepResult(StepStates.Blocked, ExecutionCodes.ApiUnavailable, ScenarioJudge.Reason(ExecutionCodes.ApiUnavailable)), null);
        var usesSecret = step.Auth == ApiPlan.BasicAuth || (step.Body is not null && ApiPlan.Placeholders.Any(marker => step.Body.Contains(marker, StringComparison.Ordinal)));
        var credentials = usesSecret ? secrets.Find(assessment.Id) : null;
        if (usesSecret && credentials is null)
            return (new BrowserStepResult(StepStates.Blocked, ExecutionCodes.CredentialsMissing, ScenarioJudge.Reason(ExecutionCodes.CredentialsMissing)), null);

        var body = step.Body;
        if (body is not null && credentials is not null)
            body = body.Replace(ApiPlan.Placeholders[0], System.Text.Json.JsonEncodedText.Encode(credentials.Username).ToString(), StringComparison.Ordinal)
                .Replace(ApiPlan.Placeholders[1], System.Text.Json.JsonEncodedText.Encode(credentials.Password).ToString(), StringComparison.Ordinal);
        var call = new ApiCall(assessment.Environment.Scope(), new Uri(assessment.Environment.BaseUrl), step, scenario.Writes ?? [], _limits.Step) { Body = body, Credentials = credentials };
        var outcome = await api.RunAsync(call, ct);
        return (outcome.Result, outcome.Evidence);
    }

    // Evidência que o motor monta por conta própria (resumo de API, resultado por regra de acessibilidade), e não o retrato da página.
    private EvidenceRef? WriteStepEvidence(AssessmentRecord assessment, PlanScenario scenario, int index, (string Kind, string File, string Text) own, Func<string, string> redact, long used)
    {
        var at = clock.UtcNow;
        var body = $"# cenário {scenario.Id}, passo {index + 1} ({scenario.Steps[index].Kind}), {at:O}\n{redact(own.Text)}";
        if (used + Encoding.UTF8.GetByteCount(body) > _limits.MaxEvidenceBytes) return null;
        var stored = artifacts.WriteEvidence(assessment.ProjectId, assessment.Id, scenario.Id, own.File, body);
        return new EvidenceRef($"{scenario.Id}-{index + 1:00}", own.Kind, stored.File, stored.Sha256, stored.Bytes, index, at);
    }

    // As regras são decididas aqui, sobre o retrato já redigido: o que a página mostrou de sensível não chega nos achados.
    private async Task<(BrowserStepResult Outcome, IReadOnlyList<A11yRuleResult>? Results)> AccessibilityAsync(
        IBrowserScenario browser, PlanStep step, List<string> notes, Func<string, string> redact, CancellationToken ct)
    {
        IReadOnlyList<string> rules = step.Text is null ? A11yRules.All : [step.Text];
        string snapshot;
        string? title = null;
        try
        {
            snapshot = redact(await browser.SnapshotAsync(_limits.MaxSnapshotChars, ct));
            if (rules.Contains(A11yRules.DocumentTitle)) title = redact((await browser.ObserveAsync(1, ct)).Title ?? "");
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            return (new BrowserStepResult(StepStates.Blocked, ExecutionCodes.StepError, "O retrato da página não pôde ser lido para conferir a acessibilidade."), null);
        }
        if (snapshot.Length >= _limits.MaxSnapshotChars)
        {
            var note = "O retrato da página foi cortado no limite de tamanho: a acessibilidade foi conferida só no começo dela.";
            if (!notes.Contains(note)) notes.Add(note);
        }

        var results = AccessibilityRules.Evaluate(snapshot, title, rules);
        var violated = results.Where(result => result.Status == A11yStatuses.Violated).ToList();
        if (violated.Count == 0) return (new BrowserStepResult(StepStates.Done), results);
        var summary = string.Join("; ", violated.Select(result => $"{result.Rule}: {result.Violations}"));
        return (new BrowserStepResult(StepStates.Unmet, ExecutionCodes.A11yViolation, summary), results);
    }

    // O mesmo texto vai para a evidência no disco: regra, resultado e achados, e nada do corpo da página.
    internal static string AccessibilityText(IReadOnlyList<A11yRuleResult> results)
    {
        var text = new StringBuilder();
        foreach (var result in results)
        {
            text.Append($"{result.Rule}: {result.Status}, {result.Checked} verificado(s), {result.Violations} violação(ões)\n");
            foreach (var finding in result.Findings) text.Append($"  - {finding}\n");
        }
        return text.ToString();
    }

    private static StepResult Skipped(int index, PlanStep step) => new(index, step.Kind, StepStates.Skipped, null, null, 0);

    private static ScenarioResult NotRun(PlanScenario scenario, string? code) => new(scenario.Id, scenario.Title, ScenarioStates.NotRun, code,
        code switch
        {
            null => null,
            ExecutionCodes.RunCancelled => "A execução foi cancelada antes deste cenário.",
            ExecutionCodes.TotalTimeout => "A execução passou do tempo máximo antes deste cenário.",
            ExecutionCodes.BrowserUnavailable => "O navegador não abriu, e nenhum cenário foi executado.",
            _ => "O ambiente não passou na conferência de rede, e nenhum cenário foi executado."
        },
        [], [], []);

    private (BrowserStep? Command, BrowserStepResult? Refusal) Build(PlanStep step, AssessmentRecord assessment, AssessmentCredentials? credentials)
    {
        var timeout = _limits.Step;
        switch (step.Kind)
        {
            case StepKinds.Open:
            {
                var baseUrl = new Uri(assessment.Environment.BaseUrl);
                // O plano já foi conferido, mas o que sai do motor para o navegador é conferido de novo: o caminho nunca muda a origem.
                if (!Uri.TryCreate(baseUrl, step.Path, out var url) || NetworkOrigins.Of(url) != NetworkOrigins.Of(baseUrl))
                    return (null, new BrowserStepResult(StepStates.Blocked, NetworkDenials.Origin, "O caminho sai da origem da aplicação."));
                return (new BrowserStep(step.Kind) { Url = url.AbsoluteUri, Timeout = timeout }, null);
            }
            case StepKinds.Fill when step.Secret is not null:
            {
                if (credentials is null)
                    return (null, new BrowserStepResult(StepStates.Blocked, ExecutionCodes.CredentialsMissing, ScenarioJudge.Reason(ExecutionCodes.CredentialsMissing)));
                var text = step.Secret == SecretRefs.Password ? credentials.Password : credentials.Username;
                return (new BrowserStep(step.Kind) { Target = step.Target, Text = text, Sensitive = true, Timeout = timeout }, null);
            }
            default:
                return (new BrowserStep(step.Kind)
                {
                    Target = step.Target, Text = step.Text, Path = step.Path, Method = step.Method, Status = step.Status, Timeout = timeout
                }, null);
        }
    }

    // O que o adaptador barrou conta mais do que o passo ter dado certo: uma escrita não declarada reprova o cenário, e uma
    // origem barrada numa chamada que a página precisa o bloqueia. Fonte e imagem de origem não listada só ficam anotadas.
    private static BrowserStepResult Settle(BrowserStepResult outcome, IReadOnlyList<RequestViolation> violations, List<string> notes, Func<string, string> redact)
    {
        RequestViolation? undeclared = null, blocking = null;
        foreach (var violation in violations)
        {
            if (violation.Code == ExecutionCodes.UndeclaredWrite) undeclared ??= violation;
            else if (BlockingTypes.Contains(violation.ResourceType, StringComparer.OrdinalIgnoreCase)) blocking ??= violation;
            else if (notes.Count < MaxNotes)
            {
                var note = Trim(redact($"{Closed(violation.Code, ExecutionCodes.StepError)} {violation.ResourceType} {violation.Origin}"));
                if (!notes.Contains(note)) notes.Add(note);
            }
        }
        if (undeclared is not null)
            return new BrowserStepResult(StepStates.Unmet, ExecutionCodes.UndeclaredWrite, $"{undeclared.Method} para {undeclared.Origin} não foi declarado pelo cenário.");
        // Navegação barrada derruba o passo com erro genérico: o que a explica é a requisição que o motor barrou.
        if (blocking is not null && (outcome.State == StepStates.Done || outcome is { State: StepStates.Blocked, Code: ExecutionCodes.StepError }))
            return new BrowserStepResult(StepStates.Blocked, Closed(blocking.Code, ExecutionCodes.StepError), $"{blocking.ResourceType} para {blocking.Origin} barrado.");
        return outcome;
    }

    private async Task<EvidenceRef?> CaptureAsync(
        AssessmentRecord assessment, IBrowserScenario browser, PlanScenario scenario, int index, string kind, Func<string, string> redact, long used, CancellationToken ct)
    {
        string text;
        try
        {
            text = redact(await browser.SnapshotAsync(_limits.MaxSnapshotChars, ct));
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            return null;
        }
        if (text.Length > _limits.MaxSnapshotChars) text = text[.._limits.MaxSnapshotChars] + "\n[retrato cortado no limite de tamanho]";
        var at = clock.UtcNow;
        var body = $"# cenário {scenario.Id}, passo {index + 1} ({kind}), {at:O}\n{text}\n";
        if (used + Encoding.UTF8.GetByteCount(body) > _limits.MaxEvidenceBytes) return null;
        var stored = artifacts.WriteEvidence(assessment.ProjectId, assessment.Id, scenario.Id, $"{index + 1:00}-snapshot.txt", body);
        return new EvidenceRef($"{scenario.Id}-{index + 1:00}", "snapshot", stored.File, stored.Sha256, stored.Bytes, index, at);
    }

    // Imagens por cenário: um fluxo longo não pode encher o disco com quadros quase iguais.
    public const int MaxImagesPerScenario = 12;

    private sealed class ImageTally
    {
        public int Count;
        public string? LastHash;
        public bool Stopped;
    }

    // A imagem é evidência do que a página mostrou depois do passo. O que ela não pode ser: um segredo em arquivo. Por isso o adaptador
    // cobre os campos da credencial e recusa a imagem se o valor dela está no texto da página. Quando não sai imagem, o cenário
    // segue como estava e uma nota diz por quê: faltar a foto não reprova nem aprova ninguém.
    private async Task<EvidenceRef?> CaptureImageAsync(
        AssessmentRecord assessment, IBrowserScenario browser, PlanScenario scenario, int index, ImageTally tally, List<string> notes, long used, CancellationToken ct)
    {
        if (tally.Stopped) return null;
        if (tally.Count >= MaxImagesPerScenario)
        {
            tally.Stopped = true;
            notes.Add($"Imagens da tela: só as {MaxImagesPerScenario} primeiras deste cenário foram guardadas.");
            return null;
        }
        EvidenceShot shot;
        try
        {
            shot = await browser.CaptureEvidenceAsync(ct);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            return null;
        }
        if (shot.Refused == EvidenceRefusals.SecretOnPage)
        {
            tally.Stopped = true;
            notes.Add($"Imagem da tela do passo {index + 1} não guardada, nem as dos passos seguintes: o valor da credencial de teste aparece no texto da página, e uma tarja sobre um campo não o cobriria.");
            return null;
        }
        if (shot.Png is not { Length: > 0 } png) return null;
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png));
        // A tela que não mudou desde o passo anterior não é outra evidência.
        if (hash == tally.LastHash) return null;
        if (used + png.Length > _limits.MaxEvidenceBytes)
        {
            tally.Stopped = true;
            notes.Add("Imagens da tela: o limite de tamanho das evidências da avaliação foi atingido, e as imagens deste ponto em diante não foram guardadas.");
            return null;
        }
        var at = clock.UtcNow;
        var stored = artifacts.WriteEvidenceImage(assessment.ProjectId, assessment.Id, scenario.Id, $"{index + 1:00}-screenshot.png", png);
        tally.Count++;
        tally.LastHash = hash;
        return new EvidenceRef($"{scenario.Id}-{index + 1:00}-img", "screenshot", stored.File, stored.Sha256, stored.Bytes, index, at);
    }

    private static string Trim(string text) => text.Length <= MaxDetail ? text : text[..MaxDetail];

    private static IReadOnlyList<string> Limitations(AssessmentRecord assessment, AssessmentPlan plan, bool liveView, BrowserViewport? viewport, bool images)
    {
        var list = new List<string>
        {
            "O navegador é um processo do computador com perfil temporário. Não há isolamento de rede nem de sistema além da guarda de origens.",
            images
                ? "As evidências são retratos de acessibilidade em texto, com a senha de teste trocada por um marcador, e imagens da tela (PNG). Não há vídeo."
                : "As evidências desta execução são retratos de acessibilidade em texto, com a senha de teste trocada por um marcador. Não há captura de tela nem vídeo."
        };
        if (images)
            list.Add("As imagens mostram o que a página mostrou, com os valores digitados no plano. Só a senha e o campo em que a credencial de teste foi digitada saem cobertos, e a imagem não é guardada se o valor da credencial aparece no texto da página.");
        // O tamanho padrão não precisa de aviso; um tamanho escolhido muda o que a página mostra, e o relatório diz qual foi.
        if (viewport is not null && viewport.Id != BrowserViewports.Default.Id)
            list.Add($"Janela do navegador: {viewport.Width}×{viewport.Height}. Um layout que muda com a largura só foi visto neste tamanho.");
        if (liveView)
            list.Add("A visualização ao vivo mostrou quadros da página, só na memória do motor e com a senha e o campo da credencial de teste cobertos. Nenhum quadro foi gravado nem entra no relatório.");
        // O relatório corta cada limite em uma frase curta: dois limites curtos dizem mais que um comprido cortado.
        if (plan.Scenarios.Any(scenario => scenario.Steps.Any(step => step.Kind == StepKinds.A11y)))
        {
            list.Add("Acessibilidade: só as regras do plano, sobre o retrato da página. Contraste, teclado, foco e idioma não foram avaliados.");
            list.Add("Nenhuma violação achada não quer dizer que a página é acessível.");
        }
        if (assessment.Environment.Kind != EnvironmentKinds.Local)
            list.Add("O ambiente pode ter dados pessoais reais: as evidências guardam o texto que a página mostrou. Quem controla os dados decide se aquele ambiente pode ser registrado.");
        return list;
    }
}
