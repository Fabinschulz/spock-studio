using System.Text.RegularExpressions;

namespace Mariliz.Application.Learning;

public static partial class LessonIds
{
    public const string Prefix = "les-";

    [GeneratedRegex(@"\Ales-[0-9a-f]{12}\z")]
    private static partial Regex Pattern();

    public static bool IsValid(string? value) => value is not null && Pattern().IsMatch(value);
}

/// <summary>Onde as lições ficam: um registro por lição, que sobrevive ao fechamento do app.</summary>
public interface ILessonStore
{
    /// <summary>Roda a ação com a pasta de lições do projeto travada (dentro do processo e entre processos): ler, conferir e gravar de uma vez.</summary>
    T Locked<T>(string projectId, Func<T> action);

    IReadOnlyList<LessonRecord> List(string projectId);

    LessonRecord? Find(string projectId, string lessonId);

    /// <summary>Grava (arquivo temporário e troca) no lugar do registro de mesmo id.</summary>
    void Save(LessonRecord lesson);
}
