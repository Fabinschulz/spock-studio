# Project Brain Intelligence 2.0

> **Data:** 2026-12-19. **Base:** `master` `a0c68449` (#903). **Estado:** investigação concluída, **proposta**. Nada foi implementado,
> nenhum teste do produto foi alterado e nenhum modelo foi chamado. Tudo o que muda o produto espera decisão do dono
> (seção 6 do [roteiro](09_IMPLEMENTATION_ROADMAP.md) e [recomendação executiva](10_EXECUTIVE_RECOMMENDATION.md)).

Resposta ao pedido "Project Brain Intelligence 2.0": auditar o cérebro de conhecimento que existe, comparar com Neo4j e Graphify
com evidência, e propor uma arquitetura que faça o Spock compreender, explicar, comparar, antecipar e orientar a engenharia de
um projeto. Este conjunto **estende** o [Project Brain](../README.md) e o [mapa na tela](../BRAIN_3D.md); não os substitui.

## Documentos

| # | Documento | O que responde |
| --- | --- | --- |
| 1 | [Current State Audit](01_CURRENT_STATE_AUDIT.md) | Como o Brain é construído, atualizado e consumido hoje, com evidência e limites |
| 2 | [Technology Benchmark](02_TECHNOLOGY_BENCHMARK.md) | Brain atual x Neo4j x Graphify, quatro cenários, matriz, mercado |
| 3 | [Target Architecture](03_TARGET_ARCHITECTURE.md) | Arquitetura recomendada, responsabilidades, fluxo de dados, atualização contínua |
| 4 | [Knowledge Graph Specification](04_KNOWLEDGE_GRAPH_SPEC.md) | Entidades, relações, evidência, confiança, versão, métricas de qualidade |
| 5 | [Legacy Modernization Intelligence](05_LEGACY_MODERNIZATION_INTELLIGENCE.md) | Engenharia reversa, paridade, GAP Analysis, checkpoints |
| 6 | [Impact Analysis Specification](06_IMPACT_ANALYSIS_SPEC.md) | Análise de impacto e risco sem previsão apresentada como certeza |
| 7 | [Project Brain UX/UI 2.0](07_UX_UI_2_0.md) | Experiência visual, comparação, acessibilidade |
| 8 | [MCP Intelligence Specification](08_MCP_INTELLIGENCE_SPEC.md) | Ferramentas para IDEs e agentes, contratos |
| 9 | [Implementation Roadmap](09_IMPLEMENTATION_ROADMAP.md) | Fases 1 a 8 com escopo, critérios, riscos |
| 10 | [Executive Recommendation](10_EXECUTIVE_RECOMMENDATION.md) | Decisão recomendada, riscos, benefícios, decisões do dono |
| 11 | [Resultado da prova de conceito (fase 2)](11_PHASE2_POC_RESULT.md) | Extrator atual, tree-sitter, camada semântica, Graphify e impacto transitivo medidos em projetos reais |

## Convenções de leitura

- **[F]** fato: visto no código desta base ou em página oficial lida em 2026-12-19.
- **[M]** medido: número que um script ou documento do repositório registra; quando não foi reexecutado nesta rodada, o texto diz.
- **[H]** hipótese: deduzida do método, precisa de medição antes de virar decisão.
- **[R]** recomendação: escolha de projeto, justificada.

## Como a investigação foi feita

1. Três leituras independentes do código: a camada Python (`intelligence/knowledge/`), o motor C# (`runtime/Mariliz.Application`) e a
   tela do mapa (`desktop/ui/src/features/project`). Cada afirmação cita arquivo e linha no documento 1.
2. Páginas oficiais do Neo4j (licenças, GDS, requisitos, servidor MCP) e do Graphify (repositório canônico, PyPI, documentação),
   lidas em 2026-12-19. O que não foi possível confirmar está listado no fim do documento 2.
3. Nenhuma ferramenta nova foi instalada nem rodada sobre o projeto. A prova de conceito que decide entre as alternativas está
   desenhada na fase 2 do roteiro e **ainda não foi feita**.

## Em uma frase

O Spock já tem um cérebro estrutural honesto (índice incremental, proveniência por tipo de relação, ciclo de vida do conhecimento
aprovado, contexto único para tela, fluxos e IDE), mas ele só enxerga arquivo ligado a arquivo, em cinco linguagens, por regex, sem
evidência por relação, sem impacto transitivo e sem nada que compare dois sistemas. A evolução recomendada não troca o
mecanismo por um banco de grafos nem por uma ferramenta externa: mantém **um** repositório de fatos por projeto, troca o extrator
por um em camadas (sintático amplo, semântico preciso onde compensa), dá a cada relação origem, evidência, confiança e revisão, e
constrói em cima dele a análise de impacto e a paridade entre legado e moderno.
