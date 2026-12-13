# Microsoft Agent Framework (.NET) — avaliação em 2026-12-12

Consulta só em páginas públicas: NuGet do perfil `MicrosoftAgentFramework`, a nota de lançamento `dotnet-1.29.0` e
Microsoft Learn (`learn.microsoft.com/en-us/agent-framework`). Nenhum pacote foi instalado neste repositório. O runtime
do Spock é `net10.0`.

O nome do produto é Microsoft Agent Framework. O pacote central é `Microsoft.Agents.AI`. Há também pacotes Python
(`agent-framework`) e um porte Go em preview público. Esta nota cobre o .NET.

## 1. Estável e pré-lançamento

Em **2026-12-07** saiu a linha **1.29.0**. O núcleo não está mais em pré-lançamento. Vários pacotes de hospedagem,
Foundry e protocolos continuam com sufixo de preview, rc ou alpha, publicados no mesmo dia.

O quickstart de Microsoft Learn ainda instala o provedor Foundry com `--prerelease`:

```text
dotnet add package Microsoft.Agents.AI.Foundry --prerelease
```

A nota `dotnet-1.29.0` (publicada em 2026-12-08) marca uma quebra: os assets `net8.0` e `net9.0` saem, entra `net11.0`.
Onde o pacote já tinha `net10.0`, `netstandard2.0` e `net472`, esses alvos permanecem. O Spock está em `net10.0`, então
o alvo do núcleo cabe. Quem ainda compila em `net8` ou `net9` não cabe nesta linha.

Licença declarada no NuGet para os pacotes lidos: MIT.

### Pacotes estáveis em 1.29.0 (2026-12-07)

| Pacote | O que a página do NuGet diz |
| --- | --- |
| `Microsoft.Agents.AI.Abstractions` | Interfaces |
| `Microsoft.Agents.AI` | Núcleo |
| `Microsoft.Agents.AI.OpenAI` | Provedor OpenAI |
| `Microsoft.Agents.AI.Anthropic` | Provedor Anthropic |
| `Microsoft.Agents.AI.Workflows` | Workflows em grafo |
| `Microsoft.Agents.AI.Workflows.Declarative` | Workflows declarativos |
| `Microsoft.Agents.AI.Workflows.Generators` | Geradores Roslyn das rotas dos executores |
| `Microsoft.Agents.AI.Harness` | `HarnessAgent` para tarefas longas |

### Ainda em pré-lançamento na mesma data

| Pacote | Versão vista |
| --- | --- |
| `Microsoft.Agents.AI.Foundry` | `1.29.0-preview.261207.1` |
| `Microsoft.Agents.AI.Foundry.Hosting` | `1.29.0-preview.261207.1` |
| `Microsoft.Agents.AI.Hosting` | `1.29.0-preview.261207.1` |
| `Microsoft.Agents.AI.Hosting.AspNetCore` | `1.29.0-preview.261207.1` |
| `Microsoft.Agents.AI.Hosting.AGUI.AspNetCore` | `1.29.0-preview.261207.1` |
| `Microsoft.Agents.AI.Hosting.A2A` | `1.29.0-preview.261207.1` |
| `Microsoft.Agents.AI.Hosting.A2A.AspNetCore` | `1.29.0-preview.261207.1` |
| `Microsoft.Agents.AI.Hosting.OpenAI` | `1.29.0-alpha.261207.1` |
| `Microsoft.Agents.AI.DevUI` | `1.29.0-preview.261207.1` |
| `Microsoft.Agents.AI.A2A` | `1.29.0-rc1` |

`Microsoft.Agents.AI.AzureAI` está marcado como obsoleto. A última versão no perfil é `1.0.0-rc5`, de 2026-03-31. A
página aponta o substituto para Foundry. `Microsoft.Agents.AI.GitHub.Copilot` aparece em **1.28.0** (2026-11-06), sem
1.29.0 no perfil lido.

O ritmo recente do núcleo é semanal (1.23.0 em 2026-09-29 até 1.29.0 em 2026-12-07). A 1.29.0 já trouxe quebra de alvo
de framework. Fixar versão, como o Spock faz com `ModelContextProtocol.Core` 2.4.0, seria obrigatório.

