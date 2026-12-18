using Mariliz.Application.Mcp;
using Mariliz.Application.Discovery;
using Mariliz.Application.Specification;
using Mariliz.Core.Plan;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Harness;

// O que liga cada IDE ao Spock: Claude Code, Codex e Cursor.
internal sealed partial class HarnessComposition
{
    // C2: o que liga o Claude Code ao Spock, nos arquivos da equipe e só no trecho do Spock (ManagedRegion).
    private void AddIdeIntegration(ComponentSelector components)
    {
        var launcher = report.Tools.Spock is not null;
        AddRegion(components, Catalog.IdeClaudeBootstrap, true, "Diz à IDE como chegar ao contexto do Spock: hook de sessão, MCP e busca.", null,
            ComponentKind.Rule, Catalog.PathClaudeMd, ManagedRegion.Block, ClaudeBlockId, ClaudeBlock,
            "Bloco do Spock no CLAUDE.md: como chegar ao contexto do projeto.");
        AddRegion(components, Catalog.IdeMcpServer, launcher, "Liga o servidor MCP do Spock ao Claude Code pelo comando spock, sem caminho desta máquina.",
            LauncherMissing, ComponentKind.Tool, Catalog.PathMcpJson, ManagedRegion.JsonKey, McpServerKey, McpServer,
            "Registra o servidor MCP do Spock (spock mcp --project-dir .) no .mcp.json.");
        if (!launcher)
            _limitations.Add(new(LimitationCodes.LauncherMissing,
                LauncherMissing + " Até lá, o plano não grava o servidor MCP nem o hook de sessão; conecte a IDE pela tela Agentes."));
    }

    // C3: o que liga o Codex ao Spock. O mesmo bloco no AGENTS.md, o servidor no .codex/config.toml e os hooks no
    // .codex/hooks.json, que tem o formato do .claude/settings.json e aceita o texto do hook na saída padrão.
    // Sem `active`, o Codex saiu da lista: as peças dele são dispensadas, sem os avisos de quem vai usá-lo.
    private void AddCodexIntegration(ComponentSelector components, bool active, bool cursorOwnsAgentsMd)
    {
        var launcher = report.Tools.Spock is not null;
        // Com o Cursor dono do bloco, esta passagem não registra de novo o mesmo componente (uma decisão só).
        // Sem dono, a saída do Codex libera o trecho; com o Codex na lista, o bloco continua aqui.
        // `active` evita gravar MCP, hooks ou AGENTS.md só porque o bloco compartilhado saiu com o Cursor.
        if (!cursorOwnsAgentsMd)
            AddRegion(components, Catalog.IdeCodexBootstrap, active, "Diz ao Codex como chegar ao contexto do Spock: hook de sessão, MCP e busca.", null,
                ComponentKind.Rule, Catalog.PathAgentsMd, ManagedRegion.Block, ClaudeBlockId, ClaudeBlock,
                "Bloco do Spock no AGENTS.md: como chegar ao contexto do projeto.");
        AddRegion(components, Catalog.IdeCodexMcp, active && launcher, "Liga o servidor MCP do Spock ao Codex pelo comando spock, sem caminho desta máquina.",
            LauncherMissing, ComponentKind.Tool, Catalog.PathCodexConfig, ManagedRegion.TomlTable, CodexMcpTable, CodexMcpServer,
            "Registra o servidor MCP do Spock (spock mcp --project-dir .) no .codex/config.toml.");

        if (active || components.Releasing(Catalog.HookCodexSession) || components.Releasing(Catalog.HookCodexPrompt)
            || components.Releasing(Catalog.HookCodexStop))
        {
            var current = files.ReadText(Catalog.PathCodexHooks);
            var text = current;
            string? owner = null;
            var reasons = new List<string>();
            MergeLauncherHooks(components, Catalog.PathCodexHooks, Catalog.HookCodexSession, Catalog.HookCodexPrompt, ref text, ref owner, reasons);
            MergeStopHook(components, Catalog.PathCodexHooks, Catalog.HookCodexStop, ref text, ref owner, reasons);
            if (owner is not null)
                _desired.Add(new(Catalog.PathCodexHooks, ComponentKind.Hook, owner, DecisionOrigins.Baseline, string.Join(" ", reasons), text!, "merge"));
            else if (text is not null && text != current)
                _desired.Add(new(Catalog.PathCodexHooks, ComponentKind.Hook, Catalog.HookCodexSession, DecisionOrigins.Declared, string.Join(" ", reasons), text, "release"));
        }

        if (!active) return;
        if (launcher)
            _risks.Add("O Codex só lê .codex/config.toml e .codex/hooks.json em projeto confiável, e cada hook novo ou alterado só roda depois de revisto com /hooks no Codex. Confiar no projeto e nos hooks é com a pessoa.");
        else if (!_limitations.Any(l => l.Code == LimitationCodes.LauncherMissing))
            _limitations.Add(new(LimitationCodes.LauncherMissing,
                LauncherMissing + " Até lá, o plano não grava o servidor MCP nem os hooks; conecte a IDE pela tela Agentes."));
    }

