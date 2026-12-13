using System.Globalization;
using System.Text;

namespace Mariliz.Application.Quality.Assessment.Data;

/// <summary>
/// A parte do relatório sobre os dados de teste: o que o Spock criou no banco de teste, o que limpou, o que sobrou e o isolamento dito
/// como é. Sai só do inventário gravado, e nunca traz o valor de uma coluna: só a tabela e a chave da linha (a chave de nome sensível sai
/// mascarada).
/// </summary>
public static class DataReportSection
{
    public const string Masked = "(omitido)";

    public static void Write(StringBuilder text, DataInventory inventory)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        Line("### Dados de teste");
        Line();
        Line($"O Spock escreveu no banco de teste `{Code(inventory.ConnectionId)}` ({Code(inventory.Engine)}) só pelo plano de dados que a pessoa aprovou (`{Short(inventory.PlanHash)}`), "
            + "por inserções tipadas e sem SQL livre, e só apagou linhas do inventário abaixo.");
        Line();
        Line($"Isolamento: {AssessmentReportRenderer.Inline(DataIsolation.Statement(inventory.Isolation))}"
            + (inventory.Note is { Length: > 0 } note ? $" Descrição dada pela pessoa: {AssessmentReportRenderer.Inline(note)}." : ""));
        Line();
        Line($"Criadas: {inventory.Created}. Apagadas: {inventory.Cleaned}. Ainda no banco: {TestDataService.Cleanable(inventory)}"
            + (inventory.Entries.Count(entry => entry.State == InventoryStates.Pending) is > 0 and var unknown
                ? $". De estado desconhecido: {unknown} (o motor parou no meio de uma inserção; confira no banco)"
                : "")
            + ".");
        if (inventory.PrepareCode is { } prepare)
        {
            Line();
            Line($"A preparação parou: {AssessmentReportRenderer.Inline(Reason(prepare))} (`{Code(prepare)}`). Nenhum cenário rodou.");
        }
        if (inventory.CleanupCode is { } cleanup)
        {
            Line();
            Line($"A limpeza não terminou: {AssessmentReportRenderer.Inline(Reason(cleanup))} (`{Code(cleanup)}`). As linhas abaixo marcadas como não apagadas continuam no banco: apague-as pela tela de dados de teste.");
        }
        Line();
        if (inventory.Entries.Count == 0)
        {
            Line("Nenhuma linha foi criada.");
            Line();
            return;
        }
        Line("| # | Operação | Tabela | Chave | Estado |");
        Line("| --- | --- | --- | --- | --- |");
        foreach (var entry in inventory.Entries)
            Line($"| {entry.Seq} | {AssessmentReportRenderer.Inline(entry.OpId)} | {AssessmentReportRenderer.Inline(entry.Table)} | {KeyText(entry)} | {StateLabel(entry)} |");
        Line();
        Line("A limpeza apaga na ordem inversa da criação e pela chave inteira da tabela. Se a aplicação criou linhas ligadas às do Spock, o banco recusa a exclusão: a linha fica e o Spock não apaga em cascata.");
        Line();
    }

    // As chaves de nome sensível saem mascaradas: o relatório pode ir para quem não deve ver o valor.
    public static string KeyText(InventoryEntry entry) => entry.Key.Count == 0
        ? "-"
        : string.Join(", ", entry.Key.Select(part => $"{AssessmentReportRenderer.Inline(part.Column)}={AssessmentReportRenderer.Inline(DataSensitivity.IsSensitive(part.Column) ? Masked : part.Value)}"));

    private static string StateLabel(InventoryEntry entry) => entry.State switch
    {
        InventoryStates.Created => "criada, ainda no banco",
        InventoryStates.Cleaned => "criada e apagada",
        InventoryStates.Missing => "criada; já não existia na limpeza",
        InventoryStates.CleanupFailed => "criada, não apagada" + (entry.Code is { } code ? $" ({Code(code)})" : ""),
        InventoryStates.Failed => "recusada pelo banco" + (entry.Code is { } failed ? $" ({Code(failed)})" : ""),
        InventoryStates.Pending => "estado desconhecido",
        _ => entry.State
    };

    public static string Reason(string code) => code switch
    {
        DataWriteCodes.Unique => "uma linha do plano repete um valor que o banco exige único",
        DataWriteCodes.ForeignKey => "uma linha aponta para outra que não existe (ou é apontada por uma que ainda existe)",
        DataWriteCodes.NotNull => "uma coluna obrigatória ficou sem valor",
        DataWriteCodes.Check => "um valor não passou numa regra da tabela",
        DataWriteCodes.ValueRejected => "o banco não aceitou um valor",
        DataWriteCodes.Permission => "a credencial de escrita não tem permissão para essa operação",
        DataWriteCodes.Authentication => "o banco recusou a credencial de escrita",
        DataWriteCodes.Connection => "não foi possível falar com o banco",
        DataWriteCodes.Timeout => "o banco demorou demais",
        DataWriteCodes.SchemaChanged => "o schema do banco mudou desde a criação",
        DataWriteCodes.DeleteAmbiguous => "mais de uma linha casaria com a chave: nada foi apagado",
        DataErrors.PlanInvalid => "o plano de dados não confere mais com o schema atual do banco",
        DataErrors.SchemaUnavailable => "não foi possível ler o schema do banco",
        DataErrors.ConnectionUnavailable => "a conexão do banco não está mais disponível",
        DataWriteCodes.PrepareFailed => "falha inesperada ao preparar os dados",
        _ => "o banco recusou a operação"
    };

    private static string Code(string value) => AssessmentReportRenderer.Inline(value.Replace("`", "", StringComparison.Ordinal)).Replace("\\", "", StringComparison.Ordinal);

    private static string Short(string hash) => hash.Length <= 12 ? hash : hash[..12];

    internal static string At(DateTimeOffset moment) => moment.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC";
}