## 2. O que o framework publica

A visão geral junta quatro áreas: Agents, Harness Agent, Workflows e Integrations. O texto se apresenta como sucessor
de Semantic Kernel e AutoGen, com sessão, middleware, telemetria e workflows em grafo. O porte Go está em preview e não
tem agentes declarativos, CodeAct nem workflows funcionais.

| Capacidade | O que a documentação descreve | Pacote / ressalva |
| --- | --- | --- |
| Agents | Um agente chama um modelo, usa ferramentas e devolve texto. `RunAsync` / streaming. Provedores citados na visão geral: Foundry, Anthropic, Azure OpenAI, OpenAI, Ollama | Núcleo estável. O cliente Foundry que o quickstart usa está em preview |
| Sessions | `AgentSession`: criar, passar em cada `RunAsync`, serializar em JSON e reidratar. Identificador de conversa do serviço (Responses / Conversations) fica opaco e preso à chave ou ao projeto da API | Estável no núcleo. A página avisa para guardar esse id no servidor e conferir o usuário antes de retomar |
| Memory | `ContextProvider` injeta e persiste contexto. Não é o mesmo objeto que a sessão. Há memória semântica de histórico no porte Go; no .NET a página de conversas trata o provider como extensão da sessão | Estável como abstração. O armazenamento concreto depende do provider |
| Tools | Funções locais (`AIFunction`). No cliente OpenAI Responses: code interpreter, file search, web search, MCP hospedado e geração de imagem. Chat Completions não tem code interpreter, file search nem MCP hospedado. Aprovação de ferramenta vale nos dois, porque quem aplica é o cliente de invocação do framework | `Microsoft.Agents.AI.OpenAI` 1.29.0 estável. A matriz de ferramentas do Anthropic em .NET não inclui code interpreter, file search nem web search; MCP hospedado e local aparecem como suportados |
| MCP | Dois papéis. **Cliente local:** `MCPStdioTool` e `MCPStreamableHTTPTool`, com lista de ferramentas permitidas e `approval_mode`. **MCP hospedado:** o provedor (OpenAI Responses ou Foundry) chama o servidor remoto. O framework não injeta trace na chamada hospedada | Cliente descrito em Learn. Não substitui um servidor MCP. O Spock é servidor, não cliente |
| Middleware | Três elos: a execução do agente, a chamada de função e o `IChatClient`. Cada elo é uma cadeia que chama `next`. Middleware só da variante não-streaming faz o streaming cair para o modo não-streaming | Estável no núcleo |
| Workflows | Grafo de agentes e funções, em supersteps. Há builders (Sequential, Concurrent, GroupChat, Handoff, Magentic) e workflows declarativos | `Microsoft.Agents.AI.Workflows` 1.29.0 estável |
| HITL | Pausa com `request_info` no executor; a continuação manda `responses` keyed pelo id. Aprovação de ferramenta, inclusive MCP local, devolve `function_approval_request`. Builders de orquestração têm pausa de revisão | A página de checkpoints e a de ferramentas locais descrevem isso. Parte do detalhe de orquestração lido estava na variante Python; o contrato .NET de `request_info` não foi copiado linha a linha desta consulta |
| Checkpoints | Um checkpoint no fim de cada superstep: estado dos executores, mensagens pendentes, pedidos e estado compartilhado. Retomada pelo id. Armazenamento citado na página: memória, arquivo e Cosmos DB. Checkpoint é fronteira de confiança | Estável em Workflows. **SQLite não aparece** na página lida (`NotVerified`) |
| Streaming | Atualizações de resposta do agente e eventos do workflow. Em 1.29.0 dá para optar por gravar a mensagem do usuário e a resposta parcial quando o streaming é cancelado | Estável. Background responses são outro mecanismo |
| Background agents | `AllowBackgroundResponses`: o agente devolve um continuation token para consulta ou para retomar o stream. A página diz que, hoje, só agentes na API OpenAI Responses (OpenAI e Azure OpenAI). Token ausente significa concluído, falho ou parado à espera de pessoa. Alguns agentes decidem sozinhos ir para background | Estável só nesse provedor. Não é um processo em segundo plano genérico |
| RAG | `TextSearchProvider`: busca antes de cada execução, ou uma ferramenta sob demanda. A função de busca é de quem integra (Foundry IQ, Neo4j ou outra). Controle de acesso fica nessa função | Estável como provider. Não traz índice próprio |
| Observability | OpenTelemetry no padrão GenAI: spans `invoke_agent`, `chat`, `execute_tool`; métricas de duração e de tokens. Conteúdo sensível só com flag. Trace em `tools/call` via `_meta` apenas quando o processo do agente abre o MCP. MCP hospedado pelo provedor fica de fora | Estável. Workflows referenciam `OpenTelemetry.Api` |
| Evaluations | `EvalItem`, `Evaluator`, `EvalResults`. Avaliadores locais e, por padrão no caminho Foundry, relevância, coerência e adesão à tarefa; com ferramentas, entra acurácia da chamada. A tabela cita também segurança (violência, sexual, autoagressão, ódio) e uso de ferramenta | O tipo mora em `Microsoft.Extensions.AI.Evaluation`, dependência do núcleo em `net10.0`. Os avaliadores de nuvem são do Foundry, cujo pacote de agente está em preview |
| Providers | OpenAI (Responses e Chat Completions) e Anthropic em pacote estável 1.29.0. Foundry, hospedagem ASP.NET Core, A2A, AG-UI e DevUI em preview. AzureAI obsoleto. Copilot SDK parado em 1.28.0 no perfil lido. A visão geral cita Ollama; o pacote NuGet correspondente não foi aberto nesta consulta | Ver a tabela de pacotes |

