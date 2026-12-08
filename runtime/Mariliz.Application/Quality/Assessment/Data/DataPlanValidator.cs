using System.Text.RegularExpressions;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Quality.Assessment.Data;

/// <summary>
/// Confere o plano de dados contra o schema que o motor leu do banco, sem modelo: toda tabela e coluna existe, nenhuma coluna
/// calculada ou sensível recebe valor, todo valor cabe no tipo da coluna, toda coluna obrigatória vem preenchida e toda referência
/// aponta para uma operação anterior. O que o motor aceita é o plano normalizado, que é o que se grava, se aprova e se executa. Não há
/// campo de SQL no plano: o que existe é "inserir esta linha nesta tabela".
/// </summary>
public static partial class DataPlanValidator
{
    public const int MaxOperations = 50;
    public const int MaxFields = 60;
    public const int MaxProblems = 50;

    public static DataPlanCheck Check(DataPlan? plan, DataSchema schema, ValueRedactor? secrets = null)
    {
        var problems = new List<DataPlanProblem>();
        void Add(string code, string where, string message)
        {
            if (problems.Count < MaxProblems) problems.Add(new DataPlanProblem(code, where, message));
        }

        if (plan is null || plan.Operations is null || plan.Operations.Count == 0)
        {
            Add(DataPlanProblems.Empty, "operations", "O plano de dados precisa ter ao menos uma operação.");
            return new DataPlanCheck(null, null, problems);
        }
        if (plan.Contract != DataContract.Version) Add(DataPlanProblems.Contract, "contract", $"O contrato do plano de dados precisa ser {DataContract.Version}.");
        if (plan.Operations.Count > MaxOperations) Add(DataPlanProblems.TooManyOperations, "operations", $"Um plano de dados aceita no máximo {MaxOperations} operações.");

        var earlier = new Dictionary<string, (DataTableInfo Table, HashSet<string> Columns)>(StringComparer.Ordinal);
        var operations = new List<DataOperation>();
        for (var index = 0; index < plan.Operations.Count && index < MaxOperations; index++)
        {
            var operation = plan.Operations[index];
            var at = $"operations[{index}]";
            if (operation is null)
            {
                Add(DataPlanProblems.OperationId, at, "Operação vazia.");
                continue;
            }

            var idOk = IdShape().IsMatch(operation.Id ?? "");
            if (!idOk) Add(DataPlanProblems.OperationId, at, "O id da operação usa letras minúsculas, números e hífen, de 1 a 40 caracteres.");
            else if (earlier.ContainsKey(operation.Id!)) Add(DataPlanProblems.OperationDuplicate, at, $"O id {operation.Id} aparece mais de uma vez.");
            if (operation.Kind != DataOperationKinds.Insert)
                Add(DataPlanProblems.OperationKind, at, $"A operação precisa ser {DataOperationKinds.Insert}: o Spock só cria linhas, e não altera nem apaga as que já existem.");

            var table = schema.Find(operation.Table ?? "");
            if (table is null)
            {
                Add(DataPlanProblems.TableUnknown, at, "Esta tabela não existe no banco de teste.");
                operations.Add(operation with { Fields = operation.Fields ?? [] });
                continue;
            }
            if (table.Key.Count == 0)
                Add(DataPlanProblems.TableWithoutKey, at, "A tabela não tem chave primária. Sem a chave o Spock não consegue registrar nem apagar com segurança a linha que criaria.");

            var fields = operation.Fields ?? [];
            if (fields.Count > MaxFields) Add(DataPlanProblems.ColumnUnknown, at, $"Uma operação aceita no máximo {MaxFields} campos.");
            var provided = new HashSet<string>(StringComparer.Ordinal);
            for (var fieldIndex = 0; fieldIndex < fields.Count && fieldIndex < MaxFields; fieldIndex++)
            {
                var field = fields[fieldIndex];
                var where = $"{at}.fields[{fieldIndex}]";
                if (field is null)
                {
                    Add(DataPlanProblems.ColumnUnknown, where, "Campo vazio.");
                    continue;
                }
                var column = table.Find(field.Column ?? "");
                if (column is null)
                {
                    Add(DataPlanProblems.ColumnUnknown, where, "Esta coluna não existe na tabela.");
                    continue;
                }
                if (!provided.Add(column.Name)) Add(DataPlanProblems.ColumnDuplicate, where, "A coluna aparece mais de uma vez na mesma operação.");
                CheckField(field, column, where, earlier, secrets, Add);
            }
            foreach (var column in table.Columns.Where(column => !column.Nullable && !column.HasDefault && !column.Computed && !provided.Contains(column.Name)))
                Add(DataPlanProblems.ColumnMissing, at, $"A coluna obrigatória {column.Name} não foi preenchida.");

            if (idOk && !earlier.ContainsKey(operation.Id!)) earlier[operation.Id!] = (table, [.. provided]);
            operations.Add(new DataOperation(operation.Id ?? "", DataOperationKinds.Insert, table.Name, [.. fields.Where(field => field is not null)]));
        }

        if (problems.Count > 0) return new DataPlanCheck(null, null, problems);
        var normalized = new DataPlan(DataContract.Version, operations);
        return new DataPlanCheck(normalized, DataPlanHash.Of(normalized), problems);
    }