    // C3: o que liga o Cursor ao Spock. A regra é um arquivo do Spock (alwaysApply), o servidor fica numa chave do
    // .cursor/mcp.json e o hook de sessão no .cursor/hooks.json, que tem formato próprio e lê o contexto de um JSON.
    // Sem Codex na lista, o mesmo bloco do AGENTS.md entra aqui: o terminal Grok Build não carrega .mdc.
    private void AddCursorIntegration(ComponentSelector components, bool active, IReadOnlyCollection<string> environments)
    {
        var launcher = report.Tools.Spock is not null;
        if (components.Wants(Catalog.IdeCursorRule, true, "Diz ao Cursor como chegar ao contexto do Spock: hook de sessão, MCP e busca.", []))
            _desired.Add(new(Catalog.PathCursorRule, ComponentKind.Rule, Catalog.IdeCursorRule, DecisionOrigins.Baseline,
                "Regra do Spock no Cursor, sempre aplicada: como chegar ao contexto do projeto.", CursorRule, "file"));
        // AGENTS.md é do Codex quando ele está na lista. Aqui só entra com o Cursor ativo e sem Codex.
        // A saída do bloco, quando ninguém mais o usa, fica na passagem do Codex (o componente é o mesmo).
        if (active && !environments.Contains(AiEnvironments.Codex))
            AddRegion(components, Catalog.IdeCodexBootstrap, true,
                "Diz ao terminal do Cursor e a outras ferramentas que leem AGENTS.md como chegar ao contexto do Spock.", null,
                ComponentKind.Rule, Catalog.PathAgentsMd, ManagedRegion.Block, ClaudeBlockId, ClaudeBlock,
                "Bloco do Spock no AGENTS.md: necessário no terminal (que não carrega .mdc); a janela de agentes também lê AGENTS.md.");
        AddRegion(components, Catalog.IdeCursorMcp, launcher, "Liga o servidor MCP do Spock ao Cursor pelo comando spock, sem caminho desta máquina.",
            LauncherMissing, ComponentKind.Tool, Catalog.PathCursorMcp, ManagedRegion.JsonKey, McpServerKey, CursorMcpServer,
            "Registra o servidor MCP do Spock (spock mcp --project-dir ${workspaceFolder}) no .cursor/mcp.json.");

        var current = files.ReadText(Catalog.PathCursorHooks);
        string? text = current;
        string? owner = null;
        var reasons = new List<string>();
        if (components.Wants(Catalog.HookCursorSession, launcher,
                "Entrega ao Cursor, no começo de cada sessão, o contexto de abertura do projeto (spock context session --ide cursor).", [], LauncherMissing))
        {
            var (merged, error) = CursorHooksMerger.MergeSession(text);
            if (merged is null)
                BlockComponent(Catalog.HookCursorSession, LimitationCodes.HookBlocked, error ?? $"{Catalog.PathCursorHooks} não pôde ser mesclado.");
            else
            {
                if (merged != text) reasons.Add("Registra o hook de início de sessão (spock context session --ide cursor).");
                text = merged;
                owner ??= Catalog.HookCursorSession;
            }
        }
        else if (components.Releasing(Catalog.HookCursorSession) && CursorHooksMerger.ReleaseSession(text) is { } releasedSession)
        {
            text = releasedSession;
            reasons.Add("O hook de sessão foi dispensado: sai só o registro dele.");
        }

        // Stop com followup_message; mesmo hooks.json (sessão + stop), um único arquivo desejado.
        if (components.Wants(Catalog.HookCursorStop, launcher,
                "Ao fim do turno na janela Cursor, lembra a revisão se houve alteração (spock context stop --ide cursor).", [], LauncherMissing))
        {
            var (merged, error) = CursorHooksMerger.MergeStop(text);
            if (merged is null)
                BlockComponent(Catalog.HookCursorStop, LimitationCodes.HookBlocked, error ?? $"{Catalog.PathCursorHooks} não pôde ser mesclado.");
            else
            {
                if (merged != text) reasons.Add("Registra o hook de fim de turno (spock context stop --ide cursor).");
                text = merged;
                owner ??= Catalog.HookCursorStop;
            }
        }
        else if (components.Releasing(Catalog.HookCursorStop) && CursorHooksMerger.ReleaseStop(text) is { } releasedStop)
        {
            text = releasedStop;
            reasons.Add("O hook de fim de turno foi dispensado: sai só o registro dele.");
        }

        if (owner is not null)
            _desired.Add(new(Catalog.PathCursorHooks, ComponentKind.Hook, owner, DecisionOrigins.Baseline,
                string.Join(" ", reasons) + " O restante do arquivo é preservado.", text!, "merge"));
        else if (text is not null && text != current)
            _desired.Add(new(Catalog.PathCursorHooks, ComponentKind.Hook, Catalog.HookCursorSession, DecisionOrigins.Declared,
                string.Join(" ", reasons), text, "release"));

        if (!active) return;
        _limitations.Add(new(LimitationCodes.PromptHookUnavailable,
            "O Cursor não tem hook por prompt que injete contexto: se o contexto mudar no meio da sessão, o aviso chega só quando o agente chamar spock_context_bootstrap pelo MCP."));
        _observations.Add(new("fact",
            "Na janela de agentes, o hook de sessão não espera o contexto antes do primeiro prompt: a regra .mdc (alwaysApply) e o AGENTS.md são a entrega garantida; o hook é reserva. O terminal não carrega .mdc - use o AGENTS.md.",
            [Catalog.PathCursorRule, Catalog.PathAgentsMd]));
        if (launcher)
            _risks.Add("O Cursor só roda hooks de projeto em workspace confiável e pede aprovação antes de usar cada ferramenta MCP. Confiar no workspace e aprovar as ferramentas é com a pessoa.");
        else if (!_limitations.Any(l => l.Code == LimitationCodes.LauncherMissing))
            _limitations.Add(new(LimitationCodes.LauncherMissing,
                LauncherMissing + " Até lá, o plano não grava o servidor MCP nem o hook; conecte a IDE pela tela Agentes."));
    }

