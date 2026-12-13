using Mariliz.Application.Integrations;

namespace Mariliz.Application.Quality.Assessment.Publication;

public static class PublicationContract
{
    public const string Version = "quality.publication.v1";
}

public static class PublicationIds
{
    public const string Prefix = "pub-";

    public static string New() => Prefix + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();

    // O id vira nome de arquivo: só o formato exato passa.
    public static bool IsValid(string? id) => id is not null && System.Text.RegularExpressions.Regex.IsMatch(id, @"\Apub-[0-9a-f]{12}\z");
}

public static class PublicationStates
{
    /// <summary>A prévia existe e nada saiu. É o único estado que aceita confirmação.</summary>
    public const string Previewed = "previewed";
    public const string Sending = "sending";
    public const string Published = "published";
    /// <summary>Parte saiu e parte não (um item, ou uma imagem, falhou).</summary>
    public const string Partial = "partial";
    /// <summary>Nada saiu: o Jira recusou, ou a prévia mudou antes de a pessoa confirmar.</summary>
    public const string Failed = "failed";
    /// <summary>O motor caiu no meio do envio: pode ter saído algo, e só o Jira diz.</summary>
    public const string Unknown = "unknown";
}

public static class PublicationItemKinds
{
    public const string Comment = "comment";
    public const string Issue = "issue";
}

public static class PublicationItemStates
{
    public const string Pending = "pending";
    public const string Sent = "sent";
    public const string Failed = "failed";
    public const string NotSent = "not_sent";
    /// <summary>O mesmo conteúdo já foi publicado neste destino: não sai de novo.</summary>
    public const string Duplicate = "duplicate";
}

public static class PublicationImageStates
{
    public const string Pending = "pending";
    public const string Sent = "sent";
    public const string Failed = "failed";
    public const string NotSent = "not_sent";
}

public static class PublicationErrors
{
    public const string NoResult = "PUBLICATION_NO_RESULT";
    public const string RunInProgress = "PUBLICATION_RUN_IN_PROGRESS";
    public const string NothingSelected = "PUBLICATION_NOTHING_SELECTED";
    public const string TaskRequired = "PUBLICATION_TASK_REQUIRED";
    public const string TaskInvalid = "PUBLICATION_TASK_INVALID";
    public const string IssueTypeInvalid = "PUBLICATION_ISSUE_TYPE_INVALID";
    public const string ScenarioUnknown = "PUBLICATION_SCENARIO_UNKNOWN";
    public const string ScenarioPassed = "PUBLICATION_SCENARIO_PASSED";
    public const string ImageUnknown = "PUBLICATION_IMAGE_UNKNOWN";
    public const string ImageWithoutTarget = "PUBLICATION_IMAGE_WITHOUT_TARGET";
    public const string TooManyImages = "PUBLICATION_TOO_MANY_IMAGES";
    public const string DestinationUnsupported = "PUBLICATION_DESTINATION_UNSUPPORTED";
    public const string NotAllowed = "PUBLICATION_NOT_ALLOWED";
    public const string NotFound = "PUBLICATION_NOT_FOUND";
    public const string NotConfirmed = "PUBLICATION_NOT_CONFIRMED";
    public const string PreviewChanged = "PUBLICATION_PREVIEW_CHANGED";
    public const string AlreadyUsed = "PUBLICATION_ALREADY_USED";
    public const string NothingToSend = "PUBLICATION_NOTHING_TO_SEND";
    public const string SecretFound = "PUBLICATION_SECRET_FOUND";
    public const string LimitReached = "PUBLICATION_LIMIT_REACHED";
    public const string Interrupted = "PUBLICATION_INTERRUPTED";
    public const string Internal = "PUBLICATION_INTERNAL";
}

