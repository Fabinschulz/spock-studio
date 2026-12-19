# 10. Executive Recommendation

> Data: 2026-12-19. Proposta; nada implementado. Convenções no [README](README.md). Detalhes nos documentos 1 a 9.

## 1. Decisão recomendada

**Evoluir o Project Brain existente para um grafo de conhecimento com evidência, mantendo o SQLite por projeto como única fonte de
verdade de fatos. Não adotar Neo4j como infraestrutura central. Não incorporar o Graphify como motor; usá-lo como oráculo de
comparação na prova de conceito.** Construir em cima disso, nesta ordem, a análise de impacto transitivo e, depois, a comparação de
paridade entre legado e moderno, que é o diferencial de produto.

Em uma frase: o que falta ao Brain não é um banco de grafos nem um extrator de terceiros, é **evidência por relação, um extrator
mais fundo e análise sobre o grafo**.

## 2. Por quê

1. **O gargalo é a extração, não o armazenamento.** O extrator atual é regex em cinco linguagens, sem chamadas, sem evidência, e a
   precisão atual nem está medida (gabarito defasado). Neo4j não melhora nada disso; guardaria o mesmo grafo fraco.
2. **O Neo4j não cabe no produto como está.** Servidor JVM, 2 GB a 16 GB de memória, licença que impede redistribuir Enterprise e
   traz GPL na Community, contra um produto local primeiro, com orçamento de pacotes e sem telemetria. Serve como adaptador opcional
   de equipe, se um caso medido pedir.
3. **O Graphify é uma boa referência e uma má fundação.** Valida o que o Spock já pratica (rótulos de confiança por aresta,
   tree-sitter, atualização incremental, MCP). Mas é um segundo repositório de verdade, com esquema em fase 0.x que muda a cada
   versão, resolução de C# limitada (a stack principal), e não conhece decisão, conhecimento aprovado, âncora com hash nem ciclo de
   vida: justamente o que torna o Brain do Spock diferente.
4. **A parte única do Spock já existe e é a mais difícil de copiar**: o Registro de conhecimento com estados, âncoras e
   substituição, as decisões imutáveis, o contexto único para tela, fluxos e IDE, a atualização incremental barata. A proposta
   liga o grafo a isso, em vez de substituir.
5. **Disciplina já adotada no projeto**: sem ganho medido, não se constrói (canal vetorial, PB-8). A fase 2 aplica a mesma regra
   a Neo4j, Graphify e à camada semântica.

## 3. Respostas às três recomendações que motivaram a pergunta

| Recomendação recebida | Avaliação |
| --- | --- |
| Neo4j como memória estrutural | **Não como central.** Estrutura fica no SQLite; consultas de caminho, impacto e comunidades cabem em CTE recursiva e algoritmos em memória na escala medida (10.000 arquivos), a confirmar na fase 2. Porta para adaptador opcional. |
| Graphify como mecanismo de extração | **Avaliar, não adotar.** Oráculo na fase 2; adaptador de importação opcional se o ganho medido justificar; o extrator em produção é próprio, em camadas, com a mesma classe de confiança. |
| Legado versus moderno como diferencial | **Sim, e é o maior valor, mas vem por último e sobre evidência**: capacidade como unidade, casamento por contrato, dados e comportamento, e "validado" só com teste de caracterização. Sem isso vira similaridade textual com aparência de prova. |

A arquitetura que o pedido desenhou (Code Intelligence, Knowledge Storage, camada cognitiva, Engineering e Migration Intelligence,
Knowledge Experience) é compatível com esta proposta, com uma correção: **Knowledge Storage é um só**, e o RAG, o LangGraph e o
grafo têm cada um uma responsabilidade (texto, orquestração, fatos), sem repetir a mesma função.

## 4. Benefícios esperados

- Respostas **fundamentadas**: toda afirmação do assistente e do MCP vem com evidência, confiança e limites.
- **Impacto antes de implementar**, transitivo, com testes a rodar e pontos cegos declarados; alimenta Harness, juízes e revisão.
- Visão de **saúde e dívida** por módulo, com o motivo de cada item, em vez de contagens soltas.
- **Modernização direta com prova**: o que foi migrado, o que falta, o que mudou de comportamento e o que ninguém sabe ainda.
- Mesmo conhecimento na tela, no chat e em qualquer IDE por MCP.
- Sem custo operacional novo para quem usa: nenhum servidor, nenhuma conta, nenhuma telemetria.

## 5. Riscos

| Risco | Mitigação |
| --- | --- |
| Falsos positivos e negativos de extração apresentados como fato | classes de confiança, `blindSpots`, gabarito regerado, impacto medido contra PRs passados |
| Dependências nativas (gramáticas) em peso, licença e plataformas | inventário de licenças, teto de pacotes, download sob demanda, uma linguagem por vez |
| Camada semântica exigir build e falhar em projeto real | opcional, medida, nunca pré-requisito |
| Escopo e custo da frente de paridade | começa só depois do impacto provado; um par real do dono como prova |
| Documentação e gabarito defasados mascarando regressão | fase 1 antes de tudo; medidor vira teste de regressão |
| Dois lugares de verdade (se Graphify ou Neo4j entrarem como motor) | decisão DD-PBI-1 e 2: não entram como motor |
| Previsão apresentada como certeza | sem campo numérico de probabilidade, linguagem de "base forte, provável, pode" |

## 6. O que **não** fazer

- Não migrar o grafo para Neo4j antes de existir um caso medido que o SQLite não atenda e uma resposta de compliance de licença.
- Não rodar o Graphify dentro do produto, nem gravar `graphify-out` em projetos de clientes.
- Não gravar rótulos de DDD (contexto delimitado, agregado) como fato: são candidatos para aprovação.
- Não criar nota única de "saúde", "confiança" ou "porcentagem migrada".
- Não trocar o mapa atual até a pesquisa de uso e a acessibilidade estarem resolvidas; as correções de acessibilidade valem já.

## 7. Primeiros passos concretos (sem implementar produto)

1. **Aprovar este conjunto** e as decisões DD-PBI-1 a 10 (documento 9).
2. **Fase 1**: regerar e ampliar o gabarito de relações, corrigir as divergências de documentação, transformar o medidor em
   regressão.
3. **Fase 2**: montar a prova de conceito com os três projetos e o oráculo; o dono escolhe os projetos (DD-PBI-9) e confirma os
   limiares (DD-PBI-6).
4. Em paralelo e independente: correções de acessibilidade do mapa atual (DD-PBI-10).

## 8. O que esta investigação **não** fez

Não executou o produto, as suítes de teste ou nenhuma das ferramentas comparadas; não mediu precisão do extrator em projeto real
fora do gabarito; não verificou licenças de tree-sitter, gramáticas, indexadores SCIP, LadybugDB e RyuGraph; não leu a licença
literal do Graphify nem confirmou o comportamento dele em repositório grande; não validou com compliance a distribuição do Neo4j.
Todos esses pontos estão marcados nos documentos e entram na fase 2 e na fase 8.
