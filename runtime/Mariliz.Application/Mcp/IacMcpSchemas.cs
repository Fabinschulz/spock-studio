using System.Text.Json.Nodes;
using static Mariliz.Application.Mcp.McpSchema;

namespace Mariliz.Application.Mcp;

// Os JSONs das ferramentas iac_*. Seguem contracts/schemas/mcp/<ferramenta>.output.schema.json; um teste confere.
// "folder" é a pasta da raiz de infraestrutura a partir da raiz do projeto; vazio é a própria raiz do projeto.
internal static class IacMcpSchemas
{
    private static JsonObject Header(JsonObject own)
    {
        var properties = new JsonObject
        {
            ["projectId"] = Text("Id da cópia de trabalho (p-)."),
            ["name"] = Text("Nome de exibição do projeto.")
        };
        foreach (var (key, value) in own) properties[key] = value?.DeepClone();
        return properties;
    }

    public static JsonObject Status() => Root(Header(new JsonObject
    {
        ["state"] = Text("Estado da ferramenta nesta máquina: Ready, ExternalAvailable, Missing, Declined, Incompatible ou UnsupportedPlatform."),
        ["message"] = Text("O estado em uma frase."),
        ["tool"] = Object("A ferramenta que o projeto usa; nulo quando nenhuma está disponível.", new JsonObject
        {
            ["engine"] = Text("OpenTofu ou Terraform."), ["version"] = Text("Versão."),
            ["pinned"] = Flag("A versão está fixada no projeto; falso é a automática."),
            ["managedBySpock"] = Flag("Instalada pelo Spock; falso é instalada fora dele.")
        }, nullable: true),
        ["problem"] = NullableText("O que impede o projeto de usar a ferramenta."),
        ["requirements"] = List(Object("Um required_version de um arquivo .tf.", new JsonObject
        {
            ["file"] = Text("Arquivo."), ["constraint"] = Text("A restrição, como escrita."), ["valid"] = Flag("O Spock a reconhece.")
        }), "Vazio quando nenhum arquivo declara required_version."),
        ["minimums"] = List(Object("O mínimo do Spock para uma ferramenta.", new JsonObject
        {
            ["name"] = Text("Ferramenta."), ["minimumVersion"] = Text("Versão mínima.")
        }), "Os mínimos do Spock.")
    }));

    public static JsonObject Validate() => Root(Header(new JsonObject
    {
        ["engine"] = Text("OpenTofu ou Terraform."),
        ["version"] = Text("Versão usada."),
        ["root"] = Text("Raiz de infraestrutura validada; vazio é a raiz do projeto."),
        ["succeeded"] = Flag("Tudo válido e formatado."),
        ["folders"] = List(Object("Uma pasta com .tf.", new JsonObject
        {
            ["folder"] = Text("Pasta."), ["valid"] = Flag("A validação passou."), ["formatted"] = Flag("Está no formato do fmt."),
            ["error"] = NullableText("Falha ao rodar a validação nesta pasta."),
            ["diagnostics"] = List(Object("Um diagnóstico.", new JsonObject
            {
                ["severity"] = Text("error ou warning."), ["summary"] = Text("O que o validate disse."),
                ["file"] = NullableText("Arquivo."), ["line"] = NullableCount("Linha.")
            }), "Até 20 por pasta."),
            ["diagnosticsOmitted"] = Count("Diagnósticos a mais que ficaram de fora.")
        }), "Uma entrada por pasta com .tf."),
        ["error"] = NullableText("Falha geral da operação.")
    }));

