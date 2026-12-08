using System.Text.Json.Nodes;
using static Mariliz.Application.Mcp.McpSchema;

namespace Mariliz.Application.Mcp;

// Os JSONs das ferramentas do modo Sessão (avaliação de arquitetura, plano de modernização, da ideia ao projeto, criação do projeto)
// e do tema visual. Seguem contracts/schemas/mcp/<ferramenta>.output.schema.json; um teste confere.
// As ferramentas *_prepare entregam um guia longo em texto livre: o JSON dá os fatos que cabem em campos (stacks, ids, caminhos,
// estado do que já existe) e leva o guia inteiro em "guide", sem fingir uma estrutura que ele não tem.
internal static class SessionToolSchemas
{
    private static JsonObject ProjectHeader(JsonObject own)
    {
        var properties = new JsonObject
        {
            ["projectId"] = Text("Id da cópia de trabalho (p-)."),
            ["name"] = Text("Nome de exibição do projeto.")
        };
        foreach (var (key, value) in own) properties[key] = value?.DeepClone();
        return properties;
    }

    private static JsonObject CheckCount(string description) => Object(description, new JsonObject
    {
        ["passed"] = Count("Verificações que passaram."), ["total"] = Count("Verificações feitas.")
    }, nullable: true);

    private static JsonObject FailedChecks() => List(Object("Uma verificação que falhou.", new JsonObject
    {
        ["scope"] = NullableText("A parte a que pertence (etapa ou parte do projeto), quando há."),
        ["description"] = Text("O que foi conferido."),
        ["detail"] = NullableText("O motivo.")
    }), "O que falha; vazio quando tudo passa.");

    private static JsonObject Existing(string description) => Object(description, new JsonObject
    {
        ["valid"] = Flag("Passa em todas as verificações."),
        ["checksPassed"] = Count("Verificações que passam."),
        ["checksTotal"] = Count("Verificações feitas.")
    }, nullable: true);

    private static JsonObject Decisions() => List(Object("A decisão da pessoa sobre um passo.", new JsonObject
    {
        ["stepId"] = Text("Id do passo no plano."),
        ["status"] = Enum("pending (aguarda a pessoa), approved, rejected ou changed (mudou depois da decisão; precisa de nova aprovação).",
            "pending", "approved", "rejected", "changed")
    }), "As decisões da pessoa por passo; vazio sem plano ou sem passos.");

    public static JsonObject ArchitectureAssessmentPrepare() => Root(ProjectHeader(new JsonObject
    {
        ["stacks"] = Strings("Stacks reconhecidas no projeto."),
        ["findings"] = Count("Achados da análise determinística."),
        ["analysis"] = Text("A análise do Spock em Markdown (camadas, dependências, violações, tamanho e testes); vazia quando não há projeto .NET nem frontend reconhecido."),
        ["references"] = List(Object("Uma referência da pasta Organização.", new JsonObject
        {
            ["id"] = Text("REF-…"), ["title"] = Text("O padrão em uma linha."), ["section"] = Text("Seção do catálogo.")
        }), "As referências das stacks do projeto, até 60."),
        ["referencesOmitted"] = Count("Referências a mais que não entraram na lista; filtre com spock_architecture_reference."),
        ["assessmentPath"] = Text("Caminho completo do arquivo onde gravar a avaliação."),
        ["existing"] = Existing("A avaliação que já está gravada; nulo quando não há."),
        ["guide"] = Text("Como avaliar e o formato do arquivo, em texto.")
    }));

    public static JsonObject ArchitectureAssessmentCheck() => Root(ProjectHeader(new JsonObject
    {
        ["found"] = Flag("Há uma avaliação gravada."),
        ["path"] = Text("Caminho completo do arquivo da avaliação."),
        ["valid"] = Flag("A avaliação passa em todas as verificações; falso quando não existe."),
        ["summary"] = NullableText("O resumo que o agente escreveu."),
        ["checks"] = CheckCount("Quantas verificações passaram; nulo quando não há avaliação."),
        ["failedChecks"] = FailedChecks(),
        ["divergences"] = Object("As divergências por classificação; nulo quando a avaliação não tem resumo.", new JsonObject
        {
            ["risk"] = Count("Risco."), ["cost"] = Count("Custo."), ["style"] = Count("Estilo."), ["total"] = Count("Todas.")
        }, nullable: true),
        ["conventions"] = NullableCount("Convenções do projeto que a avaliação registra.")
    }));

    public static JsonObject AssessmentPlanPrepare() => Root(ProjectHeader(new JsonObject
    {
        ["planPath"] = Text("Caminho completo do arquivo onde gravar o plano de testes."),
        ["stepKinds"] = Strings("Os passos que o plano aceita: os que agem e as expectativas."),
        ["locatorKinds"] = Strings("Como um passo localiza um elemento: role, label ou testid."),
        ["roles"] = Strings("As roles aceitas no localizador por role."),
        ["keys"] = Strings("As teclas aceitas no passo press."),
        ["existing"] = Object("O plano que já está gravado; nulo quando não há.", new JsonObject
        {
            ["valid"] = Flag("Passa na conferência."), ["scenarios"] = Count("Cenários do plano; zero quando o arquivo não é aceito."),
            ["problems"] = Count("Problemas que a conferência achou.")
        }, nullable: true),
        ["guide"] = Text("As regras, o formato e um exemplo do plano, em texto.")
    }));

