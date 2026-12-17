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
8. Nenhum `bootId` chega a Workflows/Pipeline/Execution; o handoff não tem rastro. *Parcial:* o cartão do Boot leva o `bootId` no estado da navegação até o pedido de engenharia; `workflow.start` aceita `input.bootId` (formato `boot-...`, recusado se inválido) e o grava no diário da execução (`RunJournal.BootId`), sem enviá-lo ao runtime de IA; `pipeline.task.open` aceita `bootId` e o grava no rastro de progresso (`pipeline.progress`), ao lado do `runId` e do `traceId`. É só referência: um Boot apagado depois aparece no Execution Trace como não encontrado. *No trace:* o Execution Trace devolve `originBootId` e `originBootFound`, lidos do registro `pipeline.progress` que abriu a tarefa (ligados pelo `traceId`); registro de Boot apagado vira `boot_record_not_found`. O `handoff_not_recorded` do trace é outro assunto (a passagem ao agente) e não muda. O `bootId` do diário da execução (`RunJournal`) ainda não aparece no trace, que agrupa por conexão de IDE. Ainda abertos: a retomada do Boot não passa o `bootId` (o cartão de pedido de tarefa da Home já o passa quando a lista de tarefas veio de um Boot; a lista que vem de um turno de conversa não tem Boot). *Vínculo de volta:* o `workflow.start` com `input.bootId` grava o `runId` no registro do Boot (`runIds`, até 20, sem duplicar); Boot ausente ou registro que não grava não impede a execução. O `pipeline.task.open` não grava o `taskId` no Boot. Provado em xUnit e Vitest; não visto no app real.
9. Retomada reexecuta o passo que estava `Running` na queda, sem chave de idempotência. *Corrigida no Boot:* o passo em andamento na queda ou no cancelamento só volta à fila se a operação for leitura, consulta, análise ou preparação; de configuração para cima fica `blocked`, com o motivo no registro, e a retomada o mantém assim em vez de refazê-lo. Provado em xUnit. A retomada de `workflow.resume` segue como estava.
10. O turno do Boot é gravado na sessão pela interface. *Corrigida para o Boot de uma conversa:* `boot.start` e `boot.resume` aceitam `sessionId` (e `boot.start`, `continuesTurn`); ao terminar (concluído, falho, aguardando esclarecimento ou interrompido) o motor grava a pergunta e a manchete na conversa pedida (`BootTurnRecorder`, ADR-0019), sem depender da tela. O mesmo `bootId` nunca entra duas vezes na conversa; a retomada grava só a resposta quando o Boot de origem já deixou o turno, e a pergunta junto quando não deixou; o texto é o do registro do Boot, que já saiu sem a linha com cara de segredo, no mesmo teto de 2000 caracteres da sessão; anexos entram só como referência. Falha ao gravar a conversa (por exemplo, conversa apagada) não falha o Boot. A interface deixou de gravar (`rememberTurn` removido): só diz a conversa, guarda a espera por conexão e o chip "Retomada", e relê a sessão. *Decisão:* Boot sem conversa (IDE, rotina) **não** grava turno: um pedido de agente de IDE não é uma fala da pessoa, e gravá-lo como mensagem `user` na conversa padrão atribuiria texto à pessoa e encheria a conversa a cada chamada; ele segue no histórico de Boots (`boot.list`). Se o dono quiser o contrário, o caminho é `sessionId` na chamada, não mudança no motor. *Ainda aberto:* um Boot que a queda do motor deixa em andamento só entra na conversa quando for retomado (a partida marca `interrupted` sem passar pelo gravador). Provado em xUnit (`BootTurnRecorderTests`) e Vitest da Home; não visto no app real.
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

## Segunda passada (2026-12-17, base `master` 93c719dc)

Quatro leituras independentes do código (MCP, Boot e Harness, juízes e evals, Home e menus), com conferência direta de cada achado que virou mudança. Nada foi provado no app real nem com modelo real.

### O que a segunda passada confirmou