    public static JsonObject PlanSummary() => Root(Header(new JsonObject
    {
        ["found"] = Flag("Há um plano gerado no Spock (ou o pedido em 'operation')."),
        ["plan"] = Object("O plano; nulo quando não há.", new JsonObject
        {
            ["id"] = Text("Id da operação."), ["engine"] = Text("OpenTofu ou Terraform."), ["version"] = Text("Versão."),
            ["folder"] = Text("Pasta do plano; vazio é a raiz do projeto."), ["workspace"] = NullableText("Ambiente (workspace)."),
            ["finishedAt"] = Text("Quando foi gerado (ISO 8601)."),
            ["status"] = Enum("Se o plano foi gerado.", "succeeded", "failed"),
            ["error"] = NullableText("Por que falhou."),
            ["summary"] = Object("O que o plano muda; nulo quando falhou.", new JsonObject
            {
                ["create"] = Count("Recursos a criar."), ["update"] = Count("A alterar."), ["replace"] = Count("A substituir."),
                ["delete"] = Count("A destruir."), ["read"] = Count("A ler."),
                ["changes"] = List(Object("Uma mudança.", new JsonObject
                {
                    ["action"] = Text("create, update, replace, delete ou read."), ["address"] = Text("Endereço do recurso.")
                }), "Até 60; nunca valores de atributo."),
                ["changesOmitted"] = Count("Mudanças a mais que ficaram de fora.")
            }, nullable: true),
            ["findings"] = List(Object("Um achado de segurança.", new JsonObject
            {
                ["severity"] = Enum("danger é grave.", "warning", "danger"), ["rule"] = Text("Regra."),
                ["address"] = Text("Recurso."), ["message"] = Text("O achado.")
            }), "Achados do plano."),
            ["billables"] = List(Object("Recurso de custo fixo que o plano muda.", new JsonObject
            {
                ["action"] = Text("O que o plano faz com ele."), ["address"] = Text("Endereço."), ["detail"] = Text("Tipo, classe e tamanho.")
            }), "Até 60; sem valores em dólar."),
            ["applied"] = Flag("O plano já foi aplicado."),
            ["appliedBy"] = NullableText("Quem aplicou."),
            ["applyBlocker"] = NullableText("Por que o Spock não aplica este plano.")
        }, nullable: true)
    }));

    public static JsonObject History() => Root(Header(new JsonObject
    {
        ["operations"] = List(Object("Uma operação de infraestrutura.", new JsonObject
        {
            ["id"] = Text("Id."),
            ["kind"] = Enum("validate, plan, apply ou drift.", "validate", "plan", "apply", "drift"),
            ["finishedAt"] = Text("Quando terminou (ISO 8601)."), ["engine"] = Text("OpenTofu ou Terraform."), ["version"] = Text("Versão."),
            ["workspace"] = NullableText("Ambiente (workspace)."),
            ["status"] = Enum("Resultado.", "succeeded", "failed"),
            ["verified"] = new JsonObject
            {
                ["type"] = new JsonArray("boolean", "null"),
                ["description"] = "Só em aplicação: o plano seguinte confirmou a mudança sem pendências."
            },
            ["appliedBy"] = NullableText("Quem aplicou, em aplicações."), ["requestedBy"] = Text("Quem pediu.")
        }), "Da mais recente para a mais antiga, até 20."),
        ["omitted"] = Count("Operações a mais que ficaram de fora.")
    }));

    public static JsonObject Drift() => Root(Header(new JsonObject
    {
        ["found"] = Flag("A pessoa já rodou uma verificação de drift."),
        ["verifiedAt"] = NullableText("Quando a verificação terminou (ISO 8601)."),
        ["folder"] = NullableText("Pasta verificada; vazio é a raiz do projeto."),
        ["workspace"] = NullableText("Ambiente (workspace)."),
        ["status"] = new JsonObject { ["type"] = new JsonArray("string", "null"), ["enum"] = new JsonArray("succeeded", "failed", null), ["description"] = "Resultado; nulo sem verificação." },
        ["error"] = NullableText("Por que a verificação falhou."),
        ["scheduled"] = Flag("Feita pelo agendamento, não pela pessoa."),
        ["drifted"] = List(Object("Recurso mudado fora da ferramenta.", new JsonObject
        {
            ["address"] = Text("Endereço."), ["change"] = Enum("changed (alterado) ou deleted (apagado).", "changed", "deleted"),
            ["attributes"] = Strings("Nomes dos atributos que mudaram; nunca valores.")
        }), "Até 60."),
        ["driftedOmitted"] = Count("Itens a mais que ficaram de fora."),
        ["unmanaged"] = List(Object("Recurso na conta que o state não conhece.", new JsonObject
        {
            ["type"] = Text("Tipo."), ["id"] = Text("Identificador."), ["name"] = NullableText("Nome.")
        }), "Até 60."),
        ["unmanagedNotes"] = Strings("Observações da comparação com a conta.")
    }));

