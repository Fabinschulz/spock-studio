using System.Text;
using Mariliz.Application.Ideas;

namespace Mariliz.Application.Scaffold;

// O roteiro que o agente da sessão segue para criar o esqueleto: o plano inteiro, com as versões e os motivos, e as regras
// que mantêm o que ele cria igual ao que a pessoa vê na tela.
internal static class ScaffoldGuide
{
    private const string HttpRule =
        "- No frontend, toda chamada HTTP passa por src/shared/api (a fachada `http`): nunca fetch nem axios direto em componente. Os dados\n" +
        "  vêm do TanStack Query (o QueryClientProvider já está no main.tsx) e o erro da API passa por parseApiError.\n";

    private static readonly string TestRule =
        "- Os testes do frontend rodam com `npm run test` (Vitest, jsdom e Testing Library, já nos passos). Mantenha os testes do plano e acrescente\n" +
        "  os da funcionalidade que vier depois, cada um no lugar da regra abaixo. Não apague teste para o build passar.\n" +
        "- " + Design.SourceLayoutRules.PortugueseLine + "\n" +
        "- Dado ausente na tela, no formatador e no teste é \"Sem dado\", nunca travessão nem meia-risca (nem sozinho, nem como separador).\n";

    private const string KitRule =
        "- A interface usa o @mariliz/ui-kit (decisão de design system do projeto): telas com Button, TextFormField, SelectFormField, EmptyState, LoadingState,\n" +
        "  ErrorState e os demais componentes do kit, nunca button, input, select, textarea ou table crus, e sem reescrever o que o kit já traz (o menu é o Menu dele).\n" +
        "  O tema que a pessoa escolheu fica só em src/shared/ui/theme.ts: nenhuma cor escrita fora dele. Toda tela nasce do modelo de página em src/shared/ui/page\n" +
        "  (PageContainer, PageHeader, ControlRow e Section), sem espaçamento próprio. O Provider já está no src/shared/ui/app-provider.tsx; formulários\n" +
        "  usam FormProvider com zodResolver; links e abas navegam por href. Toda tela que busca dados trata carregando, vazio e erro, e todo teste de tela\n" +
        "  inclui a verificação de acessibilidade (src/test/axe.ts). Não desligue o Provider nem troque a fonte. O \"Sem dado\" é o NO_DATA do modelo\n" +
        "  de página, e o src/shared/ui/theme.test.ts reprova os dois traços em src/.\n" +
        "- Lista, filtro, ações da linha, detalhe e confirmação já vêm prontos (src/shared/ui/list, ui/page/columns, ui/detail e ui/confirm): use-os, não escreva\n" +
        "  outros. Código devolvido pela API vira rótulo por codeLabel (src/shared/labels). No SelectField as opções vão na prop options: MenuItem filho é\n" +
        "  ignorado. Já na primeira tela pronta rode npm run check:visual, sem esperar o fim.\n";

    private static string AuthRule(FrontendAuth auth) => auth.Kind switch
    {
        FrontendAuthKind.Session =>
            "- A sessão é por cookie com renovação única: ajuste em src/shared/auth os caminhos de renovação e encerramento da sessão ao contrato do backend.\n",
        FrontendAuthKind.ApiKeyHeader =>
            $"- A API autentica por chave no cabeçalho {auth.Header}: o interceptor em src/shared/api a leva e a tela de acesso guarda a chave com `setApiKey`\n" +
            "  (src/shared/auth). Com o kit, a tela de acesso, o nome do produto no cabeçalho e o Sair já vêm prontos (features/access ou pages/access): não escreva\n" +
            "  outra. Se o acesso mudar, atualize os passos em access de scripts/visual-screens.mjs, ou a conferência visual não passa dele. Não crie renovação de\n" +
            "  sessão, refresh token nem cookie de sessão: o contrato não tem.\n",
        FrontendAuthKind.Undeclared =>
            "- O escopo não diz como o sistema existente autentica. Não crie renovação de sessão nem interceptor de 401: leia o contrato (securitySchemes do\n" +
            "  OpenAPI) ou pergunte à pessoa, e só então acrescente a camada de autenticação que ele pede.\n",
        _ => ""
    };

