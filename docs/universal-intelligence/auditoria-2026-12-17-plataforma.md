# Auditoria da plataforma de inteligência (2026-12-17)

Base: `master` 9db4fba3. Método: leitura de código e busca de referências por quatro auditorias independentes, mais conferência direta dos achados que viraram mudança. Os documentos anteriores (`current-state-capability-audit.md`, `auditoria-2026-12-15-lacunas.md`) foram tratados como hipótese. Nada aqui foi provado no app real; o que foi executado está dito na seção "O que foi provado".

## Matriz de capacidades

| Capacidade | Implementada | Integrada à Home | Usada na execução | Evidência |
|---|---|---|---|---|
| Universal Boot | Sim (léxico, modelo opcional, fatos, registry, permissão, plano, passos com checkpoint) | Sim, como segundo caminho: a Home tenta `conversation.turn` primeiro com projeto e modelo | Parcial: só o passo `capability` despacha; `handoff` abre a tela | `Boot/BootService.cs`, `home-page.tsx` |
| Capability Registry | Sim (55 fichas) | Indireta | Sim, por quatro despachantes com regras de elegibilidade próprias | `CapabilityCatalog.cs` |
| Conversa da Home | Sim (modelo + leituras do catálogo) | Sim | Sim | `ConversationTurnService.cs` |
| Busca lexical (FTS5/BM25) | Sim | **Antes: não.** Agora a conversa e o Boot buscam | Sim (tela do projeto, fluxo, MCP) | `engineering.knowledge_search` |
| Busca semântica | Não (decisão PB-8) | Não | Não | `SemanticSimilarity` é stub |
| Project Brain / grafo | Sim (SQLite por projeto) | Não | Sim (mapa, impacto, MCP) | `Py/knowledge` |
| Neo4j | Não existe | Não | Não | sem ocorrência no código |
| LangGraph | Sim (2 grafos) | Só por handoff para o pedido | Sim | `Py/workflows` |
| Judges | Sim (4 determinísticos + modelo opcional) | Não | Sim (`quality.review.start`, MCP) | `ReviewJudges.cs` |
| Evals | Sim (busca, Harness, entrega) | Não | Sim | `SearchEvalRun.cs` |
| MCP | Sim (40 ferramentas fixas, esquemas versionados) | Não (tela Agentes) | Quando a IDE chama | `McpCatalog.cs` |
| Harness | Sim | Aviso e link | Regras como arquivo; o MCP só entrega estado e contagens | `ContextEngine.cs` |
| Agentes | Python sem ferramentas; Agent Runtime roda a CLI instalada, fora do gateway | Handoff | Sim | `AgentRunService.cs` |

## Lacunas confirmadas

