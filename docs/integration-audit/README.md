# Auditoria de integração e orquestração do Spock

**Pergunta:** o Spock amplifica de verdade um agente externo (Claude Code, Cursor, Codex) durante uma tarefa real de
engenharia, ou só tem os recursos disponíveis? Um recurso conta como integrado só se for descoberto, oferecido, acionado,
executado e tiver o resultado considerado no fluxo real. Código, ferramenta MCP, documento ou esquema isolados não são prova.

**Estado:** Fase 1 (diagnóstico) concluída em 2026-12-10, sobre o commit `4c61e7a1`. Nenhum código de produção foi alterado.
A Fase 2 (evolução) está **proposta** no roadmap e não foi iniciada.

| Documento | Para que serve |
| --- | --- |
| [spock-integration-audit.md](spock-integration-audit.md) | Diagnóstico: inventário, matriz de utilização (11 campos e classificação), integrações por agente, lacunas `L1`–`L17`, registros das execuções reais `R1`–`R14` |
| [spock-execution-flow-analysis.md](spock-execution-flow-analysis.md) | Fluxo real de uma tarefa, pontos de integração, recursos ignorados, falhas de orquestração, os 8 cenários e as diferenças entre agentes |
| [spock-target-architecture.md](spock-target-architecture.md) | Arquitetura-alvo: o que reaproveitar, contratos, Execution Trace, ganchos por agente, métricas e o que não fazer |
| [spock-integration-roadmap.md](spock-integration-roadmap.md) | Backlog `INT-00` a `INT-19`, prioridades, dependências, critérios de aceitação e estratégia incremental |
| [int-00-roteiro.md](int-00-roteiro.md) | Roteiro da primeira entrega (INT-00): rodada com agente real, projeto de teste descartável, 8 cenários com rubrica e a [ficha de coleta](int-00-ficha-de-coleta.csv). Apoio em `scripts/int-00-rodada.py` |

## Resposta curta

Hoje o Spock **funciona do lado dele** (as ferramentas respondem, os juízes reprovam o que deveriam, o contexto é
entregue), mas **não há prova de que amplifica um agente real**: o disparo depende de texto que o modelo pode ignorar,
`spock_boot` encaminha pedidos de mudança para a tela em vez de orientar o agente, não existe identificador que ligue a
tarefa de ponta a ponta, e as verificações de build, teste e segurança só rodam pela interface. O primeiro passo do
roadmap é medir com agente real (INT-00), antes de mudar qualquer coisa.

## Como foi feito (e o limite)

Leitura do código por cinco frentes e **execução real** do servidor MCP, dos hooks e do motor contra um clone descartável
do repositório, com dados e dependências isolados. **Não** foi usado Claude Code, Cursor nem Codex de verdade: nos cenários
fiz o papel do agente chamando as ferramentas à mão. Os scripts de execução não fazem parte do repositório.
