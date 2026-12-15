namespace Mariliz.Application.Boot;

/// <summary>
/// Gate de produto: o Spock só atende o que é sobre o projeto (código, tarefas, qualidade, arquitetura, configuração).
/// Pedidos genéricos (clima, carros, bate-papo) ficam fora, mesmo que o léxico não case com nenhuma capacidade.
/// </summary>
public static class ProjectScope
{
    public const string OutOfScopeQuestion =
        "O Spock só trabalha no contexto do projeto aberto: código, tarefas, qualidade, arquitetura, configuração e melhorias. Esse pedido não parece ser sobre o projeto.";

    public const string OutOfScopeNextStep =
        "Pergunte sobre o projeto, liste tarefas, peça uma mudança ou abra Configurar.";

    // Sinais de trabalho de software / projeto (tokens já sem acento, minúsculos). Prefixo com * casa o começo da palavra.
    private static readonly string[] Signals =
    [
        "projet*", "codigo", "repositor*", "repo", "git", "github", "jira", "issue", "ticket", "tarefa*", "backlog",
        "sprint", "epic", "story", "bug", "defeito", "corrig*", "implement*", "refator*", "refactor*", "feature",
        "funcional*", "endpoint", "api", "integr*", "fornecedor*", "pagamento*", "arquitet*", "padro*", "dependenc*",
        "modulo", "pacote", "bibliotec*", "framework", "stack", "tecnolog*", "harness", "mcp", "skill*",
        "agente*", "modelo*", "prompt", "context*", "indice", "busca", "lexical", "qualidade", "revis*",
        "teste*", "eval*", "lint", "build", "deploy", "pipeline", "docker", "kubernet*",
        "pull", "commit", "branch", "merge", "release", "infra*", "terraform", "opentofu", "nuvem", "cloud",
        "aws", "azure", "gcp", "banco", "sql", "migrac*", "schema", "seguran*", "vulnerab*", "secret*", "credencial*",
        "configur*", "ambiente", "moderniz*", "legado", "scaffold", "esqueleto", "impacto", "viabilidad*",
        "risco*", "prazo", "entrega*", "marco*", "portfolio", "andament*", "decis*",
        "auditor*", "execuc*", "workflow", "fluxo", "composi*", "software", "sistema", "aplicativ*",
        "backend", "frontend", "fullstack", "monorepo", "worktree", "clone", "openapi", "swagger", "webhook"
    ];

    public static bool LooksRelated(IReadOnlyList<string> tokens)
    {
        if (tokens.Count == 0) return false;
        foreach (var signal in Signals)
        {
            if (IntentRecognizer.Matches(signal, tokens)) return true;
        }
        return false;
    }
}
