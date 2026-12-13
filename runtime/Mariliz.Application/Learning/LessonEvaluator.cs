namespace Mariliz.Application.Learning;

/// <summary>
/// A comparação, pura, entre duas leituras do mesmo eval: a de referência (antes da mudança) e a de depois. Não roda eval, não lê disco nem relógio.
/// O que ela prova é estreito e está dito: nenhum item que passava na referência deixou de passar, nenhuma métrica piorou, e as duas leituras são de
/// execuções diferentes que medem a mesma coisa. Não prova que a lição, sozinha, é o que mudou o resultado.
/// </summary>
public static class LessonEvaluator
{
    private const double Epsilon = 1e-9;

    public static (string Verdict, IReadOnlyList<EvalComparison> Comparisons, string Note) Compare(EvalReading reference, EvalReading after)
    {
        if (reference.ComparabilityKey != after.ComparabilityKey)
            return (EvalVerdicts.NotComparable, [], "As duas leituras não medem a mesma coisa (o gabarito ou a base de comparação mudou): não se comparam.");
        if (reference.RunId == after.RunId || reference.InputsHash == after.InputsHash)
            return (EvalVerdicts.Unchanged, [], "A leitura de agora é a mesma da referência: ainda não há o 'depois' que permita ver o efeito.");

        var afterItems = after.Items.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var referenceIds = reference.Items.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var comparisons = new List<EvalComparison>();
        foreach (var item in reference.Items.OrderBy(item => item.Id, StringComparer.Ordinal))
        {
            if (!afterItems.TryGetValue(item.Id, out var now))
            {
                comparisons.Add(new EvalComparison(item.Id, Show(item), "ausente", EvalChanges.Missing));
                continue;
            }
            comparisons.Add(new EvalComparison(item.Id, Show(item), Show(now), Change(item, now)));
        }
        foreach (var item in after.Items.Where(item => !referenceIds.Contains(item.Id)).OrderBy(item => item.Id, StringComparer.Ordinal))
            comparisons.Add(new EvalComparison(item.Id, "ausente", Show(item), item is { Kind: "pass_fail", Passed: false } ? EvalChanges.NewFailure : EvalChanges.New));

        var regressed = comparisons.Where(item => item.Change is EvalChanges.Regressed or EvalChanges.Missing or EvalChanges.NewFailure).ToList();
        return regressed.Count > 0
            ? (EvalVerdicts.Regressed, comparisons, $"{regressed.Count} item(ns) pioraram ou sumiram: {string.Join(", ", regressed.Take(5).Select(item => item.Id))}.")
            : (EvalVerdicts.NoRegression, comparisons, "Nenhum item que passava deixou de passar e nenhuma métrica piorou entre as duas leituras.");
    }

    private static string Change(EvalItem reference, EvalItem now)
    {
        if (reference.Kind == "metric" && reference.Value is { } before && now.Value is { } current)
        {
            var delta = reference.HigherIsBetter ? current - before : before - current;
            return delta < -Epsilon ? EvalChanges.Regressed : delta > Epsilon ? EvalChanges.Improved : EvalChanges.Unchanged;
        }
        if (reference.Passed == true && now.Passed != true) return EvalChanges.Regressed;
        if (reference.Passed != true && now.Passed == true) return EvalChanges.Improved;
        return EvalChanges.Unchanged;
    }

    private static string Show(EvalItem item) =>
        item.Kind == "metric" ? (item.Value?.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) ?? "n/d") : item.Passed switch { true => "passou", false => "falhou", _ => "não rodou" };
}