    public static JsonObject State() => Root(Header(new JsonObject
    {
        ["roots"] = List(Object("Uma raiz de infraestrutura.", new JsonObject
        {
            ["folder"] = Text("Pasta; vazio é a raiz do projeto."), ["backend"] = Text("Tipo de backend (s3, azurerm, gcs, local…)."),
            ["mode"] = Enum("remote, local-absolute (fora do projeto) ou local-in-project.", "remote", "local-absolute", "local-in-project"),
            ["locking"] = Flag("Tem trava."), ["encrypted"] = Flag("Tem criptografia."),
            ["risks"] = List(Object("Um risco.", new JsonObject
            {
                ["level"] = Enum("Gravidade.", "info", "warning", "danger"), ["message"] = Text("O risco.")
            }), "Riscos do state desta raiz.")
        }), "Vazio quando o projeto não tem raiz de infraestrutura (pasta com provider ou backend)."),
        ["recommendation"] = Object("O backend recomendado; nulo quando não há.", new JsonObject
        {
            ["provider"] = Text("Nuvem."), ["backend"] = Text("Backend."), ["reason"] = Text("Por quê.")
        }, nullable: true)
    }));

    public static JsonObject Blueprint() => Root(new JsonObject
    {
        ["project"] = Text("O nome do projeto do desenho."),
        ["valid"] = Flag("O desenho passa em todas as verificações."),
        ["checks"] = Object("Quantas verificações passaram.", new JsonObject
        {
            ["passed"] = Count("Passaram."), ["total"] = Count("Feitas.")
        }),
        ["failures"] = List(Object("Uma verificação que falhou.", new JsonObject
        {
            ["id"] = Text("Id da verificação."), ["description"] = Text("O que foi conferido."), ["detail"] = NullableText("O motivo."),
            ["fact"] = Flag("É um fato da conta (a pessoa ou a conexão cloud informa; não invente), não um ajuste do desenho.")
        }), "Vazio quando o desenho passa."),
        ["files"] = new JsonObject
        {
            ["type"] = new JsonArray("array", "null"), ["items"] = new JsonObject { ["type"] = "string" },
            ["description"] = "Arquivos que a geração escreveria em infra/; nulo quando o desenho não passa."
        },
        ["costs"] = new JsonObject
        {
            ["type"] = new JsonArray("array", "null"),
            ["items"] = Object("O que seria cobrado.", new JsonObject { ["resource"] = Text("Recurso."), ["billing"] = Text("Como é cobrado; sem valores.") }),
            ["description"] = "O que seria cobrado; nulo quando o desenho não passa."
        }
    });

    public static JsonObject Prepare() => Root(Header(new JsonObject
    {
        ["provider"] = Text("A nuvem do desenho."),
        ["suggestedProjectName"] = Text("Nome sugerido para o campo project do desenho."),
        ["proposalPath"] = Text("Caminho completo do arquivo onde gravar a proposta."),
        ["existing"] = Object("A proposta que já está gravada; nulo quando não há.", new JsonObject
        {
            ["valid"] = Flag("Passa em todas as verificações."), ["checksPassed"] = Count("Passam."), ["checksTotal"] = Count("Feitas.")
        }, nullable: true),
        ["guide"] = Text("As regras e o formato do desenho, e os passos, em texto.")
    }));
}
