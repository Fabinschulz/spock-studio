using Mariliz.Application.Mcp;
using Mariliz.Application.Analysis;
using Mariliz.Application.Workflows;
using Mariliz.Application.Design;
using Mariliz.Application.Discovery;
using Mariliz.Application.Ideas;
using Mariliz.Application.Ports;
using Mariliz.Application.Specification;
using Mariliz.Core.Discovery;
using Mariliz.Core.Plan;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Harness;

internal sealed partial class HarnessComposition(
    DiscoveryReport report, IProjectFiles files, DeclaredConfig? declared, ProposalResult proposal, PlanOptions options)
{
    // O plano, a validação e o perfil usam esta mesma pergunta.
    internal static bool IsJavascriptStack(StackFinding stack) => Technologies.RulesOf(stack.Id) == RuleFamily.Javascript;

    internal static bool IsRepositoryCommand(ToolingFinding tool) => tool.Command is not null && tool.Kind is "build" or "test" or "lint" or "typecheck";

    private readonly List<Limitation> _limitations = [];
    private readonly List<Observation> _observations = [];
    private readonly List<string> _risks = [];
    private IReadOnlyList<DatabaseDeclaration>? _effectiveDatabases;
    private readonly List<ComponentDecision> _decisions = [];
    private readonly List<DesiredFile> _desired = [];
    private readonly List<PlannedCommand> _commands = [];
    private readonly HarnessNaming _naming = files.Naming();
    private readonly string _proposalOrigin = proposal.Proposal is not null ? DecisionOrigins.HarnessEngineer : DecisionOrigins.Baseline;

    private readonly ArchitectureDocuments _architecture = ArchitectureDocuments.Read(files);
    private List<string> _exclusion = [];

    public ComposeResult Build()
    {
        NoteProposalStatus();
        NoteDetectedFacts();
        NoteRepositoryRisks();

        var requested = RequestedEnvironments();
        var environment = ResolveEnvironment(requested);
        if (environment is null)
        {
            _limitations.Add(new(LimitationCodes.EnvironmentNotSelected, "Selecione o ambiente de IA do projeto para planejar a configuração."));
            return new ComposeResult("", _proposalOrigin, [], _decisions, [], _limitations, _observations, _risks);
        }
        if (requested is not null) requested = [environment, .. requested.Where(e => e != environment)];

        _exclusion = ComponentRequest.Effective(declared?.Components.Exclude ?? [], options.ExcludeComponents ?? [], options.IncludeComponents ?? []);
        AddDeclarationOnce(environment, requested);

        if ((requested ?? [environment]).FirstOrDefault(e => !AiEnvironments.Supported.Contains(e)) is { } unsupported)
            return BlockUnsupportedEnvironment(unsupported);

        var environments = AddDeclarationEdit(requested) ?? requested ?? (declared?.Environments is { Count: > 0 } listed ? listed : [environment]);
        environment = environments[0];
        var components = CreateComponentSelector(RetiredComponents(environments));
        if (environments.Contains(AiEnvironments.ClaudeCode))
        {
            AddCoreComponents(components);
            AddStackRules(components);
            AddArchitectureRule(components);
            AddRepositoryCommands(components);
            AddProposedRules();
            AddHooks(components);
            AddIdeIntegration(components);
            AddSpecification();
        }
        else
        {
            // O Harness Engineer é um agente do Claude Code: sem ele entre os ambientes, pedir a proposta dele não leva a nada.
            _limitations.RemoveAll(l => l.Code == LimitationCodes.HarnessEngineerNotInvoked);
            _limitations.Add(new(LimitationCodes.EnvironmentPartial,
                "Sem o Claude Code entre os ambientes, o Spock grava por enquanto a ligação com a IDE (bloco, MCP e hooks) e a skill do contrato de evidência em .agents/skills. Agentes, regras, o hook de política e a estrutura de especificação ainda são só do Claude Code."));
        }
        // Uma IDE que saiu da lista passa pelo mesmo caminho: as peças dela são dispensadas e saem como numa dispensa.
        // O AGENTS.md é do Codex quando ele está na lista; com Cursor e sem Codex, o Cursor é o dono (o terminal não lê .mdc).
        var cursorOwnsAgentsMd = environments.Contains(AiEnvironments.Cursor) && !environments.Contains(AiEnvironments.Codex);
        if (environments.Contains(AiEnvironments.Codex) || Retiring(components, AiEnvironments.Codex))
            AddCodexIntegration(components, environments.Contains(AiEnvironments.Codex), cursorOwnsAgentsMd);
        if (environments.Contains(AiEnvironments.Cursor) || Retiring(components, AiEnvironments.Cursor))
            AddCursorIntegration(components, environments.Contains(AiEnvironments.Cursor), environments);
        AddAgentsSkills(components, environments);
        // Por último: o servidor do banco divide o .mcp.json, o .cursor/mcp.json e o .codex/config.toml com o do Spock, e entra em cima dele.
        AddDatabases(components, environments);

        return new ComposeResult(environment, _proposalOrigin, _desired, _decisions, _commands, _limitations,
            [.. _observations, .. proposal.Proposal?.Observations ?? []],
            [.. _risks, .. proposal.Proposal?.Risks ?? []]);
    }

    // Nulo quando a tela não pediu uma lista ou pediu a mesma da declaração. O Claude Code não sai por aqui: a saída dele
    // levaria agentes, regras e a estrutura de especificação, o que ainda não tem caminho seguro.
    private IReadOnlyList<string>? RequestedEnvironments()
    {
        if (options.AiEnvironments is not { Count: > 0 } requested) return null;
        if (declared?.Environments is not { Count: > 0 } current) return requested;
        if (current.Contains(AiEnvironments.ClaudeCode) && !requested.Contains(AiEnvironments.ClaudeCode))
        {
            _limitations.Add(new(LimitationCodes.EnvironmentRemovalUnsupported,
                "O Claude Code continua entre os ambientes: tirá-lo de um projeto já configurado ainda não é feito pelo plano. Dispense os componentes dele na tela Projeto, se quiser."));
            requested = [AiEnvironments.ClaudeCode, .. requested];
        }
        return requested.ToHashSet(StringComparer.Ordinal).SetEquals(current) ? null : requested;
    }

    // O principal da declaração continua principal enquanto estiver na lista.
    private string? ResolveEnvironment(IReadOnlyList<string>? requested)
    {
        if (!string.IsNullOrWhiteSpace(declared?.PrimaryEnvironment))
            return requested is null || requested.Contains(declared!.PrimaryEnvironment) ? declared!.PrimaryEnvironment : requested[0];
        if (requested is not null) return requested[0];
        if (!string.IsNullOrWhiteSpace(options.AiEnvironment)) return options.AiEnvironment;
        return report.AiEnvironments.Count == 1 ? report.AiEnvironments[0].Id : null;
    }

    private static readonly (string Environment, string[] Components)[] IdeComponents =
    [
        (AiEnvironments.Codex, [Catalog.IdeCodexBootstrap, Catalog.IdeCodexMcp, Catalog.HookCodexSession, Catalog.HookCodexPrompt, Catalog.HookCodexStop, Catalog.IdeCodexDatabaseMcp]),
        (AiEnvironments.Cursor, [Catalog.IdeCursorRule, Catalog.IdeCursorMcp, Catalog.HookCursorSession, Catalog.HookCursorStop, Catalog.IdeCursorDatabaseMcp])
    ];

    // Peças que o Spock gravou para uma IDE que não está mais entre os ambientes.
    private HashSet<string> RetiredComponents(IReadOnlyCollection<string> environments)
    {
        var managed = (ManagedLockFile.Read(files)?.Components.Select(c => c.Id) ?? []).ToHashSet(StringComparer.Ordinal);
        var retired = IdeComponents.Where(ide => !environments.Contains(ide.Environment))
            .SelectMany(ide => ide.Components).Where(managed.Contains).ToHashSet(StringComparer.Ordinal);
        if (!AgentsSkillApplies(environments) && managed.Contains(Catalog.SkillAgentsHarnessContract))
            retired.Add(Catalog.SkillAgentsHarnessContract);
        // O bloco do AGENTS.md está na lista do Codex, mas o Cursor também o grava quando o Codex não está.
        // Sem isto, o plano seguinte de um projeto só com Cursor apagaria o arquivo que acabou de aplicar.
        if (environments.Contains(AiEnvironments.Cursor))
            retired.Remove(Catalog.IdeCodexBootstrap);
        return retired;
    }

    private static bool Retiring(ComponentSelector components, string environment) =>
        IdeComponents.Single(ide => ide.Environment == environment).Components.Any(components.IsRetired);

    private void NoteProposalStatus()
    {
        if (!proposal.Present)
        {
            _limitations.Add(new(LimitationCodes.HarnessEngineerNotInvoked,
                $"O Harness Engineer ainda não gerou {_naming.Proposal}; o plano usa as regras-base. Peça a proposta ao agente no seu ambiente de IA e planeje de novo."));
        }
        else if (proposal.Proposal is null)
        {
            foreach (var error in proposal.Errors.Take(10))
                _limitations.Add(new(LimitationCodes.ProposalInvalid, "Proposta do Harness Engineer rejeitada: " + error));
        }
    }

    private void NoteDetectedFacts()
    {
        foreach (var stack in report.Stacks)
        {
            var root = stack.Root.Length == 0 ? "." : stack.Root;
            _observations.Add(new("fact",
                $"{stack.Name} {stack.Version ?? "(versão desconhecida)"} em '{root}' (confiança {ConfidenceText.Of(stack.Confidence)}).",
                stack.Evidence.Take(3).Select(e => e.Path).ToList()));
        }

        foreach (var warning in report.Warnings.Where(w => w.Code is DiscoveryWarningCodes.ConflictingPackageManagers or DiscoveryWarningCodes.UnrecognizedHarnessFiles))
            _observations.Add(new("fact", warning.Message, warning.Paths));
    }

    private void NoteRepositoryRisks()
    {
        if (report.Git.HasUncommittedChanges == true)
            _risks.Add("Há alterações locais não commitadas; a aplicação preserva arquivos editados, mas commitar antes facilita revisar e reverter.");
        if (!report.Git.IsRepository)
            _risks.Add("A pasta não é um repositório git; a reversão depende apenas do backup da aplicação.");
    }

    // A declaração é criada uma vez; depois é da pessoa.
    private void AddDeclarationOnce(string environment, IReadOnlyList<string>? requested)
    {
        if (declared is not null || files.FileExists(_naming.Declaration)) return;

        var config = new DeclaredConfig
        {
            Project = { Id = options.StableId, Name = report.ProjectName }, AiEnvironment = environment,
            AiEnvironments = requested is { Count: > 1 } ? [.. requested] : null, Components = { Exclude = [.. _exclusion] }
        };
        _desired.Add(new(_naming.Declaration, ComponentKind.Config, Catalog.ConfigDeclaration, DecisionOrigins.Baseline,
            "Declaração do projeto: ambiente de IA e método. É seu depois de criado; a aplicação só a lê.", config.ToYaml(), "file"));
    }

    private ComposeResult BlockUnsupportedEnvironment(string environment)
    {
        _limitations.Add(new(LimitationCodes.EnvironmentNotSupported,
            $"O ambiente '{environment}' foi detectado ou selecionado, mas esta versão configura só o Claude Code e a ligação do Codex e do Cursor. Apenas a declaração ({_naming.Declaration}) pode ser criada de forma genérica; agentes, skills, regras e hooks não foram gerados."));

        foreach (var component in Catalog.Components.Where(c => c.Kind != ComponentKind.Config))
            _decisions.Add(new(component.Kind, component.Id, ComponentDecisions.Blocked,
                $"Sem suporte implementado e testado para '{environment}'.", DecisionOrigins.Baseline, []));

        return new ComposeResult(environment, _proposalOrigin, _desired, _decisions, [], _limitations, _observations, _risks);
    }

    // Edições pontuais, cada uma só com o plano aprovado: os pedidos feitos na tela (components.exclude e a lista de
    // ambientes) e, uma vez, o project.id (F1). Saem todas no mesmo arquivo desejado. Devolve os ambientes que valem,
    // ou nulo quando a lista não muda.
    private IReadOnlyList<string>? AddDeclarationEdit(IReadOnlyList<string>? requested)
    {
        var text = declared is null ? null : files.ReadText(_naming.Declaration);
        if (text is null) return null;
        var reasons = new List<string>();
        IReadOnlyList<string>? environments = null;

        if (requested is not null)
        {
            if (DeclarationEditor.WithEnvironments(text, requested) is { } withEnvironments)
            {
                text = withEnvironments;
                environments = requested;
                reasons.Add($"Grava os ambientes de IA escolhidos ({string.Join(", ", requested)}).");
            }
            else
            {
                _limitations.Add(new(LimitationCodes.DeclarationNotEditable,
                    $"A troca de ambientes não entrou no plano: aiEnvironment e aiEnvironments de {_naming.Declaration} não estão num formato que a aplicação edite com segurança. Edite a lista à mão e planeje de novo."));
                environments = declared!.Environments;
            }
        }

        if (string.IsNullOrEmpty(declared!.Project?.Id) && options.StableId is { } stableId)
        {
            if (DeclarationEditor.WithProjectId(text, stableId) is { } withId)
            {
                text = withId;
                reasons.Add("Grava o id estável do projeto em project.id: clones e worktrees passam a ser reconhecidos como o mesmo projeto.");
            }
            else
            {
                _limitations.Add(new(LimitationCodes.DeclarationNotEditable,
                    $"O id estável do projeto não entrou no plano: o trecho project de {_naming.Declaration} não está num formato que a aplicação edite com segurança. Acrescente \"id: {stableId}\" dentro de project e planeje de novo."));
            }
        }

        if (options.Databases is { } wanted)
        {
            // A porta escrita à mão na declaração não é do formulário: continua onde está.
            var merged = wanted.Select(database => database.Port is null && declared.Databases?.FirstOrDefault(item => item.Id == database.Id)?.Port is { } port
                ? new DatabaseDeclaration { Id = database.Id, Engine = database.Engine, Port = port, Ssl = database.Ssl, Path = database.Path, MaxRows = database.MaxRows }
                : database).ToList();
            if (DeclarationEditor.WithDatabases(text, merged) is { } withDatabases)
            {
                if (withDatabases != text)
                {
                    text = withDatabases;
                    reasons.Add("Grava os bancos declarados em databases, sem credencial nem endereço: eles ficam só no computador de cada pessoa.");
                }
                _effectiveDatabases = merged;
            }
            else
            {
                _limitations.Add(new(LimitationCodes.DeclarationNotEditable,
                    $"Os bancos não entraram no plano: a seção databases de {_naming.Declaration} não está num formato que a aplicação edite com segurança. Edite-a à mão e planeje de novo."));
            }
        }

        var declaredList = declared.Components.Exclude ?? [];
        if (!_exclusion.SequenceEqual(declaredList, StringComparer.Ordinal))
        {
            if (DeclarationEditor.WithExcluded(text, _exclusion) is { } withExcluded)
            {
                text = withExcluded;
                reasons.Add("Grava o seu pedido em components.exclude.");
            }
            else
            {
                _limitations.Add(new(LimitationCodes.DeclarationNotEditable,
                    $"O pedido de dispensar ou voltar a aplicar componentes não entrou no plano: o trecho components.exclude de {_naming.Declaration} não está num formato que a aplicação edite com segurança. Edite a lista à mão e planeje de novo."));
                _exclusion = [.. declaredList];
            }
        }

        if (reasons.Count > 0)
            _desired.Add(new(_naming.Declaration, ComponentKind.Config, Catalog.ConfigDeclaration, DecisionOrigins.Declared,
                string.Join(" ", reasons) + " O restante do arquivo fica como está.", text, "file"));
        return environments;
    }

    private ComponentSelector CreateComponentSelector(HashSet<string> retired)
    {
        var excluded = _exclusion.ToHashSet(StringComparer.Ordinal);
        var requested = excluded.Except(declared?.Components.Exclude ?? [], StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        var proposed = proposal.Proposal?.Decisions.ToDictionary(d => d.Id, StringComparer.Ordinal) ?? [];
        var managed = (ManagedLockFile.Read(files)?.Components.Select(c => c.Id) ?? []).ToHashSet(StringComparer.Ordinal);
        return new ComponentSelector(excluded, requested, proposed, managed, retired, _decisions, _limitations, _naming.Declaration);
    }

    private void AddCoreComponents(ComponentSelector components)
    {
        if (components.Wants(Catalog.AgentHarnessEngineer, true, "Planeja a configuração do Harness a partir de evidências do projeto.", []))
        {
            _desired.Add(RuleContent.Asset(_naming, _naming.HarnessEngineerAgent, ComponentKind.Agent, Catalog.AgentHarnessEngineer, Catalog.Asset(Catalog.AgentHarnessEngineer),
                $"Agente que propõe a composição do Harness em {_naming.Proposal}."));
            _desired.Add(RuleContent.Asset(_naming, _naming.ProposalSchema, ComponentKind.Agent, Catalog.AgentHarnessEngineer, "schemas/harness-proposal.v1.schema.json",
                "Schema da proposta que o Harness Engineer deve seguir."));
        }

        if (components.Wants(Catalog.AgentCodeReviewer, true, "Revisão de diffs com evidência, somente leitura.", []))
            _desired.Add(RuleContent.Asset(_naming, _naming.CodeReviewerAgent, ComponentKind.Agent, Catalog.AgentCodeReviewer, Catalog.Asset(Catalog.AgentCodeReviewer),
                "Revisor independente, sem permissão de escrita."));

        if (components.Wants(Catalog.AgentVerifier, true, "Verificação independente de requisitos e critérios de aceite, como o ciclo de especificação exige.", [$"{SpecificationManifest.SkillDirectory} (estrutura fixa)"]))
            _desired.Add(RuleContent.Asset(_naming, _naming.VerifierAgent, ComponentKind.Agent, Catalog.AgentVerifier, Catalog.Asset(Catalog.AgentVerifier),
                "Verificador do ciclo spec-driven (autor diferente do verificador)."));

        if (components.Wants(Catalog.SkillHarnessContract, true, "Contrato único de evidência e confiança lido por todos os agentes.", []))
            _desired.Add(RuleContent.Asset(_naming, _naming.HarnessContractSkill, ComponentKind.Skill, Catalog.SkillHarnessContract, Catalog.Asset(Catalog.SkillHarnessContract),
                "Contrato de evidência compartilhado por referência."));

        if (components.Wants(Catalog.RuleGeneral, true, "Regras de método, limites, testes, erros, segurança e conclusão.", []))
            _desired.Add(RuleContent.Asset(_naming, _naming.RuleGeneral, ComponentKind.Rule, Catalog.RuleGeneral, Catalog.Asset(Catalog.RuleGeneral), "Regras gerais do produto."));
    }

    private void AddStackRules(ComponentSelector components)
    {
        foreach (var profile in StackRuleProfiles.All)
            AddStackRule(components, profile);

        // Detectadas, mas sem regra de stack: o plano diz isso em vez de calar.
        foreach (var stack in report.Stacks.Where(s => Technologies.RulesOf(s.Id) == RuleFamily.None))
            _limitations.Add(new(LimitationCodes.NoRuleProfile,
                $"{stack.Name} foi detectado em '{(stack.Root.Length == 0 ? "." : stack.Root)}', mas ainda não há perfil de regras para ele; nenhuma regra de stack foi gerada."));

        var withoutProfile = _architecture.Stack
            .Where(item => item.Language && Technologies.RulesOf(item.StackId) == RuleFamily.None && !report.Stacks.Any(stack => stack.Id == item.StackId))
            .ToList();
        foreach (var item in withoutProfile)
            _limitations.Add(new(LimitationCodes.NoRuleProfile,
                $"A arquitetura aprovada planeja {Describe(item)}, mas ainda não há perfil de regras para essa stack; nenhuma regra de stack foi gerada."));

        var other = _architecture.Stack.Where(item => !item.Language).Select(Describe).ToList();
        if (other.Count > 0)
            _observations.Add(new("fact", $"Da arquitetura aprovada, sem regra de stack: {string.Join(", ", other)}.", [_architecture.ArchitectureFile]));

        foreach (var profile in PatternRuleProfiles.All)
            AddPatternRule(components, profile);
        AddConventionRule(components);
        foreach (var profile in StackSkillProfiles.All)
            AddStackSkill(components, profile);
    }

    private void AddConventionRule(ComponentSelector components)
    {
        var analysis = ArchitectureAnalyzer.Analyze(report.ProjectId, files, DateTimeOffset.UnixEpoch);
        if (components.Wants(Catalog.RuleProjectConventions, ProjectConventions.Applies(analysis),
                "A análise de arquitetura encontrou camadas .NET ou estrutura de frontend: o agente segue o que o projeto já faz.",
                ProjectConventions.Evidence(analysis), "A análise de arquitetura não encontrou projeto .NET nem frontend React.", DecisionOrigins.Baseline))
            _desired.Add(new(_naming.RuleProjectConventions, ComponentKind.Rule, Catalog.RuleProjectConventions, DecisionOrigins.Baseline,
                "Convenções do projeto, da análise de arquitetura.", ProjectConventions.Render(analysis), "file"));
    }

    private void AddStackSkill(ComponentSelector components, StackSkillProfile profile)
    {
        var detected = report.Stacks.Where(stack => profile.Technologies.Contains(stack.Id)).ToList();
        var planned = _architecture.PlannedOnly(report.Stacks, id => profile.Technologies.Contains(id));
        var origin = detected.Count > 0 ? DecisionOrigins.Baseline : DecisionOrigins.Architecture;
        List<string> evidence = detected.Count > 0 ? EvidencePaths(detected) : [_architecture.ArchitectureFile];
        if (components.Wants(profile.Component, detected.Count > 0 || planned.Count > 0, $"Skill {profile.Name} para a stack do projeto.", evidence,
                $"Nenhuma stack {profile.Name} detectada nem planejada na arquitetura.", origin))
            _desired.Add(new(_naming.StackSkill(profile.Stack), ComponentKind.Skill, profile.Component, origin,
                $"Skill {profile.Name}: o que não copiar e checklist de conclusão.", StackSkillProfiles.Render(_naming, profile), "file"));
    }

    // Os frameworks que dizem que o projeto conversa com sistema externo: com eles, a §6.9 do catálogo entra na regra .NET.
    private static readonly string[] IntegrationFrameworks = ["polly", "masstransit", "aws-sdk"];

    private void AddPatternRule(ComponentSelector components, PatternRuleProfile profile)
    {
        var detected = report.Stacks.Where(stack => PatternRuleProfiles.Wants(profile, stack.Id)).ToList();
        var planned = _architecture.PlannedOnly(report.Stacks, id => PatternRuleProfiles.Wants(profile, id));
        var stacks = detected.Count > 0 ? detected : planned;
        var ids = report.Stacks.Select(stack => stack.Id).Concat(_architecture.Stack.Select(item => item.StackId).OfType<string>()).ToList();
        var patterns = OrganizationReferences.Patterns.Where(profile.Selects).ToList();
        var applies = PatternRuleProfiles.Applies(profile, ids, report.Frameworks.Select(framework => framework.Id).ToList()) && patterns.Count > 0;

        var notes = new List<string>();
        if (profile == PatternRuleProfiles.Dotnet && !report.Frameworks.Any(framework => IntegrationFrameworks.Contains(framework.Id)))
        {
            var integration = patterns.Where(pattern => pattern.Subsection.StartsWith(PatternRuleProfiles.IntegrationSubsection, StringComparison.Ordinal)).ToList();
            patterns = patterns.Except(integration).ToList();
            if (integration.Count > 0)
                notes.Add($"External integrations ({integration[0].Id} to {integration[^1].Id}) are left out: no resilience, messaging or cloud SDK " +
                          "package was detected. Read them with `spock_architecture_reference` when the project starts calling an external system.");
        }
        // A interface segue a decisão de design system gravada em Da ideia ao projeto; sem decisão, o kit é oferecido, não imposto nem calado.
        if (profile == PatternRuleProfiles.React)
            notes.AddRange(UiKitGuidance.RuleNotes(InterfaceDecision.Read(files), report.Frameworks.Any(framework => framework.Id == "mariliz-ui-kit"), detected.Count > 0));
        // O formato da interface (SPA ou site, menu, gaveta, janela, lista e formulário) é decidido do escopo, sem a pessoa pedir: o agente recebe a análise.
        if (profile == PatternRuleProfiles.React) AddInterfaceLayoutNote(notes, files, detected.Count > 0);

        var origin = detected.Count > 0 ? DecisionOrigins.Baseline : DecisionOrigins.Architecture;
        var reason = $"Padrões {profile.Name} da pasta Organização para a stack {(detected.Count > 0 ? "detectada" : "planejada na arquitetura aprovada")}.";
        List<string> evidence = detected.Count > 0 ? EvidencePaths(detected) : [_architecture.ArchitectureFile];
        if (!components.Wants(profile.Component, applies, reason, evidence, $"Nenhuma stack {profile.Name} detectada nem planejada na arquitetura.", origin))
            return;

        var path = Catalog.FilesOf(profile.Component, _naming).Single();
        var provenance = ReferenceProvenances.Of(patterns);
        _desired.Add(new(path, ComponentKind.Rule, profile.Component, origin, $"Padrões {profile.Name} da pasta Organização, um por linha.",
            RuleContent.ForPatterns(profile, stacks, patterns, notes), "file", Reference: provenance));

        // Numa revisão do catálogo, o plano diz o que mudou na regra que o projeto já tem, além de mostrar a atualização do arquivo.
        if (ManagedLockFile.Read(files)?.Components.FirstOrDefault(component => component.Id == profile.Component)?.Reference is { } recorded
            && ReferenceProvenances.Changes(recorded.ToProvenance(), provenance) is { Count: > 0 } changes)
            _observations.Add(new("fact", $"A referência dos padrões {profile.Name} mudou: {string.Join("; ", changes)}.", [path]));
    }

    private static string Describe(PlannedStack item) => item.Area.Length == 0 ? item.Choice : $"{item.Choice} ({item.Area})";

    // O que a descoberta achou no código vale mais; a arquitetura só completa uma família que o projeto ainda não tem.
    private void AddStackRule(ComponentSelector components, StackRuleProfile profile)
    {
        var (component, asset, globs, name) = (profile.Component, profile.Asset, profile.Globs, profile.Name);
        var path = Catalog.FilesOf(component, _naming).Single();
        bool family(string id) => Technologies.RulesOf(id) == profile.Family;
        var detected = report.Stacks.Where(stack => family(stack.Id)).ToList();
        var planned = _architecture.PlannedOnly(report.Stacks, family);
        var stacks = detected.Count > 0 ? detected : planned;
        var origin = detected.Count > 0 ? DecisionOrigins.Baseline : DecisionOrigins.Architecture;
        var reason = detected.Count > 0
            ? $"Stack {name} detectada."
            : $"Stack {name} planejada na arquitetura aprovada ({string.Join(", ", planned.Select(stack => stack.Name))}); ainda sem arquivos no projeto.";
        List<string> evidence = detected.Count > 0 ? EvidencePaths(detected) : [_architecture.ArchitectureFile];

        if (components.Wants(component, stacks.Count > 0, reason, evidence, $"Nenhuma stack {name} detectada nem planejada na arquitetura.", origin))
            _desired.Add(new(path, ComponentKind.Rule, component, origin, $"Regras da stack {name}.", RuleContent.ForStack(_naming, asset, stacks, globs), "file"));
    }

    private void AddArchitectureRule(ComponentSelector components)
    {
        if (components.Wants(Catalog.RuleArchitecture, _architecture.Exists,
                "Documentos aprovados em Da ideia ao projeto: o agente segue a especificação, a arquitetura e o backlog.",
                [.. _architecture.Present], $"Nenhum documento de arquitetura em {_naming.ArchitectureFolder}.", DecisionOrigins.Architecture))
            _desired.Add(new(_naming.RuleArchitecture, ComponentKind.Rule, Catalog.RuleArchitecture, DecisionOrigins.Architecture,
                "Pede ao agente que siga os documentos aprovados e cite os ids deles.", RuleContent.ForArchitecture(_architecture.Present), "file"));
    }

    private static List<string> EvidencePaths(IEnumerable<StackFinding> stacks) =>
        stacks.SelectMany(s => s.Evidence.Take(2).Select(e => e.Path)).ToList();

    private void AddRepositoryCommands(ComponentSelector components)
    {
        var commands = report.Tooling.Where(IsRepositoryCommand).ToList();
        var evidence = commands.SelectMany(t => t.Evidence.Take(1).Select(e => e.Path)).Distinct().ToList();

        if (components.Wants(Catalog.RuleRepoCommands, commands.Count > 0, "Comandos de build, teste e lint detectados nos arquivos do projeto.", evidence, "Nenhum comando de build ou teste foi detectado."))
            _desired.Add(new(_naming.RuleRepo, ComponentKind.Rule, Catalog.RuleRepoCommands, DecisionOrigins.Baseline,
                "Comandos reais do repositório, com a evidência de cada um.", RuleContent.ForRepository(commands), "file"));
    }

    private void AddSpecification()
    {
        var plan = SpecificationPlanner.Plan(report, files, options, _exclusion);
        _decisions.Add(plan.Decision);
        if (plan.Command is { } command) _commands.Add(command);
        _limitations.AddRange(plan.Limitations);
        if (plan.Risk is { } risk) _risks.Add(risk);
    }

    private void AddProposedRules()
    {
        foreach (var rule in proposal.Proposal?.AdditionalRules ?? [])
        {
            var id = Catalog.CustomRulePrefix + rule.Id;
            if (_exclusion.Contains(id, StringComparer.Ordinal))
            {
                // Registrada como dispensada para que o arquivo já escrito saia pelo plano, como nos demais componentes.
                _decisions.Add(new(ComponentKind.Rule, id, ComponentDecisions.Skip, $"Excluída em {_naming.Declaration} (components.exclude).", DecisionOrigins.Declared, []));
                continue;
            }

            _decisions.Add(new(ComponentKind.Rule, id, ComponentDecisions.Enable, rule.Justification, DecisionOrigins.HarnessEngineer, rule.Evidence));
            _desired.Add(new(_naming.CustomRule(rule.Id), ComponentKind.Rule, id, DecisionOrigins.HarnessEngineer,
                "Regra específica do repositório proposta pelo Harness Engineer.", RuleContent.ForProposal(rule), "file"));
        }
    }

    private void AddRegion(ComponentSelector components, string id, bool applicable, string baselineReason, string? notApplicableReason, ComponentKind kind, string path, string mode,
        string region, string content, string reason, bool releaseWhenInapplicable = false)
    {
        if (!components.Wants(id, applicable, baselineReason, [], notApplicableReason))
        {
            // Só a dispensa pedida tira o trecho; não se aplicar nesta máquina (sem o lançador) não apaga o que a equipe versiona.
            // Exceção: o banco some do arquivo quando a equipe tira a declaração, porque o trecho é consequência dela.
            if (components.Releasing(id) || releaseWhenInapplicable) ReleaseRegion(id, kind, path, mode, region);
            return;
        }
        // Outro trecho do mesmo arquivo já composto nesta execução (o servidor do Spock e o do banco no .mcp.json): o novo entra em
        // cima do conteúdo dele, não do disco, e os dois viram um só arquivo desejado.
        var previousIndex = _desired.FindIndex(file => file.Path == path);
        var previous = previousIndex >= 0 ? _desired[previousIndex] : null;
        if (previous is not null && !ManagedRegion.IsRegionMode(previous.Mode) && previous.Mode != "release")
        {
            BlockComponent(id, LimitationCodes.IdeRegionBlocked, $"{path} já é gerenciado por outro componente em outro modo; corrija o catálogo.");
            return;
        }

        var (file, problem) = ManagedRegion.Desired(files, path, mode, region, content, kind, id, DecisionOrigins.Baseline, reason, previous?.Content);
        if (file is null)
        {
            BlockComponent(id, LimitationCodes.IdeRegionBlocked, $"{problem} Corrija o arquivo e planeje de novo.");
            return;
        }
        if (previous is null)
        {
            _desired.Add(file);
            return;
        }

        // Depois de uma saída (release), o que sobra do arquivo é só o trecho novo.
        var parts = ManagedRegion.IsRegionMode(previous.Mode) ? previous.Regions.Append(new RegionPart(id, region, reason)).ToList() : null;
        _desired[previousIndex] = parts is null
            ? file
            : file with { ComponentId = previous.ComponentId, Region = previous.Region, Reason = previous.Reason, Kind = previous.Kind, Parts = parts };
    }

    private const string DatabaseConfigReason = "Configuração do DBHub gerada de 'databases' no spock.yaml: variáveis de ambiente no lugar das credenciais, somente leitura e com teto de linhas.";

    // O banco da equipe nas IDEs: o arquivo do DBHub, só com referências a variáveis de ambiente, e em cada IDE uma chave ao lado da do
    // Spock que chama spock db. Nenhuma credencial nem endereço vai para o projeto: ficam na máquina de cada pessoa. O arquivo não
    // depende do lançador; a chave só entra onde o lançador spock existe.
    private void AddDatabases(ComponentSelector components, IReadOnlyList<string> environments)
    {
        var databases = _effectiveDatabases ?? declared?.Databases ?? [];
        var any = databases.Count > 0;
        var launcher = report.Tools.Spock is not null;

        if (components.Wants(Catalog.ConfigDatabase, any, DatabaseConfigReason, [], "O projeto não declara bancos (databases no spock.yaml)."))
            _desired.Add(new(_naming.DatabaseConfig, ComponentKind.Config, Catalog.ConfigDatabase, DecisionOrigins.Declared, DatabaseConfigReason,
                DatabaseMcp.Toml(databases), "file"));

        const string where = "Registra, ao lado do servidor do Spock, o comando spock db, que liga o banco declarado à IDE por um servidor DBHub somente leitura.";
        var applicable = any && launcher;
        var unavailable = any ? LauncherMissing : "O projeto não declara bancos.";
        // O trecho sai quando a equipe tira a declaração; sem o lançador nesta máquina ele só deixa de ser gravado.
        if (environments.Contains(AiEnvironments.ClaudeCode))
            AddRegion(components, Catalog.IdeDatabaseMcp, applicable, where, unavailable, ComponentKind.Tool, Catalog.PathMcpJson,
                ManagedRegion.JsonKey, DatabaseMcp.ClaudeRegion, DatabaseMcp.ClaudeServer(), where, releaseWhenInapplicable: !any);
        if (environments.Contains(AiEnvironments.Codex) || Retiring(components, AiEnvironments.Codex))
            AddRegion(components, Catalog.IdeCodexDatabaseMcp, applicable, where, unavailable, ComponentKind.Tool, Catalog.PathCodexConfig,
                ManagedRegion.TomlTable, DatabaseMcp.CodexRegion, DatabaseMcp.CodexServer(), where, releaseWhenInapplicable: !any);
        if (environments.Contains(AiEnvironments.Cursor) || Retiring(components, AiEnvironments.Cursor))
            AddRegion(components, Catalog.IdeCursorDatabaseMcp, applicable, where, unavailable, ComponentKind.Tool, Catalog.PathCursorMcp,
                ManagedRegion.JsonKey, DatabaseMcp.CursorRegion, DatabaseMcp.CursorServer(), where, releaseWhenInapplicable: !any);

        if (!any) return;
        foreach (var note in DatabaseMcp.SetupNotes(databases)) _observations.Add(new("fact", note, []));
        _risks.Add("O banco chega à IDE por um servidor externo, o DBHub (MIT), que o Spock inicia com npx e que baixa o pacote na primeira vez. O Spock entrega a senha "
            + "direto ao processo dele, mas não vê o que passa por ele e não o audita. A regra de somente leitura é uma segunda barreira: use no banco um usuário só com permissão de leitura.");
        if (!launcher && !_limitations.Any(l => l.Code == LimitationCodes.LauncherMissing))
            _limitations.Add(new(LimitationCodes.LauncherMissing,
                LauncherMissing + " Até lá, o plano não grava a chave do banco; ela chama o comando spock."));
    }

    // Tira só o trecho que o Spock escreveu e ninguém editou; o que foi editado à mão fica, com o aviso.
    private void ReleaseRegion(string id, ComponentKind kind, string path, string mode, string region)
    {
        var entry = ManagedLockFile.Read(files)?.ManagedFiles.FirstOrDefault(e => e.Path == path && e.Component == id && e.Region == region);
        var text = files.ReadText(path);
        if (entry is null || text is null) return;
        try
        {
            if (ManagedRegion.Extract(mode, region, text) is not { } onDisk) return;
            if (ManagedRegion.Hash(onDisk) != entry.Sha256)
            {
                _limitations.Add(new(LimitationCodes.IdeRegionBlocked, $"{path}: o trecho do Spock foi editado à mão e não sai sem você decidir; apague-o à mão se quiser."));
                return;
            }
            var existing = _desired.FindIndex(file => file.Path == path);
            if (existing >= 0)
            {
                // Outro trecho do mesmo arquivo continua desejado: a mudança é uma só, e sai deste trecho em cima do conteúdo composto.
                _desired[existing] = _desired[existing] with
                {
                    Content = ManagedRegion.Remove(mode, region, _desired[existing].Content),
                    Releases = [.. _desired[existing].Releases ?? [], new RegionPart(id, region, "O componente foi dispensado: sai só o trecho do Spock; o resto do arquivo fica.")]
                };
                return;
            }
            _desired.Add(new(path, kind, id, DecisionOrigins.Declared, "O componente foi dispensado: sai só o trecho do Spock; o resto do arquivo fica.",
                ManagedRegion.Remove(mode, region, text), "release", region));
        }
        catch (FormatException ex)
        {
            _limitations.Add(new(LimitationCodes.IdeRegionBlocked, $"{path}: {ex.Message}"));
        }
    }

    private void BlockComponent(string id, string code, string reason)
    {
        var index = _decisions.FindLastIndex(d => d.ComponentId == id);
        if (index >= 0) _decisions[index] = _decisions[index] with { Decision = ComponentDecisions.Blocked, Justification = reason };
        _limitations.Add(new(code, reason));
    }

    private void BlockPolicyHook(string decisionReason, string limitation)
    {
        var index = _decisions.FindLastIndex(d => d.ComponentId == Catalog.HookPolicy);
        if (index >= 0)
            _decisions[index] = _decisions[index] with { Decision = ComponentDecisions.Blocked, Justification = decisionReason };

        _limitations.Add(new(LimitationCodes.HookBlocked, limitation));
    }

    private static void AddInterfaceLayoutNote(List<string> notes, IProjectFiles files, bool projectExists)
    {
        var resolved = InterfaceLayouts.Resolve(files);
        // Um projeto React que já existe e não traz nenhum sinal de escopo (sem desenho gravado, sem recursos, sem rotas) não ganha uma recomendação inventada.
        var hasSignals = resolved.Stored || resolved.Layout.Signals.Resources > 0 || resolved.Layout.Signals.ExistingRoutes > 0;
        if (projectExists && !hasSignals) return;
        notes.Add(InterfaceLayoutGuidance.RuleNote(resolved));
    }
}
