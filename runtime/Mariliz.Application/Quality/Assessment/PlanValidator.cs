using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mariliz.Application.Integrations;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Quality.Assessment;

public sealed record PlanCheck(AssessmentPlan? Plan, string? Hash, IReadOnlyList<PlanProblem> Problems)
{
    public bool Accepted => Plan is not null && Problems.Count == 0;
}

public static class PlanHash
{
    // Sobre o plano já normalizado: dois planos que dizem a mesma coisa têm o mesmo hash.
    public static string Of(AssessmentPlan plan) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(plan, IntegrationJson.Options)))).ToLowerInvariant();
}

/// <summary>
/// Confere o plano sem modelo e sem rede: todo passo está no vocabulário, todo cenário afirma algo verificável, nenhum caminho
/// sai da origem da aplicação e nenhum segredo aparece em texto. Um plano com qualquer problema não é aceito, e o que o motor
/// aceita é o plano normalizado, que é o que se grava, se aprova e se executa.
/// </summary>
public static partial class PlanValidator
{
    public const int MaxScenarios = 30;
    public const int MaxSteps = 60;
    public const int MaxWrites = 10;
    public const int MaxTitle = 120;
    public const int MaxText = 500;
    public const int MaxPath = 500;
    public const int MaxLocatorValue = 200;
    public const int MaxProblems = 50;
    public const int MaxBody = 2000;
    public const int MaxShape = 20;
    public const int MaxScenarioText = 300;
    public const int MaxAcceptance = 10;
    public const int MaxOrigin = 120;

    private static readonly string[] WriteMethods = ["POST", "PUT", "PATCH", "DELETE"];
    private static readonly string[] ResponseMethods = ["GET", "HEAD", "POST", "PUT", "PATCH", "DELETE"];

    // Quais campos cada passo exige e quais aceita a mais. O resto é "campo que não pertence a este passo".
    private static readonly Dictionary<string, (string[] Required, string[] Optional)> Fields = new()
    {
        [StepKinds.Open] = (["path"], []),
        [StepKinds.Click] = (["target"], []),
        [StepKinds.Fill] = (["target"], ["text", "secret"]),
        [StepKinds.Select] = (["target", "text"], []),
        [StepKinds.Check] = (["target"], []),
        [StepKinds.Press] = (["text"], []),
        [StepKinds.WaitVisible] = (["target"], []),
        [StepKinds.WaitText] = (["text"], []),
        [StepKinds.WaitUrl] = (["path"], []),
        [StepKinds.WaitResponse] = (["path", "status"], ["method"]),
        [StepKinds.ConsoleClean] = ([], []),
        [StepKinds.Request] = (["path", "method", "status"], ["auth", "body", "shape"]),
        [StepKinds.A11y] = ([], ["text"])
    };