/// <param name="IntegrationId">A integração do projeto com o Jira: dela saem o site, o projeto e a credencial.</param>
/// <param name="TaskKey">A tarefa onde o resumo vira comentário. Obrigatória quando há resumo.</param>
/// <param name="Summary">Publicar o resumo da avaliação como comentário na tarefa.</param>
/// <param name="DefectScenarioIds">Os cenários que viram um defeito cada um (um item novo no projeto).</param>
/// <param name="IssueType">O tipo do item novo, como o projeto o chama (Bug, Defeito).</param>
/// <param name="ImageFiles">As imagens que a pessoa marcou, pelo caminho que o resultado registrou. Nenhuma sai sem estar aqui.</param>
public sealed record PublicationOptions(
    string IntegrationId,
    string? TaskKey,
    bool Summary,
    IReadOnlyList<string> DefectScenarioIds,
    string IssueType,
    IReadOnlyList<string> ImageFiles);

/// <param name="Site">Só o endereço do site (nome.atlassian.net); nunca a credencial.</param>
public sealed record PublicationDestination(string IntegrationId, string Provider, string Site, string ProjectKey, string ProjectName, string? TaskKey);

/// <param name="File">O caminho que o resultado registrou.</param>
/// <param name="FileName">Como o arquivo se chama no Jira.</param>
public sealed record PublicationImage(string File, string FileName, string ScenarioId, int StepIndex, string Sha256, int Bytes, string State, string? Code);

/// <param name="Key">A chave da tarefa ou do item criado, quando saiu.</param>
/// <param name="Code">O código do motivo, quando falhou ou foi pulado.</param>
/// <param name="Message">Texto do motor (nunca do provedor).</param>
public sealed record PublicationResult(string? Key, string? Url, string? Code, string? Message, DateTimeOffset? At);

/// <param name="Id">summary, ou defect:&lt;cenário&gt;.</param>
/// <param name="Destination">Onde cai: a chave da tarefa (comentário) ou a do projeto (item novo).</param>
/// <param name="Title">O resumo do item novo; no comentário, uma linha que o descreve.</param>
/// <param name="Body">Exatamente o que o Jira recebe, já redigido.</param>
/// <param name="Redactions">Quantos textos tiveram um trecho omitido pelo redator.</param>
public sealed record PublicationItem(
    string Id,
    string Kind,
    string Destination,
    string Title,
    string? IssueType,
    IReadOnlyList<RichBlock> Body,
    IReadOnlyList<string> Labels,
    IReadOnlyList<PublicationImage> Images,
    int Redactions,
    string ContentHash,
    string State,
    PublicationResult? Result);

public sealed record PublicationRecord(
    string Contract,
    string Id,
    string ProjectId,
    string AssessmentId,
    string RunId,
    string PlanHash,
    PublicationDestination Destination,
    PublicationOptions Options,
    string State,
    string PreviewHash,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? FinishedAt,
    IReadOnlyList<PublicationItem> Items,
    IReadOnlyList<string> Warnings,
    string? Code,
    string? Message);

/// <param name="Writable">Falso quando a conexão não escreve; <paramref name="Reason"/> diz por quê.</param>
/// <param name="AccessMode">classic, scoped ou oauth.</param>
public sealed record PublicationTarget(
    string IntegrationId,
    string ConnectionName,
    string Provider,
    string Site,
    string ProjectKey,
    string ProjectName,
    string AccessMode,
    bool Writable,
    string? Reason,
    IReadOnlyList<string> RequiredScopes);

public interface IPublicationStore
{
    // Da mais antiga à mais nova. Só devolve registros que dizem o projeto e a avaliação da pasta em que estão.
    IReadOnlyList<PublicationRecord> List(string projectId, string assessmentId);

    PublicationRecord? Find(string projectId, string assessmentId, string publicationId);

    // Só grava numa avaliação que existe: apagá-la no meio não pode deixar a pasta renascer.
    void Save(PublicationRecord record);

    void Delete(string projectId, string assessmentId, string publicationId);
}
