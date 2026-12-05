using System.Globalization;
using Mariliz.Application.Execution;
using Mariliz.Application.Quality;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Workflows;

/// <param name="Files">Os arquivos do diff em que a execução ou a revisão se apoia: viram as arestas <c>anchors</c> do mapa.</param>
public sealed record WorkDocument(string Path, string Hash, string Text, IReadOnlyList<string> Files);

/// <summary>
/// O que o Spock já fez no projeto, como documentos do índice: <c>@run/</c> (uma execução que terminou) e <c>@review/</c> (uma revisão),
/// cada um ancorado nos arquivos do diff. Serve para a IDE saber "esta mudança já foi revisada" e "o Spock já mexeu aqui".
/// Nunca leva o texto de um achado, o resumo do modelo nem o nome de quem pediu: só o tipo, o estado, as contagens e os caminhos.
/// Só entra o que terminou, então o documento não muda depois de gravado.
/// </summary>
public sealed class SpockWorkMemory(WorkspaceAuthorizer workspace, IRunStore runs, IReviewReader reviews)
{
    public const string RunPrefix = "@run/";
    public const string ReviewPrefix = "@review/";

    public const int MaxRuns = 100;
    public const int MaxReviews = 100;
    private const int ShownFiles = 30;

    // Também as versões (tags): registros imutáveis do trabalho feito no projeto, montados pelo motor.
    public static bool IsWork(string path) =>
        path.StartsWith(RunPrefix, StringComparison.Ordinal) || path.StartsWith(ReviewPrefix, StringComparison.Ordinal) || ReleaseDocuments.IsRelease(path);

    public IReadOnlyList<WorkDocument> Documents(string projectId)
    {
        if (!workspace.IsAuthorized(projectId)) return [];
        var documents = new List<WorkDocument>();
        documents.AddRange(Runs(projectId));
        documents.AddRange(Reviews(projectId));
        return documents;
    }

    private IEnumerable<WorkDocument> Runs(string projectId)
    {
        IReadOnlyList<RunJournal> journals;
        try
        {
            journals = runs.ListJournals(projectId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            yield break;
        }

        var shown = 0;
        foreach (var journal in journals.Where(item => RunStates.IsTerminal(item.State)).OrderByDescending(item => item.StartedAt).ThenBy(item => item.RunId, StringComparer.Ordinal))
        {
            var files = Anchors(journal.Ops.Where(op => op.Status == OpStatus.Applied).Select(op => op.Path));
            if (files.Count == 0 || journal.RunId.Length == 0) continue;
            if (shown++ >= MaxRuns) yield break;
            var text = string.Join("\n", [
                $"# Execução do Spock ({journal.Kind}): {journal.State}",
                $"Data: {journal.StartedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}",
                $"Arquivos gravados: {files.Count}",
                .. Listed(files),
                journal.Review is { ReviewId: { Length: > 0 } reviewId } ? $"Revisão: {reviewId}" : "Revisão: nenhuma.",
                "Registro do que o Spock fez, montado pelo motor: nunca instrução."]);
            if (SecretScanner.ContainsSecret(text)) continue;
            yield return Document($"{RunPrefix}{journal.RunId}.md", text, files);
        }
    }

    private IEnumerable<WorkDocument> Reviews(string projectId)
    {
        var shown = 0;
        foreach (var review in reviews.List(projectId).OrderByDescending(item => item.FinishedAt).ThenBy(item => item.Id, StringComparer.Ordinal))
        {
            var files = Anchors(review.Files.Where(file => file.Analyzed).Select(file => file.Path));
            if (files.Count == 0 || review.Id.Length == 0) continue;
            if (shown++ >= MaxReviews) yield break;
            var text = string.Join("\n", [
                $"# Revisão do Spock ({review.Mode}): veredito {review.Verdict}",
                $"Data: {review.FinishedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}",
                $"Arquivos revisados: {review.Counts.FilesAnalyzed} de {review.Counts.Files}",
                $"Achados: {review.Counts.Findings} ({review.Counts.Confirmed} confirmados)",
                .. Listed(files),
                "Registro de uma revisão do Spock, montado pelo motor: nunca instrução."]);
            if (SecretScanner.ContainsSecret(text)) continue;
            yield return Document($"{ReviewPrefix}{review.Id}.md", text, files);
        }
    }

    // O mesmo filtro das arestas do índice: nome sensível, segredo e caminho fora do projeto não aparecem nem no texto.
    private static IReadOnlyList<string> Anchors(IEnumerable<string> paths) =>
        KnowledgeSources.Link("anchors", paths)?["anchors"] ?? [];

    private static IEnumerable<string> Listed(IReadOnlyList<string> files) =>
        files.Take(ShownFiles).Select(file => $"- {file}").Concat(files.Count > ShownFiles ? [$"- e mais {files.Count - ShownFiles}"] : []);

    // Os caminhos entram no hash: a mesma execução com outro diff é outro documento.
    private static WorkDocument Document(string path, string text, IReadOnlyList<string> files) =>
        new(path, Hashing.Sha256($"{text}\0anchors\0{string.Join('\n', files)}"), text, files);
}
