using System.Globalization;
using System.Text.RegularExpressions;
using Mariliz.Application.Databases;

namespace Mariliz.Application.Quality.Assessment.Data;

// O que o motor sabe escrever. Uma coluna de outro tipo (json, binário, matriz, enumeração) fica de fora do plano de dados: o
// valor dela não é um texto que o motor possa conferir.
public static class DataCategories
{
    public const string Integer = "integer";
    public const string Decimal = "decimal";
    public const string Boolean = "boolean";
    public const string Text = "text";
    public const string Date = "date";
    public const string Timestamp = "timestamp";
    public const string Uuid = "uuid";
    public const string Unsupported = "unsupported";
}

/// <param name="Type">O tipo como o banco o declara.</param>
/// <param name="Category">Uma de <see cref="DataCategories"/>.</param>
/// <param name="HasDefault">O banco preenche a coluna quando ela não vem (valor padrão, serial, identidade, chave automática).</param>
/// <param name="Computed">A coluna é calculada ou de identidade "sempre": o banco não aceita valor.</param>
/// <param name="Sensitive">O nome parece guardar segredo ou identificação de pessoa: o plano não escreve valor nela.</param>
public sealed record DataColumnInfo(string Name, string Type, string Category, bool Nullable, bool PrimaryKey, bool HasDefault, bool Computed, bool Sensitive);

public sealed record DataTableInfo(string Name, IReadOnlyList<DataColumnInfo> Columns)
{
    public IReadOnlyList<DataColumnInfo> Key => [.. Columns.Where(column => column.PrimaryKey)];

    public DataColumnInfo? Find(string name) => Columns.FirstOrDefault(column => column.Name == name);
}

public sealed record DataSchema(string Engine, IReadOnlyList<DataTableInfo> Tables)
{
    public DataTableInfo? Find(string name) => Tables.FirstOrDefault(table => table.Name == name);
}

/// <summary>Nomes de coluna que não recebem valor do plano e não aparecem em relatório nem em auditoria.</summary>
public static partial class DataSensitivity
{
    public static bool IsSensitive(string column) => Pattern().IsMatch(column);

    // Segredo (senha, token, chave, hash, sal), documento de pessoa e dado de cartão. E-mail e telefone não: um e-mail
    // sintético de teste é o caso comum, e o valor nunca vai para a auditoria nem para o relatório.
    // Os nomes curtos (cpf, rg, pin) só valem como palavra inteira, com "_" e "-" separando: customer_cpf conta, "arquivo" não.
    [GeneratedRegex(@"pass(word|wd|code|port)|senha|secret|segredo|token|api[_-]?key|private[_-]?key|passaporte|card[_-]?number|numero[_-]?cartao|(?<![a-z0-9])(hash|salt|cvv|pin|cpf|cnpj|ssn|rg|cartao|iban)(?![a-z0-9])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}

/// <summary>Lê o texto do plano conforme a categoria da coluna. O mesmo leitor serve ao validador e ao driver.</summary>
public static class DataValueParser
{
    public const int MaxText = 500;

    public static bool TryParse(string category, string text, out object? value)
    {
        value = null;
        switch (category)
        {
            case DataCategories.Integer:
                if (!long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer)) return false;
                value = integer;
                return true;
            case DataCategories.Decimal:
                if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)) return false;
                value = number;
                return true;
            case DataCategories.Boolean:
                switch (text.Trim().ToLowerInvariant())
                {
                    case "true" or "1":
                        value = true;
                        return true;
                    case "false" or "0":
                        value = false;
                        return true;
                    default:
                        return false;
                }
            case DataCategories.Text:
                value = text;
                return true;
            case DataCategories.Date:
                if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return false;
                value = date;
                return true;
            case DataCategories.Timestamp:
                if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var moment)) return false;
                value = moment;
                return true;
            case DataCategories.Uuid:
                if (!Guid.TryParseExact(text, "D", out var id)) return false;
                value = id;
                return true;
            default:
                return false;
        }
    }

    // O texto estável de um valor lido do banco: é como a chave de uma linha fica no inventário e como volta para apagá-la.
    public static string Canonical(object value) => value switch
    {
        bool flag => flag ? "true" : "false",
        DateTime moment => moment.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        Guid id => id.ToString("D"),
        decimal number => number.ToString(CultureInfo.InvariantCulture),
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };
}

/// <summary>O que o plano de dados lê do banco para conferir as operações: tabelas, colunas, chave e o que o banco preenche sozinho.</summary>
public interface ITestDataDatabase
{
    bool Supports(string engine);

    Task<DataSchema> ReadSchemaAsync(DatabaseConnection connection, string? readPassword, string projectRoot, CancellationToken ct);

    /// <param name="write">Usuário e senha de escrita, só da memória. Nulo no SQLite, que é um arquivo e não tem credencial.</param>
    Task<ITestDataSession> OpenWriterAsync(DatabaseConnection connection, AssessmentCredentials? write, string projectRoot, CancellationToken ct);
}

/// <param name="Text">Nulo é NULL do banco.</param>
public sealed record TypedValue(DataColumnInfo Column, string? Text);

/// <param name="Value">O texto estável do valor, nunca o objeto.</param>
public sealed record KeyPart(string Column, string Value);

public enum DeleteOutcome
{
    Deleted,
    // A linha não existe mais: alguém a apagou (a própria aplicação, por exemplo). Nada foi tocado.
    Missing
}

/// <summary>
/// Uma conexão de escrita aberta. Só tem as duas operações tipadas: inserir uma linha numa tabela e apagar uma linha pela chave inteira. Não
/// recebe texto de SQL de ninguém: os identificadores vêm do catálogo do banco e os valores viajam como parâmetros.
/// </summary>
public interface ITestDataSession : IAsyncDisposable
{
    /// <returns>A chave da linha criada, na ordem das colunas da chave.</returns>
    Task<IReadOnlyList<KeyPart>> InsertAsync(DataTableInfo table, IReadOnlyList<TypedValue> values, CancellationToken ct);

    /// <exception cref="DataWriteException">Mais de uma linha casaria (nada é apagado), ou o banco recusou.</exception>
    Task<DeleteOutcome> DeleteAsync(DataTableInfo table, IReadOnlyList<KeyPart> key, CancellationToken ct);
}

/// <summary>O que o banco recusou, só com o código fechado. A mensagem do driver não passa por aqui.</summary>
public sealed class DataWriteException(string code) : Exception(code)
{
    public string Code { get; } = code;
}
