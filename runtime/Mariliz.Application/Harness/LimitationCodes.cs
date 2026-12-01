namespace Mariliz.Application.Harness;

public static class LimitationCodes
{
    public const string EnvironmentNotSelected = "ENVIRONMENT_NOT_SELECTED";
    public const string EnvironmentNotSupported = "ENVIRONMENT_NOT_SUPPORTED";
    public const string InvalidDeclaredConfig = "INVALID_DECLARED_CONFIG";
    public const string DeclarationNotEditable = "DECLARATION_NOT_EDITABLE";
    public const string ProposalInvalid = "PROPOSAL_INVALID";
    public const string ProposalIgnored = "PROPOSAL_IGNORED";
    public const string NoRuleProfile = "NO_RULE_PROFILE";
    public const string HookBlocked = "HOOK_BLOCKED";
    public const string LauncherMissing = "LAUNCHER_MISSING";
    public const string IdeRegionBlocked = "IDE_REGION_BLOCKED";
    public const string SpecificationBlocked = "SPECIFICATION_BLOCKED";
    public const string SpecificationNeedsReinstall = "SPECIFICATION_NEEDS_REINSTALL";
    public const string SpecificationUntested = "SPECIFICATION_UNTESTED_VERSION";
    public const string SpecificationOutdated = "SPECIFICATION_OUTDATED";
    public const string HarnessEngineerNotInvoked = "HARNESS_ENGINEER_NOT_INVOKED";
    // C3: ambiente sem o Claude Code recebe só a ligação com a IDE e a skill do contrato.
    public const string EnvironmentPartial = "ENVIRONMENT_PARTIAL";
    // C3: o Cursor não tem hook por prompt que injete contexto.
    public const string PromptHookUnavailable = "PROMPT_HOOK_UNAVAILABLE";
    // C3: o Claude Code não sai da lista de um projeto já configurado pelo plano.
    public const string EnvironmentRemovalUnsupported = "ENVIRONMENT_REMOVAL_UNSUPPORTED";
    // O comando do DBHub no .mcp.json é do sistema da máquina que planejou (cmd /c no Windows).
    public const string DatabaseCommandPlatform = "DATABASE_COMMAND_PLATFORM";
}