1. **A Home tinha menos inteligência que a IDE.** As ferramentas da conversa só aceitavam inteiros e listas fechadas; nenhuma levava texto, então o modelo não alcançava o índice. *Tratada nesta rodada.*
2. **O que cada resposta usou não ficava na conversa.** Só a auditoria guardava id e estado. *Tratada: as leituras ficam gravadas com a resposta.*
3. **"Ferramentas consultadas" do Boot incluía passos `handoff` que nunca rodaram.** *Tratada.*
4. **Menu com sete áreas e sobreposição entre Operações, Gestão e Engenharia.** *Tratada: seis áreas.*
5. Regras do Harness, arquitetura, política e resultados de avaliação chegam à IDE só como contagem. *Parcial:* a ferramenta `spock_harness_rules` (só leitura) entrega o estado do Harness por componente e a política do hook em texto (bloqueia, pergunta, libera). A arquitetura (`spock_architecture_state`: achados da análise e avaliação gravada com divergências) e os evals do Harness (`spock_harness_evals`: última execução e estado de cada eval, sem rodar nenhum) também são lidos pela IDE. O histórico das revisões e o resultado de cada juiz saem por `spock_review_history` (sem trecho de código nem justificativa; o detalhe de uma revisão segue em `spock_delivery_check`). A avaliação do sistema em execução (`spock_assessment_history`, sem o endereço do ambiente nem credenciais, com a mesma projeção da tela) e a varredura de segurança (`spock_security_scan`, sem nunca devolver o valor de uma credencial) também saem pelo MCP, só leitura. Executar avaliação e corrigir segurança seguem só pela tela, com plano e aprovação. Provado por teste de fio e contrato; nenhuma IDE real chamou as ferramentas.
6. Registro da IDE em escopo de usuário entrega o projeto em qualquer pasta, e um clone com o mesmo `project.id` é lido em silêncio. *Aberta (segurança).*
7. Paleta de comandos e compositor roteiam texto livre por heurística da interface, sem Boot. *Corrigida na paleta:* uma frase vira, em primeiro lugar, "Perguntar ao Spock Studio", que leva o texto à Home pelo estado da navegação (sem URL nem histórico) e segue o mesmo caminho da entrada (turno de conversa com modelo, Boot sem). Os quatro caminhos diretos seguem na paleta, em grupo próprio. O compositor da Home já enviava pelo Boot. A heurística `suggestAskKind` ainda ordena os caminhos diretos e as telas sugeridas, mas deixou de decidir o destino. Provado em Vitest; não visto no app real.
8. Nenhum `bootId` chega a Workflows/Pipeline/Execution; o handoff não tem rastro. *Parcial:* o cartão do Boot leva o `bootId` no estado da navegação até o pedido de engenharia; `workflow.start` aceita `input.bootId` (formato `boot-...`, recusado se inválido) e o grava no diário da execução (`RunJournal.BootId`), sem enviá-lo ao runtime de IA; `pipeline.task.open` aceita `bootId` e o grava no rastro de progresso (`pipeline.progress`), ao lado do `runId` e do `traceId`. É só referência: um Boot apagado depois aparece no Execution Trace como não encontrado. *No trace:* o Execution Trace devolve `originBootId` e `originBootFound`, lidos do registro `pipeline.progress` que abriu a tarefa (ligados pelo `traceId`); registro de Boot apagado vira `boot_record_not_found`. O `handoff_not_recorded` do trace é outro assunto (a passagem ao agente) e não muda. O `bootId` do diário da execução (`RunJournal`) ainda não aparece no trace, que agrupa por conexão de IDE. Ainda abertos: o cartão de pedido de tarefa da Home (no #828). *Retomada:* a interface já usa o id do Boot de recuperação, que é o que aparece na tela depois do Retomar, então o `bootId` segue certo; o trace agora mostra a cadeia (`originBootRecoversId` e `originBootRecoveredById`, lidos do registro do Boot). Falta apenas que o Boot grave de volta o `runId` que originou. Provado em xUnit e Vitest; não visto no app real.
9. Retomada reexecuta o passo que estava `Running` na queda, sem chave de idempotência. *Corrigida no Boot:* o passo em andamento na queda ou no cancelamento só volta à fila se a operação for leitura, consulta, análise ou preparação; de configuração para cima fica `blocked`, com o motivo no registro, e a retomada o mantém assim em vez de refazê-lo. Provado em xUnit. A retomada de `workflow.resume` segue como estava.
10. O turno do Boot é gravado na sessão pela interface. *Aberta.*
11. Citação de `@context/` pode ser descartada depois de gastar tokens no fluxo de engenharia. *Aberta, não reproduzida.*
12. Juiz de dependências sempre `not_run`, com motivo incorreto; lições só gravam referência fora de ProjectMemory. *Abertas.*
13. MCP sem limite de taxa nem prazo global; auditoria não cobre busca sem resultado. *Abertas.*

## Arquitetura-alvo e decisões

- **Um só orquestrador.** O Boot e o turno de conversa continuam compartilhando o catálogo, a permissão e o despacho. A busca entrou como uma ficha do catálogo com um único parâmetro de texto (`CapabilityParameters.TextByCapability`), em vez de um mecanismo paralelo.
- **Texto livre contido.** O valor é limitado, numa linha, sem linha com cara de segredo, e vai ao índice só como consulta. O projeto nunca vem do modelo. Rotinas não oferecem a capacidade (não têm pedido de onde tirar o texto).
- **Rastro do turno.** As leituras (capacidade, estado, manchete, texto procurado) ficam na mensagem do assistente; a auditoria aponta o `messageId` e continua sem guardar texto.
- **Microsoft Agent Framework.** Mantida a decisão do ADR-0018 (não adotar). Nada nesta rodada mudou a comparação.
- **Autonomia e aprovação.** Nenhuma mudança: a conversa continua só lendo, e escrita externa segue exigindo a pessoa.
- **Menu.** Home, Inteligência, Projetos, Qualidade, Conexões, Configurações. Nenhuma rota perdeu dono; o item "Pedidos" saiu do menu porque o pedido nasce na conversa, e a rota segue acessível.

## O que foi provado

- Motor compila com 0 erros. 48 testes do motor passaram, incluindo a busca ponta a ponta com o índice Python real e modelo roteirizado.
- Interface: tipos limpos, lint e formatação limpos, testes de `src/app` (278), da Home, conversa, sessão e esquemas passaram.
- **Não executado:** suíte completa do motor e da interface, Python, e qualquer uso no app real com modelo real.

## Código morto removido nesta rodada

ActionCard, SectionCard, CollapsibleSection, ProjectPicker, a vitrine antiga da Home (`explore`), `ASK_STARTERS` e um SCSS sem importador, todos sem referência fora de testes e barrels. Restam candidatos (exports sem uso, métodos de protocolo sem chamador na interface) que exigem conferir o uso por MCP e CLI antes de remover.

## Decisões que são do dono (não alteradas)

- **Projeto padrão do MCP fora de qualquer pasta do Spock.** Com escopo de um só projeto, uma conexão sem pasta de projeto recebe esse projeto (`McpProjectResolver.Default`). É o que faz o Claude Desktop funcionar, mas o registro em escopo de usuário (`IdeSetupService`) o torna o padrão em qualquer pasta que não seja de outro projeto do Spock. Opções: registrar por projeto, ou só aplicar o padrão quando o cliente não informa pasta. Mudar quebra o uso sem pasta, por isso não foi alterado.
- **Cópia não aberta com o mesmo `project.id`.** O resolvedor escolhe a única cópia autorizada e git, revisão e entrega leem essa pasta sem dizer qual (`WorkingCopyResolver`, fixado por `TaskWorktreeToolsTests`). Opções: devolver a raiz lida e um aviso, ou recusar.
