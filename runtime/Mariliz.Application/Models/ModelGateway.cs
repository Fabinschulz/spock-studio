using System.Diagnostics;
using System.Text.Json;
using Mariliz.Application.Execution;
using Mariliz.Application.Models.Local;
using Mariliz.Application.Ports;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Models;

// A chave não sai daqui para o runtime de IA, o journal ou a resposta. Uma conclusão do modelo não é veredito: quem decide continua sendo a verificação determinística.
public sealed class ModelGateway(
    IModelSettings settings,
    IModelTransport transport,
    TimeSpan? timeout = null,
    IModelChatTransport? chat = null,
    IModelCheckStore? checks = null,
    IClock? clock = null,
    IModelPreferences? preferences = null,
    IModelBudgetStore? budgets = null,
    TimeSpan? chatTimeout = null,
    IModelCompatibleGatewayStore? compatibleGateways = null,
    ILocalModelSelection? localModel = null,
    IOpenRouterCatalogClient? openRouterCatalog = null,
    IOpenRouterCatalogCache? openRouterCache = null,
    ILocalModelEngine? localEngine = null,
    ILocalModelServer? localServer = null)
{
    public const int MaxChatTokens = 8192;
    public const int MaxChatText = 64000;

    private readonly TimeSpan _chatTimeout = chatTimeout ?? ModelTimeouts.Chat;
    // A primeira chamada de um modelo de topo, ou de um gateway frio, passa dos 10 s de antes e marcava como erro uma chave que estava certa.
    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(30);

    // O provedor só precisa aceitá-la; a resposta não é usada.
    public const string ProbePrompt = "Responda apenas: ok";

    public const int ProbeMaxTokens = 8;

    private DateTimeOffset Now => clock?.UtcNow ?? DateTimeOffset.UtcNow;

    // Um modelo local em uso já é um modelo configurado: sem chave nenhuma, o Assistente e as revisões funcionam com ele.
    public ModelStatus Status()
    {
        var status = settings.Status();
        return !status.Configured && ActiveLocal() is not null ? new ModelStatus(true, ModelProviders.Local.Id) : status;
    }

    public ModelConnection Connection()
    {
        var configured = settings.Providers();
        var fallback = Default(configured);
        var providers = ModelProviders.All.Select(provider => ProviderState(Active(provider), configured.Contains(provider.Id), provider.Id == fallback?.Id)).ToList();
        return new ModelConnection(configured.Count > 0, fallback?.Id ?? "", providers, fallback is null ? [] : Purposes(configured, fallback), Budgets());
    }

    // Finalidade sem teto próprio (o juiz gasta do fluxo) não abre execução sozinha.
    public int Budget(string purpose) =>
        ModelBudgets.Find(purpose) is { } budget ? ModelBudgets.Resolve(budget, budgets?.Read()) : throw UnknownBudget();

    // Não depende de chave: a revisão de contexto já mostra o teto antes de haver modelo.
    public ModelConnection SetBudget(string purpose, int? tokens)
    {
        var budget = ModelBudgets.Find(purpose) ?? throw UnknownBudget();
        if (tokens is { } value && !budget.Accepts(value))
            throw new EngineException("MODEL_BUDGET_OUT_OF_RANGE",
                $"O teto de {budget.Label} vai de {ModelBudgets.Format(budget.MinTokens)} a {ModelBudgets.Format(budget.MaxTokens)} tokens.");

        budgets?.Write(purpose, tokens == budget.DefaultTokens ? null : tokens);
        return Connection();
    }

    private static EngineException UnknownBudget() => new("MODEL_BUDGET_UNKNOWN", "Essa finalidade não tem teto de tokens próprio.");

    private List<ModelBudgetState> Budgets()
    {
        var chosen = budgets?.Read();
        return ModelBudgets.All.Select(budget =>
        {
            var tokens = ModelBudgets.Resolve(budget, chosen);
            return new ModelBudgetState(budget.Purpose, budget.Label, budget.Description, tokens, budget.DefaultTokens, budget.MinTokens, budget.MaxTokens,
                tokens == budget.DefaultTokens);
        }).ToList();
    }

    private ProviderConnection ProviderState(ModelProvider provider, bool configured, bool isDefault)
    {
        var check = configured ? checks?.Read(provider.Id) : null;
        var status = !configured ? "none" : check?.Status ?? "untested";
        var compatible = ModelProviders.IsCompatible(provider.Id);
        return new ProviderConnection(provider.Id, provider.Name, configured, isDefault, status, configured ? settings.Protection(provider.Id) : null,
            check?.CheckedAt, check?.Error, provider.DefaultModel, provider.Models,
            compatible ? SelectedGateway().Id : null,
            compatible ? GatewayOptions() : null);
    }

    // Formato conferido, uma pergunta curta ao provedor e só então o cofre: se o provedor recusar (ou não responder), nada é gravado e a chave que já valia continua valendo.
    // Para OpenAI-compatible, o gateway é id da allowlist (nunca URL).
    public async Task<ModelConnection> ConnectAsync(string provider, string key, CancellationToken ct, string? gateway = null)
    {
        settings.Validate(provider, key);
        var target = Find(provider);
        CompatibleGateway? chosenGateway = null;
        if (ModelProviders.IsCompatible(target.Id))
        {
            chosenGateway = ModelCompatibleGateways.Find(gateway)
                ?? throw new EngineException("MODEL_GATEWAY_DENIED", "Escolha um destino OpenAI-compatible da lista permitida.");
            compatibleGateways?.Write(chosenGateway.Id);
            target = ModelProviders.WithGateway(chosenGateway);
        }
        else if (gateway is { Length: > 0 })
        {
            throw new EngineException("MODEL_GATEWAY_DENIED", "Só o provedor OpenAI-compatible aceita destino da allowlist.");
        }

        await ProbeAsync(target, key, ct);
        if (chosenGateway is not null
            && string.Equals(chosenGateway.Id, ModelCompatibleGateways.OpenRouter.Id, StringComparison.Ordinal))
            await RefreshOpenRouterCatalogAsync(key, ct);
        if (chosenGateway is not null) DropIncompatibleCompatibleChoices(SelectedGateway());

        settings.Save(provider, key);
        checks?.Write(provider, new ModelCheck("connected", Now, null));
        return Connection();
    }

    // As escolhas de modelo que eram dele deixam de valer, e o provedor padrão passa para outro que ainda tenha chave.
    public ModelConnection Remove(string provider)
    {
        Find(provider);
        settings.Remove(provider);
        checks?.Clear(provider);
        DropChoicesOf(provider);
        if (ModelProviders.IsCompatible(provider))
        {
            compatibleGateways?.Clear();
            openRouterCache?.Clear();
        }

        return Connection();
    }

    public ModelConnection SetDefaultProvider(string provider)
    {
        Find(provider);
        if (!settings.Providers().Contains(provider)) throw NotConfigured(provider);

        settings.SetDefault(provider);
        return Connection();
    }

    // Modelo de um provedor sem chave é recusado: a lista é o que o motor sabe chamar, e o agente nunca escolhe.
    public ModelConnection SetPurposeModel(string purpose, string? model)
    {
        if (ModelPurposes.Find(purpose) is null) throw new EngineException("MODEL_PURPOSE_UNKNOWN", "A finalidade não existe.");
        var configured = settings.Providers();
        if (configured.Count == 0) throw new EngineException("MODEL_NOT_CONFIGURED", "Nenhuma chave está configurada.");

        if (model is not null)
        {
            if (OwnerOf(model, configured) is not { } owner)
                throw new EngineException("MODEL_CHOICE_DENIED", "Esse modelo não está disponível: o provedor dele não tem chave.");
            // Compatible: o modelo precisa ser do gateway allowlisted ativo (estático ou catálogo OpenRouter), não de outro.
            if (ModelProviders.IsCompatible(owner.Id) && SelectedGateway().Models.All(option => option.Id != model))
                throw new EngineException("MODEL_CHOICE_DENIED", "Esse modelo não está disponível neste destino OpenAI-compatible.");
        }

        // Escolher o próprio modelo padrão é voltar ao padrão: a finalidade segue o provedor padrão se ele mudar.
        preferences?.Write(purpose, model == Default(configured)?.DefaultModel ? null : model);
        return Connection();
    }

    // Uma recusa não é exceção: fica registrada na conexão, que é o que a pessoa consulta. Sem provedor, testa o padrão.
    public async Task<ModelConnection> TestAsync(string? provider, CancellationToken ct)
    {
        var target = provider is null ? Default(settings.Providers()) ?? throw NotConfigured(null) : Active(Find(provider));
        if (!settings.TryGetKey(target.Id, out var key)) throw NotConfigured(target.Id);

        try
        {
            await ProbeAsync(target, key, ct);
            checks?.Write(target.Id, new ModelCheck("connected", Now, null));
        }
        catch (EngineException ex) when (ex.Code is "MODEL_AUTH_FAILED" or "MODEL_RATE_LIMITED" or "MODEL_UNAVAILABLE" or "MODEL_OVERLOADED" or "MODEL_TIMEOUT" or "MODEL_INVALID_RESPONSE")
        {
            checks?.Write(target.Id, new ModelCheck("error", Now, new ModelCheckError(ex.Code, ex.Message, Now)));
        }

        return Connection();
    }

    // Uma chave de antes da escolha de provedor é da OpenAI; sem o provedor guardado, vale o primeiro que tiver chave.
    private ModelProvider? Default(IReadOnlyList<string> configured)
    {
        if (configured.Count == 0) return null;
        var stored = settings.Status().Provider;
        var chosen = configured.Contains(stored) ? stored : configured[0];
        return Active(ModelProviders.Find(chosen)!);
    }

    private ModelProvider Active(ModelProvider provider) =>
        ModelProviders.IsCompatible(provider.Id) ? ModelProviders.WithGateway(SelectedGateway()) : provider;

    private CompatibleGateway SelectedGateway() =>
        WithOpenRouterCatalog(ModelCompatibleGateways.Find(compatibleGateways?.Read()) ?? ModelCompatibleGateways.Default);

    // Catálogo descoberto substitui a lista estática do OpenRouter; demais gateways ficam iguais.
    private CompatibleGateway WithOpenRouterCatalog(CompatibleGateway gateway)
    {
        if (!string.Equals(gateway.Id, ModelCompatibleGateways.OpenRouter.Id, StringComparison.Ordinal)) return gateway;
        if (openRouterCache?.Read() is not { Count: > 0 } cached) return gateway;
        var defaultModel = cached.Any(option => option.Id == gateway.DefaultModel)
            ? gateway.DefaultModel
            : cached.FirstOrDefault(option => option.Free)?.Id ?? cached[0].Id;
        return gateway with { Models = cached, DefaultModel = defaultModel };
    }

    private IReadOnlyList<CompatibleGatewayOption> GatewayOptions() =>
        ModelCompatibleGateways.All
            .Select(gateway =>
            {
                var effective = WithOpenRouterCatalog(gateway);
                return new CompatibleGatewayOption(effective.Id, effective.Name, effective.DefaultModel, effective.Models);
            })
            .ToList();

    // Inclui modelos só presentes no cache OpenRouter (fora da lista estática do código).
    private ModelProvider? OwnerOf(string model, IReadOnlyList<string> configured)
    {
        if (ModelProviders.ByModel(model) is { } known && configured.Contains(known.Id)) return Active(known);
        if (!configured.Contains(ModelProviders.Compatible.Id)) return null;
        var gateway = SelectedGateway();
        if (!string.Equals(gateway.Id, ModelCompatibleGateways.OpenRouter.Id, StringComparison.Ordinal)) return null;
        return gateway.Models.Any(option => option.Id == model) ? ModelProviders.WithGateway(gateway) : null;
    }

    private async Task RefreshOpenRouterCatalogAsync(string key, CancellationToken ct)
    {
        if (openRouterCatalog is null || openRouterCache is null) return;
        try
        {
            var models = await openRouterCatalog.DiscoverAsync(key, ct);
            if (models.Count > 0) openRouterCache.Write(models);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Discovery é melhor-esforço: lista estática ou cache anterior continua valendo.
        }
    }

    private static ModelProvider Find(string provider) =>
        ModelProviders.Find(provider) ?? throw new EngineException("MODEL_PROVIDER_DENIED", "O provedor não está disponível.");

    private static EngineException NotConfigured(string? provider) =>
        new("MODEL_NOT_CONFIGURED", provider is null ? "Nenhuma chave está configurada." : "Este provedor não tem chave configurada.");

    // Uma escolha vale se o provedor do modelo tem chave; senão a finalidade segue o padrão.
    private (ModelProvider Provider, string Model, bool Chosen)? Resolve(string purpose, IReadOnlyList<string> configured)
    {
        var chosen = preferences?.Read();
        if (chosen is not null && chosen.TryGetValue(purpose, out var model) && OwnerOf(model, configured) is { } owner)
        {
            if (ModelProviders.IsCompatible(owner.Id) && owner.Models.All(option => option.Id != model))
                return Default(configured) is { } fallback ? (fallback, fallback.DefaultModel, false) : null;
            return (owner, model, true);
        }

        return Default(configured) is { } next ? (next, next.DefaultModel, false) : null;
    }

    private List<ModelPurposeState> Purposes(IReadOnlyList<string> configured, ModelProvider fallback) =>
        ModelPurposes.All.Select(purpose =>
        {
            var (provider, model, chosen) = Resolve(purpose.Id, configured) ?? (fallback, fallback.DefaultModel, false);
            return new ModelPurposeState(purpose.Id, purpose.Label, purpose.Description, provider.Id, model, !chosen);
        }).ToList();

    private void DropChoicesOf(string provider)
    {
        if (preferences is null) return;
        var configured = settings.Providers().Append(provider).Distinct(StringComparer.Ordinal).ToList();
        var dropped = preferences.Read()
            .Where(choice => OwnerOf(choice.Value, configured)?.Id == provider)
            .Select(choice => choice.Key)
            .ToList();
        foreach (var purpose in dropped) preferences.Write(purpose, null);
    }

    private void DropIncompatibleCompatibleChoices(CompatibleGateway gateway)
    {
        if (preferences is null) return;
        var allowed = gateway.Models.Select(option => option.Id).ToHashSet(StringComparer.Ordinal);
        var configured = settings.Providers();
        var dropped = preferences.Read()
            .Where(choice =>
            {
                var owner = OwnerOf(choice.Value, configured.Append(ModelProviders.Compatible.Id).Distinct(StringComparer.Ordinal).ToList());
                return owner?.Id == ModelProviders.Compatible.Id && !allowed.Contains(choice.Value);
            })
            .Select(choice => choice.Key)
            .ToList();
        foreach (var purpose in dropped) preferences.Write(purpose, null);
    }

    // Falha do lado do provedor (demora, indisponível, sobrecarregado) não diz nada sobre a chave: uma segunda tentativa evita que um tropeço
    // passageiro marque como "Com erro" uma chave válida. Chave recusada ou limite de uso não se repete.
    private async Task ProbeAsync(ModelProvider provider, string key, CancellationToken ct)
    {
        try
        {
            await ProbeOnceAsync(provider, key, ct);
        }
        catch (EngineException ex) when (ex.Code is "MODEL_TIMEOUT" or "MODEL_UNAVAILABLE" or "MODEL_OVERLOADED")
        {
            await ProbeOnceAsync(provider, key, ct);
        }
    }

    private async Task ProbeOnceAsync(ModelProvider provider, string key, CancellationToken ct)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(_timeout);
        try
        {
            await transport.SendAsync(provider.Endpoint, key, ProbePrompt, ProbeMaxTokens, budget.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new EngineException("MODEL_TIMEOUT", "O modelo não respondeu no prazo.");
        }
    }

    // Falhas transitórias do provedor: outro com chave tenta na sequência. Auth, limite de taxa e resposta inválida não
    // mudam de provedor: a falha é da chave, do pedido ou do contrato, não de disponibilidade.
    private static readonly HashSet<string> FailoverCodes = new(StringComparer.Ordinal)
    {
        "MODEL_TIMEOUT", "MODEL_UNAVAILABLE", "MODEL_OVERLOADED"
    };

    // As mensagens saem sem a chave nem formato de segredo, e a resposta volta pela mesma redação. Quem cobra o orçamento é o chamador.
    // Com mais de um provedor configurado, uma falha transitória do escolhido passa ao próximo (Model Hub: reserva).
    // Com onText, o texto chega aos poucos já sem segredo (ChatTextPreview); a resposta devolvida é a mesma da chamada de uma vez.
    public async Task<ChatCompletion> ChatAsync(ChatRequest request, CancellationToken ct, string purpose = ModelPurposes.Workflow,
        Action<string>? onText = null)
    {
        if (chat is null) throw new EngineException("MODEL_NOT_CONFIGURED", "Nenhum modelo está configurado.");
        ChatTools.Validate(request);

        var candidates = Candidates(purpose).ToList();
        if (candidates.Count == 0) throw new EngineException("MODEL_NOT_CONFIGURED", "Nenhum modelo está configurado.");

        EngineException? last = null;
        string? requestedProvider = null;
        foreach (var (provider, model) in candidates)
        {
            if (!TryGetKey(provider, out var key)) continue;
            requestedProvider ??= provider.Id;
            try
            {
                var completion = await ChatOnceAsync(provider, model, key, request, ct, onText);
                return completion with
                {
                    Provider = provider.Id,
                    FallbackFrom = requestedProvider == provider.Id ? null : requestedProvider
                };
            }
            catch (EngineException ex) when (FailoverCodes.Contains(ex.Code) && candidates.Count > 1)
            {
                last = ex;
            }
        }

        throw last ?? new EngineException("MODEL_NOT_CONFIGURED", "Nenhum modelo está configurado.");
    }

    // A leitura de imagem vai a um destino só: o que a pessoa viu e confirmou. Sem reserva em outro provedor, mesmo com falha transitória, porque a
    // imagem sairia para quem ela não autorizou. Modelo sem visão e motor local não contam.
    public ModelVisionTarget? VisionTarget(string purpose = ModelPurposes.Workflow) =>
        VisionCandidate(purpose) is { } target ? new ModelVisionTarget(target.Provider.Id, target.Provider.Name, target.Model) : null;

    public async Task<ChatCompletion> VisionChatAsync(ChatRequest request, CancellationToken ct, string purpose = ModelPurposes.Workflow)
    {
        if (VisionCandidate(purpose) is not { } target)
            throw new EngineException("MODEL_VISION_UNAVAILABLE", "Nenhum modelo configurado lê imagens.");
        TryGetKey(target.Provider, out var key);
        var completion = await ChatOnceAsync(target.Provider, target.Model, key, request, ct);
        return completion with { Provider = target.Provider.Id };
    }

    private (ModelProvider Provider, string Model)? VisionCandidate(string purpose)
    {
        if (chat is null) return null;
        foreach (var candidate in Candidates(purpose))
            if (ModelVision.Supports(candidate.Provider, candidate.Model) && TryGetKey(candidate.Provider, out _)) return candidate;
        return null;
    }

    private async Task<ChatCompletion> ChatOnceAsync(ModelProvider provider, string model, string key, ChatRequest request, CancellationToken ct,
        Action<string>? onText = null)
    {
        string Clean(string text) => Redact(text, key);
        var messages = request.Messages.Select(m => m with
        {
            Content = Clean(m.Content),
            ToolCalls = m.ToolCalls?.Select(call => call with { Arguments = ChatTools.Redacted(call.Arguments, Clean) }).ToList()
        }).ToList();
        var bounded = request with { Messages = messages, MaxTokens = Math.Clamp(request.MaxTokens, 1, MaxChatTokens) };

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(_chatTimeout);
        ChatTransportResult result;
        var clock = Stopwatch.StartNew();
        IAsyncDisposable? lease = null;
        try
        {
            if (ModelProviders.IsLocal(provider.Id) && localServer is not null)
                lease = await localServer.LeaseAsync(model, budget.Token);
            result = onText is null
                ? await chat!.SendChatAsync(provider.Endpoint, key, model, bounded, budget.Token)
                : await chat!.StreamChatAsync(provider.Endpoint, key, model, bounded, new ChatTextPreview(onText, Clean, MaxChatText).Push, budget.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new EngineException("MODEL_TIMEOUT", "O modelo não respondeu no prazo.");
        }
        // O código segue o mesmo: é ele que faz a nuvem assumir, quando há chave. Só a mensagem diz o que fazer com o motor local.
        catch (EngineException ex) when (ModelProviders.IsLocal(provider.Id) && ex.Code == "MODEL_UNAVAILABLE")
        {
            var hint = localEngine?.Spec.Id == LocalEngines.EmbeddedId
                ? "O motor local do Spock não respondeu. Confira se o modelo está ativo."
                : "O motor local não respondeu. Abra o Ollama e tente de novo.";
            throw new EngineException(ex.Code, hint);
        }
        finally
        {
            clock.Stop();
            if (lease is not null) await lease.DisposeAsync();
        }

        var text = Clean(result.Text);
        if (text.Length > MaxChatText) text = text[..MaxChatText];
        var calls = ChatTools.Accepted(bounded, result.ToolCalls)
            .Select(call => call with { Arguments = ChatTools.Redacted(call.Arguments, Clean) }).ToList();
        var input = Math.Max(0, result.InputTokens);
        var output = Math.Max(0, result.OutputTokens);
        return new ChatCompletion(text, model, result.ModelVersion, input, output, HashOf(messages, bounded.OfferedTools), provider.Id,
            CostUsd: ModelPrices.EstimateUsd(model, input, output), DurationMs: Math.Max(0, clock.ElapsedMilliseconds),
            ToolCalls: calls.Count > 0 ? calls : null);
    }

    // Ordem: o da finalidade (ou o padrão), depois os demais configurados na ordem do catálogo, cada um com o modelo
    // escolhido para a finalidade nele ou o padrão do provedor. O modelo local em uso é o padrão no lugar do provedor padrão, mas uma
    // finalidade em que a pessoa escolheu um modelo de nuvem continua nele; a nuvem fica de reserva para o motor local fora do ar.
    private IEnumerable<(ModelProvider Provider, string Model)> Candidates(string purpose)
    {
        var configured = settings.Providers();
        var primary = Resolve(purpose, configured);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        if (ActiveLocal() is { } local && primary is not { Chosen: true })
        {
            seen.Add(local.Id);
            yield return (local, local.DefaultModel);
        }

        if (primary is { } first && seen.Add(first.Provider.Id))
            yield return (first.Provider, first.Model);

        foreach (var id in ModelProviders.All.Select(provider => provider.Id).Where(configured.Contains))
        {
            if (!seen.Add(id)) continue;
            var provider = Active(ModelProviders.Find(id)!);
            yield return (provider, ModelFor(purpose, provider, configured));
        }
    }

    private ModelProvider? ActiveLocal() =>
        localModel?.Read() is { } chosen && LocalModelCatalog.Find(chosen) is { } spec
            ? ModelProviders.LocalWith(spec, localEngine?.Spec)
            : null;

    private bool TryGetKey(ModelProvider provider, out string key)
    {
        if (ModelProviders.IsLocal(provider.Id))
        {
            key = "";
            return true;
        }

        return settings.TryGetKey(provider.Id, out key);
    }

    private string ModelFor(string purpose, ModelProvider provider, IReadOnlyList<string> configured)
    {
        var chosen = preferences?.Read();
        if (chosen is not null && chosen.TryGetValue(purpose, out var model)
            && OwnerOf(model, configured) is { } owner && owner.Id == provider.Id
            && provider.Models.Any(option => option.Id == model))
            return model;
        return provider.DefaultModel;
    }

    private static string HashOf(IReadOnlyList<ChatMessage> messages, IReadOnlyList<ChatTool>? tools = null)
    {
        // Só a mensagem com imagem ou com ferramenta leva o que tem a mais: o hash das conversas de texto fica como era.
        var shaped = messages.Select(m => m switch
        {
            { Images.Count: > 0 } => (object)new { role = m.Role, content = m.Content, images = m.Images!.Select(image => Hashing.Sha256(image.Data)).ToArray() },
            { ToolCalls.Count: > 0 } => new { role = m.Role, content = m.Content, toolCalls = m.ToolCalls!.Select(c => new { c.Id, c.Name, arguments = c.Arguments.ToJsonString() }).ToArray() },
            { ToolCallId: not null } => new { role = m.Role, content = m.Content, toolCallId = m.ToolCallId },
            _ => new { role = m.Role, content = m.Content }
        });
        var json = tools is { Count: > 0 }
            ? JsonSerializer.Serialize(new { messages = shaped, tools = tools.Select(t => new { t.Name, t.Description, schema = t.InputSchema.ToJsonString() }) })
            : JsonSerializer.Serialize(shaped);
        return Hashing.Sha256(json);
    }

    private static string Redact(string text, string key)
    {
        if (text.Length == 0) return text;
        if (key.Length > 0) text = text.Replace(key, "[omitido]", StringComparison.Ordinal);
        return SecretScanner.RedactLines(text);
    }
}
