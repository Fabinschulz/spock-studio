namespace Mariliz.Application.Audit;

public static class AuditCategories
{
    public const string Access = "access";
    public const string Context = "context";
    public const string Credential = "credential";
    public const string Read = "read";
    public const string Decision = "decision";
    public const string Change = "change";
    public const string Model = "model";

    public static readonly IReadOnlyList<(string Id, string Label)> All =
    [
        (Access, "Acesso a fontes"),
        (Context, "Contexto de IA"),
        (Credential, "Conexões"),
        (Read, "Leituras de fontes"),
        (Decision, "Decisões"),
        (Change, "Mudanças no projeto"),
        (Model, "Uso de modelo")
    ];
}