    public static PlanCheck Check(AssessmentPlan? plan, ValueRedactor? secrets = null)
    {
        var problems = new List<PlanProblem>();
        void Add(string code, string where, string message)
        {
            if (problems.Count < MaxProblems) problems.Add(new PlanProblem(code, where, message));
        }

        if (plan is null || plan.Scenarios is null || plan.Scenarios.Count == 0)
        {
            Add(PlanProblems.Empty, "scenarios", "O plano precisa ter ao menos um cenário.");
            return new PlanCheck(null, null, problems);
        }
        if (plan.Contract != PlanContract.Version)
            Add(PlanProblems.Contract, "contract", $"O contrato do plano precisa ser {PlanContract.Version}.");
        if (plan.Scenarios.Count > MaxScenarios)
            Add(PlanProblems.TooManyScenarios, "scenarios", $"Um plano aceita no máximo {MaxScenarios} cenários.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var scenarios = new List<PlanScenario>();
        for (var index = 0; index < plan.Scenarios.Count && index < MaxScenarios; index++)
        {
            var scenario = plan.Scenarios[index];
            var at = $"scenarios[{index}]";
            if (scenario is null)
            {
                Add(PlanProblems.ScenarioInvalid, at, "Cenário vazio.");
                continue;
            }
            if (!ScenarioIdShape().IsMatch(scenario.Id ?? ""))
                Add(PlanProblems.ScenarioId, at, "O id do cenário usa letras minúsculas, números e hífen, de 1 a 40 caracteres.");
            else if (ReservedName().IsMatch(scenario.Id!))
                Add(PlanProblems.ScenarioId, at, "Esse id é nome reservado do sistema de arquivos. Use outro.");
            else if (!seen.Add(scenario.Id!))
                Add(PlanProblems.ScenarioDuplicate, at, $"O id {scenario.Id} aparece mais de uma vez.");
            if (string.IsNullOrWhiteSpace(scenario.Title) || scenario.Title.Length > MaxTitle || scenario.Title.Any(char.IsControl))
                Add(PlanProblems.ScenarioTitle, at, $"O título do cenário precisa ter de 1 a {MaxTitle} caracteres.");
            else if (Leaks(secrets, scenario.Title))
                Add(PlanProblems.SecretInText, at, SecretMessage);

            var steps = scenario.Steps ?? [];
            if (steps.Count == 0 || steps.Count > MaxSteps)
                Add(PlanProblems.ScenarioSteps, at, $"Um cenário precisa ter de 1 a {MaxSteps} passos.");
            if (!steps.Any(step => step is not null && StepKinds.IsExpectation(step.Kind ?? "")))
                Add(PlanProblems.NoExpectation, at, "O cenário não afirma nada: acrescente ao menos uma expectativa (wait_visible, wait_text, wait_url, wait_response ou console_clean). Abrir a página não prova que ela funciona.");

            // Sem abrir a aplicação, uma expectativa descreveria uma página em branco. Um cenário de API não abre página nenhuma.
            var first = steps.Count > 0 ? steps[0]?.Kind : null;
            if (steps.Count > 0 && first is not (StepKinds.Open or StepKinds.Request))
                Add(PlanProblems.OpenFirst, at, "O primeiro passo do cenário é open (ou request, num cenário só de API): toda expectativa precisa ser sobre a aplicação aberta.");
            if (first == StepKinds.Request && steps.Any(step => step is not null && step.Kind != StepKinds.Request))
                Add(PlanProblems.ApiMixed, at, "Um cenário que começa com request é só de API: nenhuma página é aberta para os outros passos. Comece com open para misturar.");

            var normalizedSteps = new List<PlanStep>();
            for (var stepIndex = 0; stepIndex < steps.Count && stepIndex < MaxSteps; stepIndex++)
                normalizedSteps.Add(CheckStep(steps[stepIndex], $"{at}.steps[{stepIndex}]", secrets, Add));

            var writes = new List<DeclaredWrite>();
            var declared = scenario.Writes ?? [];
            if (declared.Count > MaxWrites)
                Add(PlanProblems.WriteInvalid, $"{at}.writes", $"Um cenário declara no máximo {MaxWrites} requisições de escrita.");
            for (var writeIndex = 0; writeIndex < declared.Count && writeIndex < MaxWrites; writeIndex++)
            {
                var write = declared[writeIndex];
                var where = $"{at}.writes[{writeIndex}]";
                var method = write?.Method?.ToUpperInvariant();
                if (method is null || !WriteMethods.Contains(method))
                    Add(PlanProblems.WriteInvalid, where, "O método de uma escrita declarada é POST, PUT, PATCH ou DELETE.");
                else if (!ExactPath(write!.Path))
                    Add(PlanProblems.PathInvalid, where, "O caminho de uma escrita declarada começa com / e não tem consulta nem fragmento.");
                else if (Leaks(secrets, write.Path))
                    Add(PlanProblems.SecretInText, where, SecretMessage);
                else
                    writes.Add(new DeclaredWrite(method, write.Path));
            }

            // Uma requisição de escrita da API vale como qualquer outra escrita: precisa estar declarada, com método e caminho exatos.
            for (var stepIndex = 0; stepIndex < normalizedSteps.Count; stepIndex++)
            {
                var requested = normalizedSteps[stepIndex];
                if (requested.Kind != StepKinds.Request || requested.Method is null || !WriteMethods.Contains(requested.Method) || requested.Path is null) continue;
                var bare = requested.Path.Split('?')[0];
                if (!writes.Any(write => write.Method == requested.Method && write.Path == bare))
                    Add(PlanProblems.ApiWriteNotDeclared, $"{at}.steps[{stepIndex}]", $"A requisição {requested.Method} {bare} altera dados e o cenário não a declarou em writes, com método e caminho exatos.");
            }
            var meta = CheckMeta(scenario, at, secrets, Add);
            scenarios.Add(new PlanScenario(scenario.Id ?? "", scenario.Title ?? "", normalizedSteps, writes, meta.Objective, meta.Criticality, meta.Risk, meta.Acceptance, meta.Origin));
        }

        if (problems.Count > 0) return new PlanCheck(null, null, problems);
        var normalized = new AssessmentPlan(PlanContract.Version, scenarios);
        return new PlanCheck(normalized, PlanHash.Of(normalized), problems);
    }

    private sealed record ScenarioMeta(string? Objective, string? Criticality, string? Risk, IReadOnlyList<string>? Acceptance, string? Origin);

    // Os campos que dizem por que o cenário existe. Todos opcionais; o que vem vazio sai do plano, para o plano antigo seguir com o mesmo hash.
    private static ScenarioMeta CheckMeta(PlanScenario scenario, string at, ValueRedactor? secrets, Action<string, string, string> add)
    {
        string? Text(string? value, string field, int max)
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed)) return null;
            if (trimmed.Length > max || trimmed.Any(char.IsControl))
            {
                add(PlanProblems.ScenarioField, $"{at}.{field}", $"O campo {field} do cenário tem no máximo {max} caracteres e não leva quebra de linha.");
                return null;
            }
            if (Leaks(secrets, trimmed))
            {
                add(PlanProblems.SecretInText, $"{at}.{field}", SecretMessage);
                return null;
            }
            return trimmed;
        }

        string? criticality = null;
        if (!string.IsNullOrWhiteSpace(scenario.Criticality))
        {
            criticality = scenario.Criticality.Trim().ToLowerInvariant();
            if (!Criticalities.All.Contains(criticality))
            {
                add(PlanProblems.ScenarioField, $"{at}.criticality", $"A criticidade do cenário é {string.Join(", ", Criticalities.All)}.");
                criticality = null;
            }
        }

        var criteria = new List<string>();
        var declared = scenario.Acceptance ?? [];
        if (declared.Count > MaxAcceptance)
            add(PlanProblems.ScenarioField, $"{at}.acceptance", $"Um cenário tem no máximo {MaxAcceptance} critérios de aceite.");
        for (var i = 0; i < declared.Count && i < MaxAcceptance; i++)
        {
            if (Text(declared[i], $"acceptance[{i}]", MaxScenarioText) is { } criterion) criteria.Add(criterion);
        }

        return new ScenarioMeta(
            Text(scenario.Objective, "objective", MaxScenarioText), criticality, Text(scenario.Risk, "risk", MaxScenarioText),
            criteria.Count > 0 ? criteria : null, Text(scenario.Origin, "origin", MaxOrigin));
    }

    private const string SecretMessage = "O texto traz a senha de teste. Use a referência à credencial (secret) em vez de escrevê-la no plano.";

    private static PlanStep CheckStep(PlanStep? step, string at, ValueRedactor? secrets, Action<string, string, string> add)
    {
        if (step is null || !Fields.TryGetValue(step.Kind ?? "", out var allowed))
        {
            add(PlanProblems.StepKind, at, $"O passo precisa ser um destes: {string.Join(", ", StepKinds.All)}.");
            return step ?? new PlanStep("");
        }

        var present = new Dictionary<string, bool>
        {
            ["target"] = step.Target is not null,
            ["text"] = step.Text is not null,
            ["secret"] = step.Secret is not null,
            ["path"] = step.Path is not null,
            ["method"] = step.Method is not null,
            ["status"] = step.Status is not null,
            ["auth"] = step.Auth is not null,
            ["body"] = step.Body is not null,
            ["shape"] = step.Shape is not null
        };
        foreach (var field in allowed.Required.Where(field => !present[field]))
            add(PlanProblems.StepField, at, $"O passo {step.Kind} precisa do campo {field}.");
        foreach (var field in present.Where(entry => entry.Value).Select(entry => entry.Key).Except(allowed.Required).Except(allowed.Optional))
            add(PlanProblems.StepUnexpected, at, $"O campo {field} não pertence ao passo {step.Kind}.");

        if (step.Kind == StepKinds.Fill && present["text"] == present["secret"])
            add(PlanProblems.StepField, at, "O passo fill precisa de text (um valor literal) ou de secret (usuário ou senha da credencial de teste), um dos dois.");
        if (step.Secret is not null && !SecretRefs.IsKnown(step.Secret))
            add(PlanProblems.SecretRef, at, "A referência de segredo é username ou password.");

        if (step.Target is not null) CheckLocator(step.Target, at, secrets, add);
        if (step.Text is not null)
        {
            if (string.IsNullOrWhiteSpace(step.Text)) add(PlanProblems.TextInvalid, at, "O texto não pode ser vazio: uma expectativa vazia casa com qualquer página.");
            else if (step.Text.Length > MaxText) add(PlanProblems.TextTooLong, at, $"O texto tem no máximo {MaxText} caracteres.");
            else if (step.Text.Any(char.IsControl)) add(PlanProblems.TextInvalid, at, "O texto não pode ter caracteres de controle.");
            else if (Leaks(secrets, step.Text)) add(PlanProblems.SecretInText, at, SecretMessage);
            else if (step.Kind == StepKinds.Fill && step.Target is { } target && SecretField().IsMatch(target.Value ?? ""))
                add(PlanProblems.SecretInText, at, "O campo parece pedir um segredo. Use a referência à credencial (secret) em vez de escrever o valor no plano.");
            if (step.Kind == StepKinds.Press && !PlanKeys.All.Contains(step.Text))
                add(PlanProblems.KeyUnknown, at, $"A tecla precisa ser uma destas: {string.Join(", ", PlanKeys.All)}.");
            if (step.Kind == StepKinds.A11y && !A11yRules.All.Contains(step.Text))
                add(PlanProblems.A11yRule, at, $"A regra de acessibilidade precisa ser uma destas: {string.Join(", ", A11yRules.All)}. Sem texto, o passo confere todas.");
        }
        if (step.Path is not null)
        {
            var ok = step.Kind is StepKinds.Open or StepKinds.Request ? RootedPath(step.Path) : ExactPath(step.Path);
            if (!ok)
                add(PlanProblems.PathInvalid, at, step.Kind is StepKinds.Open or StepKinds.Request
                    ? "O caminho começa com uma barra e fica na própria origem da aplicação (nada de // ou endereço completo)."
                    : "O caminho começa com uma barra e não tem consulta nem fragmento.");
            else if (Leaks(secrets, step.Path)) add(PlanProblems.SecretInText, at, SecretMessage);
            else if (step.Kind == StepKinds.Request && QuerySecret().IsMatch(step.Path))
                add(PlanProblems.SecretInText, at, "A consulta parece levar um segredo. A credencial de teste vai por auth (basic) ou pelos marcadores do corpo, nunca no endereço.");
        }
        if (step.Status is { } status && status is < 100 or > 599)
            add(PlanProblems.StatusInvalid, at, "O código de resposta fica entre 100 e 599.");
        var method = step.Method?.ToUpperInvariant();
        if (step.Kind == StepKinds.WaitResponse)
        {
            method ??= "GET";
            if (!ResponseMethods.Contains(method)) add(PlanProblems.MethodInvalid, at, "O método é GET, HEAD, POST, PUT, PATCH ou DELETE.");
        }
        else if (step.Kind == StepKinds.Request && method is not null && !ResponseMethods.Contains(method))
            add(PlanProblems.MethodInvalid, at, "O método é GET, HEAD, POST, PUT, PATCH ou DELETE.");

        if (step.Kind == StepKinds.Request) CheckRequest(step, method, at, secrets, add);

        return step with
        {
            Method = step.Kind is StepKinds.WaitResponse or StepKinds.Request ? method : null,
            Shape = step.Shape is { Count: > 0 } ? step.Shape : null
        };
    }

    private static void CheckRequest(PlanStep step, string? method, string at, ValueRedactor? secrets, Action<string, string, string> add)
    {
        if (step.Auth is not null && step.Auth != ApiPlan.BasicAuth)
            add(PlanProblems.ApiAuth, at, $"A autenticação é {ApiPlan.BasicAuth} (usuário e senha de teste) ou fica de fora.");

        var readOnly = method is "GET" or "HEAD";
        if (step.Body is { } body)
        {
            if (readOnly) add(PlanProblems.ApiBody, at, $"Uma requisição {method} não leva corpo.");
            else CheckBody(body, at, secrets, add);
        }

        if (step.Shape is not { } shape) return;
        if (method == "HEAD") add(PlanProblems.ApiShape, at, "Uma resposta a HEAD não tem corpo: não há forma para conferir.");
        if (shape.Count > MaxShape) add(PlanProblems.ApiShape, at, $"A forma do corpo confere no máximo {MaxShape} caminhos.");
        foreach (var check in shape.Take(MaxShape))
        {
            if (check is null || !ShapePath().IsMatch(check.Path ?? "") || check.Path!.Length > MaxLocatorValue)
                add(PlanProblems.ApiShape, at, "O caminho da forma usa propriedades separadas por ponto (itens.0.id) ou $ para a raiz do corpo.");
            else if (!ApiPlan.ShapeTypes.Contains(check.Type ?? ""))
                add(PlanProblems.ApiShape, at, $"O tipo precisa ser um destes: {string.Join(", ", ApiPlan.ShapeTypes)}.");
        }
    }

    private static void CheckBody(string body, string at, ValueRedactor? secrets, Action<string, string, string> add)
    {
        if (body.Length > MaxBody || body.Any(char.IsControl))
        {
            add(PlanProblems.ApiBody, at, $"O corpo tem de 1 a {MaxBody} caracteres, em uma linha, sem caracteres de controle.");
            return;
        }
        foreach (Match marker in Marker().Matches(body))
            if (!ApiPlan.Placeholders.Contains(marker.Value))
                add(PlanProblems.ApiBody, at, $"O marcador {marker.Value} não existe. Os marcadores são {string.Join(" e ", ApiPlan.Placeholders)}.");
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 16 });
        }
        catch (JsonException)
        {
            add(PlanProblems.ApiBody, at, "O corpo não é um JSON válido. Os marcadores da credencial ficam dentro de aspas.");
            return;
        }
        using (document)
        {
            if (Leaks(secrets, body)) add(PlanProblems.SecretInText, at, SecretMessage);
            else if (HasLiteralSecret(document.RootElement))
                add(PlanProblems.SecretInText, at, "Um campo do corpo parece pedir um segredo. Use o marcador {{username}} ou {{password}} em vez de escrever o valor no plano.");
        }
    }

    // Um campo com nome de segredo e valor literal: o plano escreveria a senha. Só o marcador da credencial é aceito.
    private static bool HasLiteralSecret(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (SecretField().IsMatch(property.Name) && property.Value.ValueKind == JsonValueKind.String
                        && property.Value.GetString() is { Length: > 0 } value && !ApiPlan.Placeholders.Contains(value))
                        return true;
                    if (HasLiteralSecret(property.Value)) return true;
                }
                return false;
            case JsonValueKind.Array:
                return element.EnumerateArray().Any(HasLiteralSecret);
            default:
                return false;
        }
    }

    private static void CheckLocator(StepLocator locator, string at, ValueRedactor? secrets, Action<string, string, string> add)
    {
        if (!LocatorKinds.All.Contains(locator.By ?? ""))
            add(PlanProblems.LocatorInvalid, at, "O localizador é por role, label ou testid. Seletor CSS e posição não são aceitos.");
        else if (locator.By == LocatorKinds.Role && !LocatorKinds.Roles.Contains(locator.Role ?? ""))
            add(PlanProblems.LocatorInvalid, at, $"A role precisa ser uma destas: {string.Join(", ", LocatorKinds.Roles)}.");
        else if (locator.By != LocatorKinds.Role && locator.Role is not null)
            add(PlanProblems.LocatorInvalid, at, "A role só vale no localizador por role.");
        if (string.IsNullOrWhiteSpace(locator.Value) || locator.Value.Length > MaxLocatorValue || locator.Value.Any(char.IsControl))
            add(PlanProblems.LocatorInvalid, at, $"O nome do localizador tem de 1 a {MaxLocatorValue} caracteres, sem controle.");
        else if (Leaks(secrets, locator.Value))
            add(PlanProblems.SecretInText, at, SecretMessage);
    }

    private static bool Leaks(ValueRedactor? secrets, string text) => secrets is { IsEmpty: false } && secrets.Redact(text) != text;

    private static bool RootedPath(string path) => path.Length <= MaxPath && RootedShape().IsMatch(path);

    private static bool ExactPath(string? path) => path is not null && path.Length <= MaxPath && RootedShape().IsMatch(path) && !path.Contains('?');

    // Uma barra e depois qualquer coisa que não seja outra barra: // seria o endereço de outro servidor. Sem barra invertida,
    // espaço, controle nem fragmento.
    [GeneratedRegex(@"\A/(?!/)[\x21-\x7e-[\\#]]*\z")]
    private static partial Regex RootedShape();

    // No Windows estes nomes são dispositivos, mesmo com extensão.
    [GeneratedRegex(@"\A(con|prn|aux|nul|com[0-9]|lpt[0-9])\z")]
    private static partial Regex ReservedName();

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9-]{0,39}\z")]
    private static partial Regex ScenarioIdShape();

    [GeneratedRegex(@"senha|password|passwd|passcode|secret|segredo|token|\bcvv\b|\bpin\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretField();

    // Um parâmetro de consulta com nome de segredo e algum valor.
    [GeneratedRegex(@"[?&][^=&]*(senha|password|passwd|passcode|secret|segredo|token|api[-_]?key)[^=&]*=[^&]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuerySecret();

    [GeneratedRegex(@"\{\{[^{}]*\}\}")]
    private static partial Regex Marker();

    [GeneratedRegex(@"\A(\$|[A-Za-z0-9_-]+(\.[A-Za-z0-9_-]+)*)\z")]
    private static partial Regex ShapePath();
}

public static class PlanProblems
{
    public const string Empty = "PLAN_EMPTY";
    public const string Contract = "PLAN_CONTRACT";
    public const string Unreadable = "PLAN_UNREADABLE";
    public const string TooManyScenarios = "PLAN_TOO_MANY_SCENARIOS";
    public const string ScenarioInvalid = "SCENARIO_INVALID";
    public const string ScenarioId = "SCENARIO_ID_INVALID";
    public const string ScenarioDuplicate = "SCENARIO_ID_DUPLICATE";
    public const string ScenarioTitle = "SCENARIO_TITLE_INVALID";
    public const string ScenarioField = "SCENARIO_FIELD_INVALID";
    public const string ScenarioSteps = "SCENARIO_STEPS_INVALID";
    public const string NoExpectation = "SCENARIO_WITHOUT_EXPECTATION";
    public const string OpenFirst = "SCENARIO_OPEN_FIRST";
    public const string StepKind = "STEP_KIND_UNKNOWN";
    public const string StepField = "STEP_FIELD_MISSING";
    public const string StepUnexpected = "STEP_FIELD_UNEXPECTED";
    public const string SecretRef = "STEP_SECRET_REF_UNKNOWN";
    public const string SecretInText = "PLAN_SECRET_IN_TEXT";
    public const string LocatorInvalid = "LOCATOR_INVALID";
    public const string PathInvalid = "PATH_INVALID";
    public const string TextTooLong = "TEXT_TOO_LONG";
    public const string TextInvalid = "TEXT_INVALID";
    public const string KeyUnknown = "KEY_UNKNOWN";
    public const string StatusInvalid = "STATUS_INVALID";
    public const string MethodInvalid = "METHOD_INVALID";
    public const string WriteInvalid = "WRITE_INVALID";
    public const string ApiMixed = "SCENARIO_API_MIXED";
    public const string ApiWriteNotDeclared = "API_WRITE_NOT_DECLARED";
    public const string ApiBody = "API_BODY_INVALID";
    public const string ApiShape = "API_SHAPE_INVALID";
    public const string ApiAuth = "API_AUTH_INVALID";
    public const string A11yRule = "A11Y_RULE_UNKNOWN";
}
