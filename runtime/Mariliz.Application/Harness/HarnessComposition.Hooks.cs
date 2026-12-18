using Mariliz.Core.Plan;

namespace Mariliz.Application.Harness;

// Os hooks da IDE: política, sessão, prompt e fim de turno.
internal sealed partial class HarnessComposition
{
    // .claude/settings.json guarda os dois hooks: um arquivo desejado só, mesclado na ordem política, sessão. O resto do
    // arquivo é da pessoa.
    private void AddHooks(ComponentSelector components)
    {
        var current = files.ReadText(Catalog.PathSettings);
        var text = current;
        string? owner = null;
        var reasons = new List<string>();

        if (components.Wants(Catalog.HookPolicy, true, "Controle determinístico antes de escritas e comandos: bloqueia o que a política proíbe.", []))
        {
            var python = report.Tools.PythonCommand;
            var (merged, error) = python is null ? (null, null) : SettingsMerger.Merge(text, _naming);
            if (python is null)
                BlockPolicyHook("Python 3 não foi encontrado; o hook depende dele.", "O hook de política não foi planejado: Python 3 não está disponível.");
            else if (merged is null)
                BlockPolicyHook(error ?? "settings.json não pôde ser mesclado.", error ?? "settings.json não pôde ser mesclado.");
            else
            {
                text = merged;
                owner = Catalog.HookPolicy;
                reasons.Add("Registra o hook e nega a leitura de arquivos .env; o restante do arquivo é preservado.");
                _desired.Add(RuleContent.Asset(_naming, _naming.HookScript, ComponentKind.Hook, Catalog.HookPolicy, Catalog.Asset(Catalog.HookPolicy),
                    "Script do hook: determinístico, somente leitura, sem rede."));
                _risks.Add("O hook de política procura um Python 3 (python3, python ou py -3) a cada chamada, igual em qualquer máquina do time; onde nenhum responde, ele bloqueia a ação e explica o motivo em vez de deixar a política sem rodar.");
            }
        }
        // settings.json é mesclado, nunca apagado: dispensar o hook tira só o registro dele.
        else if (SettingsMerger.Release(text) is { } released)
        {
            text = released;
            reasons.Add("O hook foi dispensado: sai só o registro dele; o restante do arquivo e as regras que negam a leitura de .env ficam.");
        }

        MergeLauncherHooks(components, Catalog.PathSettings, Catalog.HookSession, Catalog.HookPrompt, ref text, ref owner, reasons);
        MergeStopHook(components, Catalog.PathSettings, Catalog.HookStop, ref text, ref owner, reasons);

        if (owner is not null)
            _desired.Add(new(Catalog.PathSettings, ComponentKind.Hook, owner, DecisionOrigins.Baseline, string.Join(" ", reasons), text!, "merge"));
        else if (text is not null && text != current)
            _desired.Add(new(Catalog.PathSettings, ComponentKind.Hook, Catalog.HookPolicy, DecisionOrigins.Declared, string.Join(" ", reasons), text, "release"));
    }

    // Os hooks que chamam o lançador, no arquivo de hooks da IDE. Sem o lançador nesta máquina o hook não é tirado: o arquivo é
    // da equipe, e quem tem o Spock instalado continua usando. Só a dispensa pedida tira o registro.
    private void MergeLauncherHooks(ComponentSelector components, string path, string sessionId, string promptId, ref string? text, ref string? owner, List<string> reasons)
    {
        var launcher = report.Tools.Spock is not null;
        if (components.Wants(sessionId, launcher,
                "Entrega à IDE, no começo de cada sessão, o contexto de abertura do projeto (spock context session).", [], LauncherMissing))
        {
            var (merged, error) = SettingsMerger.MergeSession(text, path);
            if (merged is null)
                BlockComponent(sessionId, LimitationCodes.HookBlocked, error ?? $"{path} não pôde ser mesclado.");
            else
            {
                if (merged != text) reasons.Add("Registra o hook de início de sessão (spock context session).");
                text = merged;
                owner ??= sessionId;
            }
        }
        else if (components.Releasing(sessionId) && SettingsMerger.ReleaseSession(text) is { } released)
        {
            text = released;
            reasons.Add("O hook de sessão foi dispensado: sai só o registro dele.");
        }

        if (components.Wants(promptId, launcher,
                "A cada prompt, avisa a IDE só quando o contexto mudou, uma fonte ficou velha ou o assunto pede uma ferramenta do Spock (spock context prompt).", [], LauncherMissing))
        {
            var (merged, error) = SettingsMerger.MergePrompt(text, path);
            if (merged is null)
                BlockComponent(promptId, LimitationCodes.HookBlocked, error ?? $"{path} não pôde ser mesclado.");
            else
            {
                if (merged != text) reasons.Add("Registra o hook por prompt (spock context prompt).");
                text = merged;
                owner ??= promptId;
            }
        }
        else if (components.Releasing(promptId) && SettingsMerger.ReleasePrompt(text) is { } releasedPrompt)
        {
            text = releasedPrompt;
            reasons.Add("O hook por prompt foi dispensado: sai só o registro dele.");
        }
    }

    // Fim de turno no Claude Code (.claude/settings.json) e no Codex (.codex/hooks.json); mesmo comando e formato.
    private void MergeStopHook(ComponentSelector components, string path, string stopId, ref string? text, ref string? owner, List<string> reasons)
    {
        var launcher = report.Tools.Spock is not null;
        if (components.Wants(stopId, launcher,
                "Ao fim de cada turno, lembra a revisão das alterações antes de o trabalho ser dado como pronto; sem alteração, não diz nada (spock context stop).", [], LauncherMissing))
        {
            var (merged, error) = SettingsMerger.MergeStop(text, path);
            if (merged is null)
                BlockComponent(stopId, LimitationCodes.HookBlocked, error ?? $"{path} não pôde ser mesclado.");
            else
            {
                if (merged != text) reasons.Add("Registra o hook de fim de turno (spock context stop).");
                text = merged;
                owner ??= stopId;
            }
        }
        else if (components.Releasing(stopId) && SettingsMerger.ReleaseStop(text) is { } released)
        {
            text = released;
            reasons.Add("O hook de fim de turno foi dispensado: sai só o registro dele.");
        }
    }

    private const string LauncherMissing =
        "O comando spock não foi encontrado nesta máquina. Instale ou atualize o Spock Studio para os arquivos do projeto chamarem o Spock pelo comando.";
}