    public static JsonObject AssessmentPlanCheck() => Root(ProjectHeader(new JsonObject
    {
        ["found"] = Flag("Há um plano gravado."),
        ["path"] = Text("Caminho completo do arquivo do plano."),
        ["valid"] = Flag("O plano passa na conferência; falso quando não existe."),
        ["scenarios"] = NullableCount("Cenários do plano; nulo quando o arquivo não é aceito ou não existe."),
        ["steps"] = NullableCount("Passos de todos os cenários; nulo quando o arquivo não é aceito ou não existe."),
        ["writes"] = NullableCount("Escritas declaradas em todos os cenários; nulo quando o arquivo não é aceito ou não existe."),
        ["problems"] = List(Object("Um problema do plano.", new JsonObject
        {
            ["code"] = Text("Código do problema."), ["where"] = Text("O caminho do campo, como scenarios[0].steps[1]."), ["message"] = Text("O que está errado e como corrigir.")
        }), "Tudo o que a conferência achou, até 50; vazio quando o plano passa.")
    }));

    public static JsonObject ModernizationPlanPrepare() => Root(ProjectHeader(new JsonObject
    {
        ["ready"] = Flag("Há de onde partir: uma avaliação de arquitetura válida ou uma versão atrás da recomendada. Falso: nada mais vem além do motivo em guide."),
        ["assessment"] = Enum("A avaliação de arquitetura de que o plano parte: valid, invalid (não passa nas verificações) ou missing.", "valid", "invalid", "missing"),
        ["summary"] = NullableText("O resumo da avaliação de arquitetura."),
        ["divergences"] = List(Object("Uma divergência da avaliação.", new JsonObject
        {
            ["id"] = Text("D1, D2…: como o plano a cita."),
            ["classification"] = Enum("risk, cost ou style.", "risk", "cost", "style"),
            ["title"] = Text("Título."), ["description"] = Text("O que diverge."),
            ["files"] = Strings("Arquivos."), ["recommendation"] = Text("O que a avaliação recomenda.")
        }), "Vazio sem avaliação válida."),
        ["conventions"] = Strings("Convenções do projeto que o plano preserva."),
        ["versions"] = List(Object("Uma tecnologia numa linha mais antiga que a recomendada.", new JsonObject
        {
            ["id"] = Text("V1, V2…: como o passo de atualização a cita."),
            ["root"] = Text("Pasta ('raiz' para a do projeto)."),
            ["name"] = Text("Tecnologia."), ["version"] = NullableText("Versão encontrada."), ["cycle"] = Text("Linha atual."),
            ["status"] = Text("Estado do suporte."), ["statusLabel"] = Text("O mesmo, em texto."),
            ["eol"] = NullableText("Fim do suporte."), ["target"] = Text("A linha recomendada."),
            ["hops"] = List(Object("Um salto do caminho.", new JsonObject
            {
                ["from"] = Text("Linha de partida."), ["to"] = Text("Linha de chegada."),
                ["guide"] = NullableText("A página oficial das mudanças incompatíveis; nula quando o Spock não conhece uma.")
            }), "O caminho de LTS em LTS até o alvo.")
        }), "Vazio quando nada está atrás."),
        ["planPath"] = Text("Caminho completo do arquivo onde gravar o plano."),
        ["existingPlan"] = Object("O plano que já está gravado; nulo quando não há.", new JsonObject
        {
            ["valid"] = Flag("Passa em todas as verificações."), ["steps"] = Count("Passos.")
        }, nullable: true),
        ["decisions"] = Decisions(),
        ["guide"] = Text("Como planejar e o formato do arquivo, em texto; quando ready é falso, o motivo e o que fazer antes.")
    }));

    public static JsonObject ModernizationPlanCheck() => Root(ProjectHeader(new JsonObject
    {
        ["found"] = Flag("Há um plano gravado."),
        ["path"] = Text("Caminho completo do arquivo do plano."),
        ["valid"] = Flag("O plano passa em todas as verificações; falso quando não existe."),
        ["checks"] = CheckCount("Quantas verificações passaram; nulo quando não há plano."),
        ["failedChecks"] = FailedChecks(),
        ["steps"] = Count("Passos do plano."),
        ["decisions"] = Decisions(),
        ["approvedSteps"] = Strings("Os passos que a pessoa aprovou, em ordem: só estes podem ser executados. Vazio se o plano é inválido ou nenhum foi aprovado.")
    }));