O `HarnessAgent` (pacote estável) é um agente opinativo para tarefa longa: plano, compactação de contexto, arquivo,
memória, aprovação de ferramenta com "não perguntar de novo" e observabilidade. Esse "harness" é o laço do agente Microsoft.
Não é o Harness do Spock, que grava regras, skills e hooks no repositório da pessoa.

## 3. Fontes

- [Visão geral](https://learn.microsoft.com/en-us/agent-framework/overview/)
- [Índice](https://learn.microsoft.com/en-us/agent-framework/)
- [Sessões](https://learn.microsoft.com/en-us/agent-framework/concepts/agents/conversations/)
- [Middleware](https://learn.microsoft.com/en-us/agent-framework/concepts/agents/middleware/)
- [MCP local](https://learn.microsoft.com/en-us/agent-framework/agents/tools/local-mcp-tools)
- [MCP hospedado](https://learn.microsoft.com/en-us/agent-framework/agents/tools/hosted-mcp-tools)
- [Checkpoints](https://learn.microsoft.com/en-us/agent-framework/workflows/checkpoints)
- [Background responses](https://learn.microsoft.com/en-us/agent-framework/agents/background-responses)
- [RAG](https://learn.microsoft.com/en-us/agent-framework/agents/rag)
- [Observabilidade](https://learn.microsoft.com/en-us/agent-framework/agents/observability)
- [Avaliação](https://learn.microsoft.com/en-us/agent-framework/agents/evaluation)
- [OpenAI](https://learn.microsoft.com/en-us/agent-framework/integrations/by-component/model-providers/openai), [Anthropic](https://learn.microsoft.com/en-us/agent-framework/integrations/by-component/model-providers/anthropic), [Foundry](https://learn.microsoft.com/en-us/agent-framework/integrations/by-component/model-providers/microsoft-foundry)
- [NuGet Microsoft.Agents.AI 1.29.0](https://www.nuget.org/packages/Microsoft.Agents.AI/1.29.0), [perfil](https://www.nuget.org/profiles/MicrosoftAgentFramework), [release dotnet-1.29.0](https://github.com/microsoft/agent-framework/releases/tag/dotnet-1.29.0)

Lacunas: não foi lida a página .NET de human-in-the-loop linha a linha (o mecanismo citado vem da página de checkpoints
e da de ferramentas). Não foi confirmado checkpointer SQLite, nem o pacote Ollama. Nenhum exemplo foi compilado.