    private static void CheckField(DataField field, DataColumnInfo column, string where, Dictionary<string, (DataTableInfo Table, HashSet<string> Columns)> earlier, ValueRedactor? secrets,
        Action<string, string, string> add)
    {
        if (column.Computed)
        {
            add(DataPlanProblems.ColumnNotWritable, where, $"A coluna {column.Name} é calculada pelo banco e não aceita valor.");
            return;
        }
        if (column.Sensitive)
        {
            add(DataPlanProblems.ColumnSensitive, where, $"A coluna {column.Name} parece guardar segredo ou documento de pessoa. O plano de dados não escreve valor nela: crie o dado pela própria aplicação, em um passo de preparação do cenário.");
            return;
        }
        if (column.Category == DataCategories.Unsupported)
        {
            add(DataPlanProblems.ColumnUnsupported, where, $"O tipo {column.Type} da coluna {column.Name} não é suportado pelo plano de dados.");
            return;
        }

        var value = field.Value;
        switch (value?.Kind)
        {
            case DataValueKinds.Null:
                if (value.Value is not null || value.Op is not null || value.Column is not null)
                    add(DataPlanProblems.ValueInvalid, where, "Um valor nulo não traz texto, operação nem coluna.");
                if (!column.Nullable) add(DataPlanProblems.ValueNull, where, $"A coluna {column.Name} não aceita nulo.");
                break;
            case DataValueKinds.Literal:
                if (value.Op is not null || value.Column is not null) add(DataPlanProblems.ValueInvalid, where, "Um valor literal não traz operação nem coluna.");
                if (value.Value is null) add(DataPlanProblems.ValueInvalid, where, "O valor literal precisa do campo value.");
                else if (value.Value.Length > DataValueParser.MaxText || value.Value.Any(char.IsControl))
                    add(DataPlanProblems.ValueInvalid, where, $"O valor tem no máximo {DataValueParser.MaxText} caracteres e não tem caractere de controle.");
                else if (!DataValueParser.TryParse(column.Category, value.Value, out _))
                    add(DataPlanProblems.ValueInvalid, where, $"O valor não cabe numa coluna do tipo {column.Type} ({column.Category}).");
                else if (secrets is { IsEmpty: false } && secrets.Redact(value.Value) != value.Value)
                    add(DataPlanProblems.SecretInValue, where, "O valor traz uma senha de teste. Ela nunca entra num plano.");
                break;
            case DataValueKinds.Ref:
                if (value.Value is not null) add(DataPlanProblems.ValueInvalid, where, "Uma referência não traz texto.");
                if (value.Op is null || !earlier.TryGetValue(value.Op, out var source))
                    add(DataPlanProblems.RefInvalid, where, "A referência precisa apontar para uma operação anterior do plano.");
                else if (value.Column is null || source.Table.Find(value.Column) is not { } sourceColumn || !(sourceColumn.PrimaryKey || source.Columns.Contains(sourceColumn.Name)))
                    add(DataPlanProblems.RefInvalid, where, "A referência precisa apontar para a chave da linha criada ou para uma coluna que a operação preencheu.");
                else if (sourceColumn.Category != column.Category)
                    add(DataPlanProblems.RefInvalid, where, $"A coluna referenciada é do tipo {sourceColumn.Category} e esta é do tipo {column.Category}.");
                break;
            default:
                add(DataPlanProblems.ValueInvalid, where, $"O valor precisa ser {string.Join(", ", DataValueKinds.All)}.");
                break;
        }
    }

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9-]{0,39}\z")]
    private static partial Regex IdShape();
}