    public static string For(ScaffoldPlan plan, string root)
    {
        var text = new StringBuilder();
        text.Append($"Raiz do projeto: {root}\n\n");
        if (plan.Scope is { } scope)
        {
            text.Append("## Escopo (decidido pela pessoa em Da ideia ao projeto)\n\n");
            foreach (var line in ScopeText.Lines(scope)) text.Append($"- {line}\n");
            if (!scope.CreatesBackend) text.Append("- Não crie backend: ele já existe. O frontend só chama a API dele por src/shared/api.\n");
            if (!scope.CreatesFrontend) text.Append("- Não crie frontend: ele não faz parte do escopo.\n");
            text.Append('\n');
        }
        text.Append("## Versões (política do Spock, catálogo embutido)\n\n");
        foreach (var technology in plan.Technologies)
            text.Append($"- {technology.Name} {technology.Version} (linha {technology.Cycle}, {technology.Channel}{(technology.Eol is null ? "" : $", suporte até {technology.Eol}")}): {technology.Reason}\n");
        if (plan.Notes.Count > 0)
        {
            text.Append("\n## Notas\n\n");
            foreach (var note in plan.Notes) text.Append($"- {note}\n");
        }

        text.Append("\n## Passos, em ordem\n\n");
        foreach (var step in plan.Steps) Step(text, step);
        text.Append("\n## Verificação, depois dos passos\n\n");
        foreach (var step in plan.Verification) Step(text, step);

        text.Append($"""

            ## Regras

            - Rode cada comando na pasta indicada, a partir da raiz do projeto. Não troque versão, template nem nome.
            - Grave os arquivos com o conteúdo exato, sem acrescentar nada. O {plan.RecordPath} é do Spock: não edite.
            - Se um comando falhar ou pedir confirmação que não está aqui (por exemplo, instalar e iniciar o projeto agora), não
              improvise: recuse a pergunta ou pare e conte à pessoa o que aconteceu.
            - Se a pessoa indicou um projeto como referência visual, leia a identidade dele com {Mcp.DesignThemeTools.ReadTool} antes de criar a
              interface e use os tokens em vez de escolher cores e raios.
            {(plan.Frontend ? HttpRule + AuthRule(ScaffoldPlans.Auth(plan)) + TestRule + (plan.Steps.Any(step => step.Part == ScaffoldKit.Part) ? KitRule : "") + DirectoryRule(plan) : "")}- O comando docker compose build só roda se o Docker estiver instalado: sem ele, diga à pessoa que as imagens não foram
              construídas, em vez de contar que foram verificadas.
            - Este passo cria só o esqueleto. Não implemente funcionalidade: a especificação, a arquitetura e o backlog em
              .spock/arquitetura guiam o que vem depois, com a pessoa.
            - No fim, rode a verificação, confira com {Mcp.ProjectScaffoldTools.CheckTool} e conte à pessoa o resultado do build e dos testes.
            """);
        return text.ToString();
    }

    private static string DirectoryRule(ScaffoldPlan plan) => plan.FrontendDirectory == ScaffoldPlans.RootDirectory
        ? "- O frontend é o repositório: ele nasce na raiz do projeto, não crie a pasta frontend/. A pasta de passagem do create-vite é apagada pelo passo F1b.\n"
        : "";

    private static void Step(StringBuilder text, ScaffoldStep step)
    {
        text.Append($"{step.Id}. {step.Title} (pasta {step.Directory})\n");
        if (step.Command is not null) text.Append($"   {step.Command}\n");
        else text.Append($"   Grave {step.File} com exatamente:\n```\n{step.Content}```\n");
    }
}