    public static JsonObject ProjectDesignPrepare() => Root(ProjectHeader(new JsonObject
    {
        ["path"] = Text("Caminho completo do arquivo onde gravar a especificação, a arquitetura e o backlog."),
        ["existing"] = Existing("O arquivo que já está gravado; nulo quando não há."),
        ["guide"] = Text("O formato de cada etapa e os critérios de escolha de stack, em texto.")
    }));

    public static JsonObject ProjectDesignCheck() => Root(ProjectHeader(new JsonObject
    {
        ["found"] = Flag("Há um arquivo gravado."),
        ["path"] = Text("Caminho completo do arquivo."),
        ["valid"] = Flag("Passa em todas as verificações das três etapas; falso quando não existe."),
        ["checks"] = CheckCount("Quantas verificações passaram; nulo quando não há arquivo."),
        ["failedChecks"] = FailedChecks(),
        ["saved"] = new JsonObject
        {
            ["type"] = new JsonArray("boolean", "null"),
            ["description"] = "A pessoa já gravou os documentos em .spock/arquitetura com exatamente este conteúdo; nulo quando o arquivo não é válido."
        }
    }));

    public static JsonObject ProjectScaffoldPrepare() => Root(ProjectHeader(new JsonObject
    {
        ["supported"] = Flag("O Spock sabe criar este projeto. Falso: problems diz por quê e nada mais vem."),
        ["problems"] = Strings("O que impede de criar o projeto."),
        ["notes"] = Strings("Observações do plano."),
        ["projectName"] = NullableText("Nome do projeto a criar."),
        ["technologies"] = List(Object("Uma tecnologia com a versão que a política escolheu.", new JsonObject
        {
            ["id"] = Text("Id do catálogo."), ["name"] = Text("Nome."), ["cycle"] = Text("Linha."), ["version"] = Text("Versão exata."),
            ["channel"] = Text("Canal (LTS, STS…)."), ["eol"] = NullableText("Fim do suporte."), ["reason"] = Text("Por que esta versão.")
        }), "Vazio quando o projeto não é suportado."),
        ["steps"] = List(Object("Um passo, em ordem.", new JsonObject
        {
            ["id"] = Text("Id do passo."), ["part"] = Text("backend ou frontend."), ["title"] = Text("O que faz."),
            ["directory"] = Text("Pasta onde roda; '.' é a raiz."), ["command"] = NullableText("O comando oficial, quando o passo é um comando."),
            ["file"] = NullableText("O arquivo que o passo grava, quando é um arquivo (o conteúdo exato está em guide).")
        }), "Vazio quando o projeto não é suportado."),
        ["verification"] = List(Object("Um comando de verificação.", new JsonObject
        {
            ["directory"] = Text("Pasta onde roda."), ["command"] = Text("O comando.")
        }), "Build e testes de cada parte, depois dos passos."),
        ["recordPath"] = NullableText("Onde gravar o registro spock-versions.json."),
        ["existing"] = CheckCount("Quantas verificações do esqueleto já passam; nulo quando nada foi criado ainda."),
        ["guide"] = Text("O plano em texto, com o conteúdo exato dos arquivos; quando supported é falso, os problemas.")
    }));

    public static JsonObject ProjectScaffoldCheck() => Root(ProjectHeader(new JsonObject
    {
        ["supported"] = Flag("O Spock sabe criar este projeto."),
        ["problems"] = Strings("O que impede de criar o projeto; vazio quando é suportado."),
        ["done"] = Flag("Os arquivos conferem com o plano."),
        ["checks"] = CheckCount("Quantas verificações passam; nulo quando o projeto não é suportado."),
        ["failedChecks"] = FailedChecks(),
        ["verification"] = List(Object("Um comando de verificação.", new JsonObject
        {
            ["directory"] = Text("Pasta onde roda."), ["command"] = Text("O comando.")
        }), "O que o agente roda depois de os arquivos conferirem; build e testes continuam com ele.")
    }));

    public static JsonObject DesignThemeRead() => Root(new JsonObject
    {
        ["projectId"] = Text("Id do projeto de referência (p-)."),
        ["name"] = Text("Nome de exibição do projeto de referência."),
        ["found"] = Flag("O projeto tem variáveis CSS de tema que o Spock reconhece."),
        ["source"] = NullableText("Arquivo de onde o tema saiu."),
        ["colorScheme"] = NullableText("Tema padrão (light, dark…), quando declarado."),
        ["brand"] = NullableText("Cor de marca."),
        ["radius"] = NullableText("Raio."),
        ["fonts"] = Strings("Fontes declaradas."),
        ["variants"] = Strings("Nomes das variantes de tema (por exemplo light)."),
        ["tokens"] = Object("Quantas variáveis foram lidas.", new JsonObject
        {
            ["base"] = Count("No tema padrão."), ["variants"] = Count("Nas variantes.")
        }),
        ["css"] = NullableText("O theme.css pronto para o projeto novo.")
    });
}