- Registro em escopo de usuário mais o projeto padrão: `McpProjectResolver.Default()` entrega o projeto único do escopo a qualquer chamada sem `project` cuja pasta não seja de outro projeto do Spock. É decisão do dono (acima); a tela agora diz que vale em qualquer pasta.
- O MCP não tem autenticação por chamada, limite de taxa nem prazo global; a validação é manual por ferramenta e só `spock_boot` recusa argumento extra apesar do `additionalProperties:false` anunciado.
- O juiz de dependências é `not_run` fixo (`ReviewJudges.cs:55`). Todo `approved` vira "revisão parcial" por causa dele. O mapa estrutural por projeto existe; o que falta é o critério de contratos, eventos e serviços entre módulos e repositórios (Q5), então a frase do motivo está parcialmente certa e não foi trocada (ela está nos golden de contrato).
- Neo4j não existe no código. Busca semântica é stub declarado. Microsoft Agent Framework: decisão no ADR-0018 (não adotar), sem pacote `Microsoft.Agents.*` no repositório.
- Com projeto sem Harness a Home só avisa e leva a Configurar; não há preparação automática, e o turno de conversa com modelo não menciona o Harness. O Project Boot não é chamado pela Home.
- Não há teste que ligue a Home a um motor real, nem teste de processo de `conversation.turn` e `planning.*`.
- O cenário F (fim de uma entrega) existe espalhado entre Home (`CycleFollow`), `PullRequestPanel` e a tela de Execução; não há "nova análise" explícita, só "Pedir alterações".

### O que a segunda passada corrigiu na própria leitura

- `JsonFields.cs` e `ProjectNaming.cs` foram apontados como sem chamador; **estão em uso** como métodos de extensão (`item.Text(...)`, `files.Naming()`), e a busca pelo nome da classe não os acha. Não foram removidos. Regra: método de extensão se procura pelo nome do método.
- O teste de contrato da interface esperava 40 ferramentas MCP e o motor anuncia 46: o master estava vermelho nele desde as seis leituras de hoje.

### Mudado nesta passada

| Mudança | Prova |
| --- | --- |
| Duas retomadas simultâneas do mesmo Boot geravam dois Boots de recuperação (5 de 8 passavam); a checagem e a marca agora ficam sob um trava | teste novo reprova sem a correção e passa com ela; 54 testes de `BootServiceTests` |
| `spock_git_changes`, `spock_review_changes` e `spock_delivery_check` dizem qual pasta leram quando a da IDE não é do projeto nem uma worktree dele | `TaskWorktreeToolsTests` estendido; 563 testes do subconjunto MCP, git, revisão e entrega |
| Texto do registro da IDE avisa que o escopo de usuário vale em qualquer pasta | tsc, eslint, prettier |
| Lista esperada de ferramentas MCP do teste de contrato da interface | 458 testes das áreas afetadas |
| Removidos `countDone`, `trendPassRateChange`, `RoutinesHubController`, `KNOWLEDGE_KINDS` e `KNOWLEDGE_STATES` (sem referência fora da definição) | `git grep`, tsc, eslint, testes |

O trava é por instância de `BootService`; vale porque o motor tem uma só. Dois processos do motor sobre a mesma pasta de dados continuam sem proteção.

### Abertas, em ordem de valor

1. Preparação automática do Harness a partir da conversa (hoje só aviso e link) e aviso no turno com modelo.
2. Teste da Home com motor real e testes de processo de `conversation.turn` e `planning.*`.
3. Fim de entrega único na Home (resumo, arquivos, testes, riscos, evidências, nova análise); acompanhamento ao vivo de execução só existe em `/execucao/:id`.
4. MCP: auditar erros que não são recusa (INVALID_ARGUMENT, TIMEOUT, INTERNAL) e busca sem resultado; `spock_task_register` grava com a ação de leitura; validar contra o esquema; prazo e limite de taxa.
5. Juiz de dependências com critério real (Q5); revisão de modelo e de requisitos devolvem `approved` quando nada foi apontado.
6. Lições: as quatro camadas além de `project_memory` só gravam `id@vN` sem leitor; `engineering_lesson` não tem eval; o versionamento é nominal.
7. O nó de recuperação do LangGraph não recebe decisões nem conhecimento aprovado que o lado .NET mistura; `ProjectIndexSearch` é criado à mão em quatro lugares.
8. Candidatos de código morto restantes: `IDeliveryJudge` e `DeliveryEvaluation.Opinions` (só um dublê de teste), `ReviewScoring` (só testes), `brain-test-data.ts` (fixture dentro da árvore de produção) e cerca de 40 tipos em `shared/schema`.
9. `microsoft-agent-framework-assessment.md` existe em dois diretórios com conteúdo divergente.

