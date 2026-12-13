using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Quality.Assessment.Publication;

/// <summary>
/// Publica o resultado de uma avaliação no Jira, em dois tempos que a pessoa vê: a prévia (o texto e as imagens exatos, já redigidos, que
/// fica gravada com um hash) e a confirmação, que vale para aquela prévia e para mais nenhuma. O envio só parte se o hash da prévia
/// confirmada ainda é o do que o motor montaria agora; um item já publicado não sai de novo; uma falha do Jira deixa a prévia e o que
/// saiu no histórico e não toca na avaliação. Nada aqui repete uma escrita sozinho.
/// </summary>
public sealed class AssessmentPublicationService(
    QualityAssessmentService assessments,
    IAssessmentArtifacts artifacts,
    IPublicationStore store,
    ProjectIntegrationService projects,
    ConnectionService connections,
    ConnectorRegistry connectors,
    AssessmentSecrets secrets,
    IClock clock,
    IAuditLog audit)
{
    public const int MaxImages = 10;
    public const int MaxImageBytes = 5 * 1024 * 1024;
    public const int MaxRecords = 100;
    public const string DefaultIssueType = "Bug";

    private readonly object _gate = new();
    private readonly HashSet<string> _sending = new(StringComparer.Ordinal);

    /// <summary>As integrações do projeto que o Spock sabe publicar, com a capacidade de cada uma. Só olha o cadastro: não consulta o Jira.</summary>
    public IReadOnlyList<PublicationTarget> Targets(string projectId)
    {
        var targets = new List<PublicationTarget>();
        foreach (var integration in projects.List(projectId))
        {
            if (connectors.Find(integration.Provider) is not IIssuePublisher publisher) continue;
            var connection = connections.List().FirstOrDefault(candidate => candidate.Id == integration.ConnectionId);
            if (connection is null) continue;
            var ability = publisher.Ability(connection.Settings);
            targets.Add(new PublicationTarget(
                integration.Id, connection.Name, integration.Provider, SiteHost(connection.Settings), integration.Scope.Resource, integration.Scope.ResourceName,
                connection.Settings.GetValueOrDefault(JiraConnector.AccessModeSetting) ?? JiraConnector.ClassicMode, ability.Allowed, ability.Reason, JiraConnector.PublishScopes));
        }
        return targets;
    }

    public PublicationRecord Preview(string projectId, string assessmentId, PublicationOptions options)
    {
        var assessment = assessments.Detail(projectId, assessmentId).Assessment;
        lock (_gate)
        {
            // Uma prévia que ninguém confirmou não guarda nada que valha: a nova a substitui.
            foreach (var draft in store.List(projectId, assessment.Id).Where(record => record.State == PublicationStates.Previewed))
                store.Delete(projectId, assessment.Id, draft.Id);

            var history = store.List(projectId, assessment.Id);
            if (history.Count >= MaxRecords)
                throw new EngineException(PublicationErrors.LimitReached, "Esta avaliação já tem o máximo de publicações no histórico.");

            var built = Build(projectId, assessment, options, history);
            var record = new PublicationRecord(
                PublicationContract.Version, PublicationIds.New(), projectId, assessment.Id, built.RunId, built.PlanHash, built.Destination, built.Options,
                PublicationStates.Previewed, built.Hash, clock.UtcNow, null, null, built.Items, built.Warnings, null, null);
            store.Save(record);
            return record;
        }
    }

    /// <summary>O histórico desta avaliação, do mais novo para o mais antigo.</summary>
    public IReadOnlyList<PublicationRecord> List(string projectId, string assessmentId)
    {
        var assessment = assessments.Detail(projectId, assessmentId).Assessment;
        lock (_gate)
            return [.. store.List(projectId, assessment.Id).Select(record => Reconcile(record)).OrderByDescending(record => record.CreatedAt).ThenByDescending(record => record.Id, StringComparer.Ordinal)];
    }

    public async Task<PublicationRecord> ConfirmAsync(string projectId, string assessmentId, string publicationId, string previewHash, bool confirmed, CancellationToken ct)
    {
        if (!confirmed) throw new EngineException(PublicationErrors.NotConfirmed, "A publicação só sai com a sua confirmação, depois de ler a prévia.");
        var assessment = assessments.Detail(projectId, assessmentId).Assessment;

        PublicationRecord record;
        Built built;
        lock (_gate)
        {
            record = store.Find(projectId, assessment.Id, publicationId) ?? throw new EngineException(PublicationErrors.NotFound, "Esta publicação não existe.");
            if (record.State != PublicationStates.Previewed || _sending.Contains(record.Id))
                throw new EngineException(PublicationErrors.AlreadyUsed, "Esta prévia já foi usada. Gere uma nova prévia para publicar de novo.");
            if (!string.Equals(record.PreviewHash, previewHash, StringComparison.Ordinal))
                throw new EngineException(PublicationErrors.PreviewChanged, "A prévia que você confirmou não é mais a atual. Confira a prévia e confirme de novo.");

            try
            {
                built = Build(projectId, assessment, record.Options, store.List(projectId, assessment.Id).Where(other => other.Id != record.Id).ToList());
            }
            catch (EngineException ex)
            {
                store.Save(Close(record, PublicationStates.Failed, ex.Code, ex.Message));
                throw;
            }

            if (!string.Equals(built.Hash, record.PreviewHash, StringComparison.Ordinal))
            {
                store.Save(Close(record, PublicationStates.Failed, PublicationErrors.PreviewChanged,
                    "O resultado ou o destino mudou depois da prévia. Nada foi enviado; gere uma nova prévia."));
                throw new EngineException(PublicationErrors.PreviewChanged, "O resultado ou o destino mudou depois da prévia. Nada foi enviado; gere uma nova prévia.");
            }

            if (built.Items.All(item => item.State != PublicationItemStates.Pending))
                throw new EngineException(PublicationErrors.NothingToSend, "Tudo o que esta prévia traz já foi publicado neste destino.");

            record = record with { State = PublicationStates.Sending, ConfirmedAt = clock.UtcNow, Items = built.Items };
            store.Save(record);
            _sending.Add(record.Id);
        }

        audit.Record(AuditActions.QualityPublicationConfirmed, new JsonObject
        {
            ["projectId"] = projectId, ["assessmentId"] = assessment.Id, ["publicationId"] = record.Id, ["integrationId"] = record.Destination.IntegrationId,
            ["site"] = record.Destination.Site, ["previewHash"] = record.PreviewHash,
            ["items"] = record.Items.Count(item => item.State == PublicationItemStates.Pending), ["images"] = record.Items.Sum(item => item.State == PublicationItemStates.Pending ? item.Images.Count : 0)
        });

        try
        {
            record = await SendAsync(projectId, assessment, record, ct);
        }
        finally
        {
            lock (_gate) _sending.Remove(record.Id);
        }

        audit.Record(AuditActions.QualityPublicationFinished, new JsonObject
        {
            ["projectId"] = projectId, ["assessmentId"] = assessment.Id, ["publicationId"] = record.Id, ["integrationId"] = record.Destination.IntegrationId,
            ["site"] = record.Destination.Site, ["state"] = record.State, ["code"] = record.Code,
            ["sent"] = new JsonArray([.. record.Items.Where(item => item.State == PublicationItemStates.Sent).Select(item => (JsonNode?)new JsonObject
            {
                ["id"] = item.Id, ["kind"] = item.Kind, ["key"] = item.Result?.Key, ["url"] = item.Result?.Url,
                ["imagesSent"] = item.Images.Count(image => image.State == PublicationImageStates.Sent), ["imagesFailed"] = item.Images.Count(image => image.State != PublicationImageStates.Sent)
            })]),
            ["failed"] = record.Items.Count(item => item.State is PublicationItemStates.Failed or PublicationItemStates.NotSent)
        });
        return record;
    }

    // Persiste a cada item: uma queda no meio deixa gravado o que já saiu.
    private async Task<PublicationRecord> SendAsync(string projectId, AssessmentRecord assessment, PublicationRecord start, CancellationToken ct)
    {
        var record = start;
        var items = record.Items.ToList();
        var stop = false;
        string? stopCode = null;
        string? stopMessage = null;
        try
        {
            var integration = projects.Require(projectId, record.Destination.IntegrationId);
            var connection = connections.Require(integration.ConnectionId);
            var publisher = connectors.Require(integration.Provider) as IIssuePublisher ?? throw Unsupported();
            if (!publisher.Ability(connection.Settings).Allowed) throw new EngineException(PublicationErrors.NotAllowed, publisher.Ability(connection.Settings).Reason ?? "Esta conexão não escreve.");
            var access = await connections.AccessForAsync(connection, ct);

            for (var index = 0; index < items.Count; index++)
            {
                var item = items[index];
                if (item.State != PublicationItemStates.Pending) continue;
                if (stop)
                {
                    items[index] = NotSent(item, stopCode, stopMessage);
                    continue;
                }

                // Mais uma barreira: o que está na prévia já foi redigido, e aqui se confere de novo antes de sair da máquina.
                if (SecretScanner.ContainsSecret(TextOf(item)))
                {
                    items[index] = item with { State = PublicationItemStates.Failed, Result = new PublicationResult(null, null, PublicationErrors.SecretFound, "O texto traz um formato de segredo. Nada foi enviado.", clock.UtcNow) };
                    stop = true;
                    stopCode = PublicationErrors.SecretFound;
                    stopMessage = "Um item anterior foi barrado por trazer um formato de segredo.";
                    continue;
                }

                try
                {
                    var issue = item.Kind == PublicationItemKinds.Comment
                        ? await publisher.AddCommentAsync(access, item.Destination, item.Body, ct)
                        : await publisher.CreateIssueAsync(access, record.Destination.ProjectKey, item.IssueType ?? DefaultIssueType, item.Title, item.Body, item.Labels, ct);
                    item = item with { State = PublicationItemStates.Sent, Result = new PublicationResult(issue.Key, issue.Url, null, null, clock.UtcNow) };
                    item = await AttachAsync(projectId, assessment, publisher, access, item, issue.Key, ct);
                    items[index] = item;
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    var (code, message) = Describe(ex);
                    items[index] = item with { State = PublicationItemStates.Failed, Result = new PublicationResult(null, null, code, message, clock.UtcNow) };
                    stop = true;
                    stopCode = code;
                    stopMessage = message;
                }

                record = record with { Items = items };
                store.Save(record);
            }
        }
        catch (Exception ex)
        {
            var (code, message) = Describe(ex);
            for (var index = 0; index < items.Count; index++)
                if (items[index].State == PublicationItemStates.Pending) items[index] = NotSent(items[index], code, message);
            record = record with { Code = code, Message = message };
        }

        return Finish(record, items);
    }

    private async Task<PublicationItem> AttachAsync(
        string projectId, AssessmentRecord assessment, IIssuePublisher publisher, ConnectorAccess access, PublicationItem item, string issueKey, CancellationToken ct)
    {
        var images = item.Images.ToList();
        var failed = false;
        for (var index = 0; index < images.Count; index++)
        {
            var image = images[index];
            if (failed)
            {
                images[index] = image with { State = PublicationImageStates.NotSent, Code = "PUBLICATION_IMAGE_SKIPPED" };
                continue;
            }

            try
            {
                var bytes = ReadImage(projectId, assessment.Id, image.File, image.Sha256) ?? throw new EngineException(ExecutionErrors.EvidenceNotFound, "A imagem não está mais no disco ou não confere com o hash da prévia.");
                await publisher.AttachFileAsync(access, issueKey, image.FileName, bytes, ct);
                images[index] = image with { State = PublicationImageStates.Sent };
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                images[index] = image with { State = PublicationImageStates.Failed, Code = Describe(ex).Code };
                failed = true;
            }
        }
        return item with { Images = images };
    }

    private byte[]? ReadImage(string projectId, string assessmentId, string file, string sha256)
    {
        var evidence = artifacts.FindExecution(projectId, assessmentId)?.Scenarios.SelectMany(scenario => scenario.Evidence)
            .FirstOrDefault(candidate => candidate.Kind == "screenshot" && candidate.File == file);
        if (evidence is null || !string.Equals(evidence.Sha256, sha256, StringComparison.Ordinal)) return null;
        return artifacts.ReadEvidence(projectId, assessmentId, evidence);
    }

    private PublicationRecord Finish(PublicationRecord record, List<PublicationItem> items)
    {
        var attempted = items.Where(item => item.State != PublicationItemStates.Duplicate).ToList();
        var sent = attempted.Count(item => item.State == PublicationItemStates.Sent);
        var clean = attempted.All(item => item.State == PublicationItemStates.Sent && item.Images.All(image => image.State == PublicationImageStates.Sent));
        var state = clean ? PublicationStates.Published : sent > 0 ? PublicationStates.Partial : PublicationStates.Failed;
        var failure = attempted.FirstOrDefault(item => item.State == PublicationItemStates.Failed)?.Result;
        var done = record with
        {
            State = state,
            Items = items,
            FinishedAt = clock.UtcNow,
            Code = record.Code ?? failure?.Code,
            Message = record.Message ?? failure?.Message
        };
        store.Save(done);
        return done;
    }

    private PublicationRecord Close(PublicationRecord record, string state, string code, string message) =>
        record with { State = state, FinishedAt = clock.UtcNow, Code = code, Message = message };

    // Um envio que a queda do motor deixou no meio não se sabe como terminou: a tela diz isso e manda conferir no Jira.
    private PublicationRecord Reconcile(PublicationRecord record)
    {
        if (record.State != PublicationStates.Sending || _sending.Contains(record.Id)) return record;
        var items = record.Items.Select(item => item.State == PublicationItemStates.Pending ? NotSent(item, PublicationErrors.Interrupted, "O envio foi interrompido antes deste item.") : item).ToList();
        var fixedRecord = record with
        {
            State = PublicationStates.Unknown, Items = items, FinishedAt = clock.UtcNow, Code = PublicationErrors.Interrupted,
            Message = "O motor foi encerrado durante o envio. Confira no Jira o que foi criado antes de publicar de novo."
        };
        store.Save(fixedRecord);
        return fixedRecord;
    }

    private static PublicationItem NotSent(PublicationItem item, string? code, string? message) =>
        item with
        {
            State = PublicationItemStates.NotSent,
            Result = new PublicationResult(null, null, code, message, null),
            Images = [.. item.Images.Select(image => image with { State = PublicationImageStates.NotSent })]
        };

    private static (string Code, string Message) Describe(Exception ex) => ex switch
    {
        EngineException engine => (engine.Code, engine.Message),
        OperationCanceledException => (IntegrationErrors.Prefix + "WRITE_UNCERTAIN", "O envio foi cancelado no meio. Confira no Jira se o item chegou."),
        _ => (PublicationErrors.Internal, "O envio falhou por um erro do Spock. Nada do texto foi registrado aqui; confira no Jira antes de tentar de novo.")
    };

    private static EngineException Unsupported() =>
        new(PublicationErrors.DestinationUnsupported, "Este destino não recebe publicação. Por enquanto só o Jira.");

    private static string TextOf(PublicationItem item) =>
        item.Title + "\n" + string.Join('\n', item.Body.Select(block => block.Text + " " + string.Join(' ', block.Items ?? [])));

    private static string SiteHost(IReadOnlyDictionary<string, string> settings)
    {
        var site = settings.GetValueOrDefault(JiraConnector.SiteSetting) ?? "";
        return site.StartsWith("https://", StringComparison.Ordinal) ? site["https://".Length..] : site;
    }

    private sealed record Built(
        string RunId, string PlanHash, PublicationDestination Destination, PublicationOptions Options, IReadOnlyList<PublicationItem> Items, IReadOnlyList<string> Warnings, string Hash);

    private Built Build(string projectId, AssessmentRecord assessment, PublicationOptions raw, IReadOnlyList<PublicationRecord> history)
    {
        var integration = projects.Require(projectId, raw.IntegrationId);
        if (connectors.Find(integration.Provider) is not IIssuePublisher publisher) throw Unsupported();
        var connection = connections.Require(integration.ConnectionId);
        var ability = publisher.Ability(connection.Settings);
        if (!ability.Allowed) throw new EngineException(PublicationErrors.NotAllowed, ability.Reason ?? "Esta conexão não escreve.");

        if (assessments.Running.ContainsKey(assessment.Id))
            throw new EngineException(PublicationErrors.RunInProgress, "Há uma execução em andamento nesta avaliação. Espere ela terminar para publicar.");
        var execution = artifacts.FindExecution(projectId, assessment.Id)
            ?? throw new EngineException(PublicationErrors.NoResult, "Esta avaliação ainda não tem resultado para publicar.");
        var plan = artifacts.FindPlan(projectId, assessment.Id);

        var options = Normalize(raw, execution);
        var destination = new PublicationDestination(integration.Id, integration.Provider, SiteHost(connection.Settings), integration.Scope.Resource, integration.Scope.ResourceName, options.TaskKey);
        var selected = execution.Scenarios.Where(scenario => options.DefectScenarioIds.Contains(scenario.ScenarioId, StringComparer.Ordinal)).ToList();

        var text = new PublicationText(secrets.RedactorFor(assessment.Id));
        var images = ResolveImages(projectId, assessment.Id, execution, options, selected);
        var warnings = new List<string>();
        var items = new List<PublicationItem>();

        if (options.Summary)
        {
            var before = text.Redactions;
            var attached = images.Where(image => image.Target == "summary").Select(image => image.Image).ToList();
            var body = PublicationComposer.Summary(assessment, execution, plan, text, attached.Count);
            items.Add(MakeItem("summary", PublicationItemKinds.Comment, options.TaskKey!, text.Line($"Resumo da avaliação {assessment.Id} em {options.TaskKey}"), null, body, [], attached, text.Redactions - before, history, integration.Id));
        }

        foreach (var scenario in selected)
        {
            var before = text.Redactions;
            var id = "defect:" + scenario.ScenarioId;
            var attached = images.Where(image => image.Target == id).Select(image => image.Image).ToList();
            var planned = plan?.Plan.Scenarios.FirstOrDefault(candidate => candidate.Id == scenario.ScenarioId);
            var body = PublicationComposer.Defect(assessment, execution, scenario, planned, text, attached.Count);
            items.Add(MakeItem(id, PublicationItemKinds.Issue, integration.Scope.Resource, PublicationComposer.DefectTitle(scenario, text), options.IssueType, body, [PublicationComposer.Label], attached, text.Redactions - before, history, integration.Id));
            if (scenario.FailureClass is { } failureClass && failureClass != FailureClasses.Functional)
                warnings.Add($"O cenário «{text.Line(scenario.Title, 80)}» falhou por {FailureClassifier.Label(failureClass)}, não por um comportamento da aplicação. Vale conferir antes de abrir um defeito.");
        }

        if (items.Any(item => SecretScanner.ContainsSecret(TextOf(item))))
            throw new EngineException(PublicationErrors.SecretFound, "O texto a publicar traz um formato de segredo que o redator não conseguiu tirar. Nada será enviado.");

        if (execution.State != ExecutionStates.Finished)
            warnings.Add($"A execução não terminou normalmente (estado: {execution.State}). O resultado é parcial.");
        if (items.Any(item => item.Images.Count > 0))
            warnings.Add("As imagens mostram a tela como estava, sem borrão: valores que a aplicação exibia aparecem nelas. Só a credencial de teste é coberta.");
        if (text.Redactions > 0)
            warnings.Add($"{text.Redactions} texto(s) tiveram um trecho omitido pelo redator (formato de segredo).");
        if (items.Count > 0 && items.All(item => item.State == PublicationItemStates.Duplicate))
            warnings.Add("Tudo o que esta prévia traz já foi publicado neste destino.");

        return new Built(execution.RunId, execution.PlanHash, destination, options, items, warnings, PreviewHash(destination, execution, items));
    }

    private PublicationItem MakeItem(
        string id, string kind, string destination, string title, string? issueType, IReadOnlyList<RichBlock> body, IReadOnlyList<string> labels,
        IReadOnlyList<PublicationImage> images, int redactions, IReadOnlyList<PublicationRecord> history, string integrationId)
    {
        var hash = Hashing.Sha256(JsonSerializer.Serialize(new { kind, destination, title, issueType, body, labels, images = images.Select(image => new { image.File, image.Sha256 }) }));
        var earlier = history
            .Where(record => record.Destination.IntegrationId == integrationId)
            .SelectMany(record => record.Items)
            .FirstOrDefault(item => item.State == PublicationItemStates.Sent && item.ContentHash == hash && item.Result?.Key is not null);
        var duplicate = earlier is null ? null
            : new PublicationResult(earlier.Result!.Key, earlier.Result.Url, "PUBLICATION_DUPLICATE", $"Este conteúdo já foi publicado em {earlier.Result.Key}.", earlier.Result.At);
        return new PublicationItem(id, kind, destination, title, issueType, body, labels, images, redactions, hash,
            duplicate is null ? PublicationItemStates.Pending : PublicationItemStates.Duplicate, duplicate);
    }

    private static string PreviewHash(PublicationDestination destination, ExecutionRecord execution, IReadOnlyList<PublicationItem> items) =>
        Hashing.Sha256(JsonSerializer.Serialize(new
        {
            destination.IntegrationId, destination.Site, destination.ProjectKey, destination.TaskKey, execution.RunId, execution.PlanHash,
            items = items.Select(item => new { item.Id, item.ContentHash, item.State })
        }));

    private sealed record Resolved(string Target, PublicationImage Image);

    private List<Resolved> ResolveImages(string projectId, string assessmentId, ExecutionRecord execution, PublicationOptions options, List<ScenarioResult> selected)
    {
        var resolved = new List<Resolved>();
        foreach (var file in options.ImageFiles)
        {
            var owner = execution.Scenarios
                .SelectMany(scenario => scenario.Evidence.Select(evidence => (Scenario: scenario, Evidence: evidence)))
                .FirstOrDefault(pair => pair.Evidence.Kind == "screenshot" && pair.Evidence.File == file);
            if (owner.Evidence is null)
                throw new EngineException(PublicationErrors.ImageUnknown, "Uma das imagens marcadas não é uma imagem que esta avaliação registrou.");
            var bytes = artifacts.ReadEvidence(projectId, assessmentId, owner.Evidence)
                ?? throw new EngineException(PublicationErrors.ImageUnknown, "Uma das imagens marcadas não está mais no disco ou não confere com o hash registrado.");
            if (bytes.Length > MaxImageBytes)
                throw new EngineException(PublicationErrors.ImageUnknown, "Uma das imagens marcadas passa do tamanho que o Spock anexa (5 MB).");

            var target = selected.Any(scenario => scenario.ScenarioId == owner.Scenario.ScenarioId) ? "defect:" + owner.Scenario.ScenarioId
                : options.Summary ? "summary"
                : throw new EngineException(PublicationErrors.ImageWithoutTarget, "Uma imagem marcada não tem onde ser anexada: marque o resumo ou o defeito do cenário dela.");
            var name = $"spock-{owner.Scenario.ScenarioId}-{Path.GetFileName(file)}";
            resolved.Add(new Resolved(target, new PublicationImage(file, name, owner.Scenario.ScenarioId, owner.Evidence.StepIndex, owner.Evidence.Sha256, bytes.Length, PublicationImageStates.Pending, null)));
        }
        return resolved;
    }

    private static PublicationOptions Normalize(PublicationOptions raw, ExecutionRecord execution)
    {
        var task = (raw.TaskKey ?? "").Trim().ToUpperInvariant();
        if (raw.Summary && task.Length == 0)
            throw new EngineException(PublicationErrors.TaskRequired, "Informe a tarefa do Jira onde o resumo vira comentário (por exemplo APP-12).");
        if (task.Length > 0 && !JiraConnector.IssueKeyPattern().IsMatch(task))
            throw new EngineException(PublicationErrors.TaskInvalid, "A tarefa do Jira tem a forma APP-12.");

        var type = string.IsNullOrWhiteSpace(raw.IssueType) ? DefaultIssueType : raw.IssueType.Trim();
        if (type.Length > JiraConnector.MaxIssueTypeLength || type.Any(char.IsControl))
            throw new EngineException(PublicationErrors.IssueTypeInvalid, "O tipo do item é o nome que o projeto usa, por exemplo Bug.");

        var defects = (raw.DefectScenarioIds ?? []).Distinct(StringComparer.Ordinal).ToList();
        foreach (var id in defects)
        {
            var scenario = execution.Scenarios.FirstOrDefault(candidate => candidate.ScenarioId == id)
                ?? throw new EngineException(PublicationErrors.ScenarioUnknown, "Um dos cenários marcados não está no resultado desta avaliação.");
            if (scenario.State == ScenarioStates.Passed)
                throw new EngineException(PublicationErrors.ScenarioPassed, "Um cenário que passou não vira defeito.");
        }

        var files = (raw.ImageFiles ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (files.Count > MaxImages) throw new EngineException(PublicationErrors.TooManyImages, $"No máximo {MaxImages} imagens por publicação.");
        if (!raw.Summary && defects.Count == 0)
            throw new EngineException(PublicationErrors.NothingSelected, "Marque o resumo ou ao menos um cenário para virar defeito.");

        // Na ordem do resultado: a prévia e o hash não dependem da ordem em que a tela mandou os cenários.
        var ordered = execution.Scenarios.Select(scenario => scenario.ScenarioId).Where(defects.Contains).ToList();
        return new PublicationOptions(raw.IntegrationId, task.Length == 0 ? null : task, raw.Summary, ordered, type, files);
    }
}
