# ADR-0018 — LangGraph permanece o motor dos workflows; Microsoft Agent Framework não entra agora

**Status:** aceita em 2026-12-13 — estratégia **C** (sem MAF no runtime). On-ramp **A** só com ADR nova.
**Consulta:** [microsoft-agent-framework-assessment.md](../../engineering-intelligence-hub/microsoft-agent-framework-assessment.md)
(páginas públicas em 2026-12-12). Resumo no pacote Universal Intelligence:
[langgraph-maf-architecture-decision.md](../../universal-intelligence/langgraph-maf-architecture-decision.md).
O enquadramento vigente dos workflows é o [ADR-0001](0001-langgraph-e-contratos-v2.md).

> Numeração: a ADR do dual-mode Workspace/Gateway é a [0017](0017-universal-intelligence-gateway.md).
> Esta ADR cobre só a fronteira LangGraph × MAF.

## Contexto

O Spock já separa dois runtimes, e eles não fazem o mesmo trabalho.

O motor em .NET (`net10.0`) autoriza o projeto, guarda a chave do modelo, cobra o teto de tokens e publica o
diário. `WorkflowService` monta os contratos v2 e fala com o processo Python. `ModelBroker` é o único caminho até o
provedor: a inteligência recebe um token de loopback, nunca a chave.

`AgentRunService` não é um laço de agente. Ele sobe a CLI já instalada em modo só de leitura. Escrever no repositório
continua no Harness, com plano e aprovação.

A inteligência em Python usa LangGraph `1.2.19` e checkpoint SQLite (ADR-0001). O grafo `engineering.request` pausa com
`interrupt()`; o veredito é determinístico. A recuperação é léxica (embeddings adiados). Ações propostas não carregam
comando: o motor executa depois da aprovação.

O Microsoft Agent Framework 1.29.0 (2026-12-07) é um SDK .NET estável para agente, sessão, middleware, ferramentas,
cliente MCP e workflows em grafo. Foundry, hospedagem ASP.NET Core, A2A e DevUI seguem em pré-lançamento. O MCP desse
SDK é um **cliente**. O MCP do Spock é um **servidor** para as IDEs (`ModelContextProtocol.Core` 2.4.0, ADR-0009).
Um não substitui o outro. O `HarnessAgent` da Microsoft é um laço de agente — **não** é o Harness do Spock.

## Opções

### A — LangGraph orquestra; MAF só como abstração de agente .NET (futuro)

Workflows de produto continuam no Python. Um agente novo **dentro** do processo .NET (ex.: conversa Workspace que não
é CLI nem grafo de engenharia) poderia usar `Microsoft.Agents.AI` atrás do `ModelBroker`, **sem** workflows MAF e
**sem** receber a chave do provedor.

### B — Migrar workflows para Agent Framework

Reescrever os grafos em `Microsoft.Agents.AI.Workflows`. Rejeitado enquanto os dois grafos atuais forem o produto.

### C — Manter a arquitetura atual, sem o Agent Framework

Nenhum pacote `Microsoft.Agents.AI*` no runtime.

## Decisão

**C.** O runtime não referencia `Microsoft.Agents.AI` nem `Microsoft.Agents.AI.Workflows`.

O motivo é de fronteira, não de maturidade do núcleo. O núcleo 1.29.0 é estável e o alvo `net10.0` cabe. O que ele
orquestra é outro produto: um agente que chama modelo e ferramenta dentro do processo. O Spock já tem o oposto como
regra (inteligência propõe, motor executa, chave não atravessa, checkpoint SQLite, veredito determinístico).

**A fica como o único caminho de entrada futuro, e não está adotado.** Exige ADR nova, versão fixada e testes do MCP
e do proxy verdes. Foundry/Hosting/A2A/DevUI ficam de fora enquanto forem preview.

**B está rejeitado** enquanto os workflows de produto forem os dois grafos atuais.

A PoC 5 do roadmap Universal Intelligence **não** é pré-requisito para C; só reabre se o dono quiser medir A.

## Consequências

- Instalador e orçamento Python não mudam por este framework.
- Servidor MCP das IDEs continua no SDK oficial MCP (ADR-0009).
- Telemetria GenAI / `Microsoft.Extensions.AI.Evaluation` podem ser avaliados **sem** o laço de agente; isso não foi
  desenhado aqui.
- Quem retomar precisa reler o NuGet: a linha 1.x quebra alvo de framework entre versões menores.

## Riscos de ficar em C

- Grafo continua em Python empacotado (custo já aceito na ADR-0001).
- Se LangGraph mudar de licença ou tamanho, a alternativa .NET terá de ser medida de novo — o 1.29.0 não é plano de
  fuga já provado (checkpoint SQLite e proxy de chave não existem prontos nesse SDK).

## Alternativas rejeitadas

- Adotar o framework só porque o núcleo saiu de preview.
- Dois orquestradores vivos (LangGraph + MAF Workflows).
- Usar o framework como cliente MCP nas IDEs (as IDEs já são as clientes).