    // C3: o Codex só lê skills em .agents/skills. O Cursor lê ali e também em .claude/skills, então com o Claude Code na
    // lista ele já tem a skill, e uma segunda cópia apareceria duas vezes.
    private static bool AgentsSkillApplies(IReadOnlyCollection<string> environments) =>
        environments.Contains(AiEnvironments.Codex)
        || (environments.Contains(AiEnvironments.Cursor) && !environments.Contains(AiEnvironments.ClaudeCode));

    private void AddAgentsSkills(ComponentSelector components, IReadOnlyCollection<string> environments)
    {
        var claude = environments.Contains(AiEnvironments.ClaudeCode);
        var codex = environments.Contains(AiEnvironments.Codex);
        if (!AgentsSkillApplies(environments))
        {
            // Registrada como dispensada para o arquivo sair pelo plano.
            if (components.IsRetired(Catalog.SkillAgentsHarnessContract)) components.Wants(Catalog.SkillAgentsHarnessContract, false, "", []);
            return;
        }

        if (components.Wants(Catalog.SkillAgentsHarnessContract, true,
                "Contrato de evidência e confiança na pasta de skills que o Codex e o Cursor leem.", []))
            _desired.Add(RuleContent.Asset(_naming, _naming.AgentsHarnessContractSkill, ComponentKind.Skill, Catalog.SkillAgentsHarnessContract,
                Catalog.Asset(Catalog.SkillAgentsHarnessContract), "Contrato de evidência em .agents/skills, para o Codex e o Cursor."));

        if (codex && claude)
            _observations.Add(new("fact",
                $"A estrutura de especificação fica em {SpecificationManifest.SkillDirectory}, que o Codex não lê: o ciclo spec-driven continua só no Claude Code.",
                [SpecificationManifest.SkillDirectory]));
    }

