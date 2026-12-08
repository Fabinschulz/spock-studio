namespace Mariliz.Application.Quality.Assessment;

public static class PlanContract
{
    public const string Version = "quality.plan.v1";
}

// O vocabulário é fechado: o motor executa estes passos e nenhum outro. Um plano, venha de quem vier, não ganha poder além disto.
public static class StepKinds
{
    public const string Open = "open";
    public const string Click = "click";
    public const string Fill = "fill";
    public const string Select = "select";
    public const string Check = "check";
    public const string Press = "press";

    // As cinco que seguem são as expectativas: o que o cenário afirma sobre a aplicação.
    public const string WaitVisible = "wait_visible";
    public const string WaitText = "wait_text";
    public const string WaitUrl = "wait_url";
    public const string WaitResponse = "wait_response";
    public const string ConsoleClean = "console_clean";

    public static readonly IReadOnlyList<string> All = [Open, Click, Fill, Select, Check, Press, WaitVisible, WaitText, WaitUrl, WaitResponse, ConsoleClean];

    public static bool IsExpectation(string kind) => kind is WaitVisible or WaitText or WaitUrl or WaitResponse or ConsoleClean;
}

// Seletor CSS e posição não existem de propósito: só o que a pessoa vê e o que a aplicação declara para teste.
public static class LocatorKinds
{
    public const string Role = "role";
    public const string Label = "label";
    public const string TestId = "testid";

    public static readonly IReadOnlyList<string> All = [Role, Label, TestId];

    public static readonly IReadOnlyList<string> Roles =
    [
        "button", "link", "textbox", "checkbox", "radio", "combobox", "listbox", "option", "heading", "tab", "menuitem", "switch",
        "searchbox", "spinbutton", "slider", "dialog", "alert", "row", "cell", "img"
    ];
}

// O segredo entra no passo só por referência. O valor é resolvido pelo motor na hora e nunca passa pelo plano.
public static class SecretRefs
{
    public const string Username = "username";
    public const string Password = "password";

    public static bool IsKnown(string? name) => name is Username or Password;
}

public static class PlanKeys
{
    public static readonly IReadOnlyList<string> All = ["Enter", "Tab", "Escape", "ArrowDown", "ArrowUp", "ArrowLeft", "ArrowRight", "Backspace", "Delete", "Space"];
}

/// <param name="By">role, label ou testid.</param>
/// <param name="Role">Só com <c>role</c>.</param>
/// <param name="Value">O nome acessível (role), o texto do rótulo (label) ou o identificador de teste (testid).</param>
public sealed record StepLocator(string By, string? Role, string Value);

/// <param name="Text">Texto literal: o que digitar (fill), a opção (select), a tecla (press) ou o texto esperado (wait_text).</param>
/// <param name="Secret">Referência ao usuário ou à senha de teste; só no passo fill e nunca junto de <paramref name="Text"/>.</param>
/// <param name="Path">Caminho a partir da raiz da origem da aplicação, como /pedidos (open e wait_url, e wait_response).</param>
/// <param name="Method">Só em wait_response; sem ele vale GET.</param>
public sealed record PlanStep(string Kind, StepLocator? Target = null, string? Text = null, string? Secret = null, string? Path = null, string? Method = null, int? Status = null);

/// <summary>Uma requisição que não é de leitura e que o cenário declara que vai acontecer, com método e caminho exatos.</summary>
public sealed record DeclaredWrite(string Method, string Path);

public sealed record PlanScenario(string Id, string Title, IReadOnlyList<PlanStep> Steps, IReadOnlyList<DeclaredWrite>? Writes = null);

public sealed record AssessmentPlan(string Contract, IReadOnlyList<PlanScenario> Scenarios);

public sealed record PlanProblem(string Code, string Where, string Message);

/// <param name="Hash">SHA-256 do plano já normalizado. A execução só roda o plano cujo hash a pessoa aprovou.</param>
public sealed record StoredPlan(string Hash, DateTimeOffset At, AssessmentPlan Plan);
