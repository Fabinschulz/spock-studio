# Decisão de arquitetura — LangGraph × Microsoft Agent Framework

> Registro alinhado à [ADR-0018](../architecture/adr/0018-langgraph-maf-boundary.md).
> Avaliação detalhada (NuGet/Learn): [../engineering-intelligence-hub/microsoft-agent-framework-assessment.md](../engineering-intelligence-hub/microsoft-agent-framework-assessment.md).
> LangGraph vigente: [ADR-0001](../architecture/adr/0001-langgraph-e-contratos-v2.md).

## 1. Problema

Dois orquestradores com interrupt, checkpoint e HITL no mesmo produto geram duas fontes de verdade para
"aguardando aprovação", risco de furar o `ModelBroker` e custo duplo de teste/empacotamento.

## 2. Estratégias

| Id | Resumo | Posição |
| --- | --- | --- |
| **A** | LangGraph orquestra workflows; MAF só para agente .NET in-process futuro (sem workflows MAF) | Único on-ramp futuro; **não adotado** |
| **B** | Migrar grafos para MAF Workflows | **Rejeitado** agora |
| **C** | Sem pacotes `Microsoft.Agents.AI*` | **Decisão proposta** |

## 3. Por que C agora

- Núcleo MAF 1.29.0 é estável e cabe em `net10.0`, mas resolve outro produto (agente in-process com tools).
- Spock: inteligência propõe, motor executa, chave no cofre, checkpoint SQLite, veredito determinístico.
- Checkpoints MAF documentados: memória/arquivo/Cosmos — **SQLite não confirmado**.
- MCP do MAF é cliente; Spock é servidor (`spock mcp`).
- `HarnessAgent` Microsoft ≠ Harness Spock (projeção de arquivos).
- Foundry/Hosting/A2A ainda preview; ritmo 1.x quebra TFMs entre versões menores.

## 4. Quando reabrir A

Só se existir agente conversacional **dentro** do processo .NET (Workspace) que não seja CLI nem grafo de engenharia.
Aí: `Microsoft.Agents.AI` + provedor estável, atrás do `ModelBroker`, **sem** Workflows MAF, com ADR nova e versão fixada.

PoC 5 do roadmap Universal Intelligence fica **opcional** (só se o dono quiser medir A). Não bloqueia Fases 1–4.

## 5. Critério de rejeição permanente de B (até nova evidência)

Se a migração exigir dois HITL/checkpoints vivos ou reimplementar Context Engine / Harness dentro do MAF → manter C.