    private const string CursorMcpServer = """{"type":"stdio","command":"spock","args":["mcp","--project-dir","${workspaceFolder}"]}""";

    private static readonly string CursorRule = string.Join("\n",
        "---",
        "description: Como chegar ao contexto do Spock Studio neste projeto",
        "alwaysApply: true",
        "---",
        "",
        "## Spock Studio",
        "",
        "Este projeto é acompanhado pelo Spock Studio, que guarda fora do repositório o contexto dele: perfil, decisões, gestão, Harness e conexões (o cérebro do projeto).",
        "",
        "- Esta regra (`.mdc`) vale na janela de agentes. O terminal não a carrega: use o bloco do Spock no `AGENTS.md` e o MCP `spock`.",
        "- O hook de sessão pode chegar depois do primeiro prompt: não espere por ele. Se o contexto não estiver claro, chame `spock_context_bootstrap` do servidor MCP `spock`.",
        "- O Cursor não avisa a cada prompt quando o contexto muda no Spock: numa sessão longa, chame `spock_context_bootstrap` de novo antes de planejar uma mudança.",
        "- Para o estado do Harness, buscas no conhecimento e impacto entre módulos: `spock_boot`, `spock_search_project`, `spock_impact` e `spock_project_briefing`.",
        "- A busca casa palavras e não traduz: se `spock_project_briefing` ou `spock_search_project` disserem em que idioma está o código do projeto, pergunte nesse idioma, com os termos dos arquivos.",
        "",
        "Ferramentas do servidor MCP `spock`, para chamar sem esperar que mandem:",
        McpToolGuide.CoreBullets(),
        "",
        "- As demais (projetos, referências, infraestrutura, desenho, plano e avaliação) estão descritas nas instruções do servidor MCP `spock`: chame quando a tarefa ou o aplicativo pedir.",
        "- " + DecisionRecords.Guidance,
        "- O Spock só lê. As escritas são `spock_knowledge_propose` (só deixa um candidato) e o registro de progresso de um passo seu na tarefa do ciclo (declarado por você). Este arquivo é do Spock e muda por plano aprovado no aplicativo.",
        "");

    private const string CodexMcpTable = "mcp_servers.spock";
    private const string CodexMcpServer = "[mcp_servers.spock]\ncommand = \"spock\"\nargs = [\"mcp\", \"--project-dir\", \".\"]";

    private const string ClaudeBlockId = "spock.bootstrap";
    private const string McpServerKey = "mcpServers.spock";
    private const string McpServer = """{"type":"stdio","command":"spock","args":["mcp","--project-dir","."]}""";

    // Os bullets de ferramentas saem do McpToolGuide, a mesma fonte do texto do servidor MCP; o restante é a moldura que só o bloco tem.
    private static readonly string ClaudeBlock = string.Join("\n",
        "## Spock Studio",
        "",
        "Este projeto é acompanhado pelo Spock Studio, que guarda fora do repositório o contexto dele: perfil, decisões, gestão e conexões.",
        "",
        "- No começo da sessão, o contexto de abertura chega pelo hook `spock context session`. Se não chegou, chame `spock_context_bootstrap` (abaixo), do servidor MCP `spock`.",
        "- A busca casa palavras e não traduz: se `spock_project_briefing` ou `spock_search_project` disserem em que idioma está o código do projeto, pergunte nesse idioma, com os termos dos arquivos.",
        "",
        "Ferramentas do servidor MCP `spock`, para chamar sem esperar que mandem:",
        McpToolGuide.CoreBullets(),
        "",
        "- As demais (projetos, referências, infraestrutura, desenho, plano e avaliação) estão descritas nas instruções do servidor MCP `spock`: chame quando a tarefa ou o aplicativo pedir.",
        "- " + DecisionRecords.Guidance,
        "- O Spock só lê. As escritas são `spock_knowledge_propose` (só deixa um candidato) e o registro de progresso de um passo seu na tarefa do ciclo (declarado por você). As regras e os arquivos que ele gerencia mudam por plano aprovado no aplicativo; o que está fora deste bloco é da equipe.");
}
