# Análise do fluxo de execução de uma tarefa

> Complementa o [diagnóstico](spock-integration-audit.md) (de onde vêm as siglas `R#`, `L#` e as classes). Commit `4c61e7a1`,
> 2026-12-10. Fatos vêm de código e de execuções reais; o que é hipótese está dito.

## 1. Os dois caminhos reais de uma tarefa

Uma tarefa chega a um agente externo por um de dois caminhos. Nenhum dos dois tem estado de tarefa no motor.

### Caminho A: a pessoa começa pelo Spock Studio

```text
Início ──► Boot (UI)                  interpreta o pedido, confere fatos e permissão       [integrado, testado]
        └► tela Pedido/Execução        workflow.start (Python/LangGraph): analisa, recupera trechos, pausa para aprovar
                                       sem modelo configurado: plano de 2-4 passos fixos, "áreas" só pelo nome da stack
        └► "Implementar com o agente"  worktree opcional em <pasta de dados>/tasks/<slug>/worktree
                                       + pedido-ao-agente.md ao lado; o host digita no terminal:
                                       claude "Leia o arquivo ../pedido-ao-agente.md e execute o que ele pede."
        ·· o agente trabalha, o Spock "não vê o que ele faz" (run-guide.ts:450) ··
        └► "Procurar o PR"             lê PR já sincronizado do GitHub; "Conferir a entrega" abre a tela Qualidade
```

Estado da jornada: derivado no front (`deriveGuide`, `run-guide.ts`) a partir de eventos do run, de uma marca em
`localStorage` ("entregue ao agente", ~30 itens) e de um PR achado. **Não há transição persistida no motor.** O texto do
pedido também fica em `localStorage` (~34 itens); o motor não o guarda (`execution-page.tsx:47`).

### Caminho B: o agente abre sozinho na IDE

```text
IDE abre o projeto ──► hook SessionStart ──► spock context session     contexto de abertura (só metadados)
                  ──► .mcp.json/.cursor/mcp.json/.codex/config.toml    sobe `spock mcp --project-dir .`
                  ──► CLAUDE.md / AGENTS.md / .cursor/rules            texto que manda chamar ferramentas
a cada prompt     ──► hook UserPromptSubmit ──► spock context prompt   aviso curto, só se algo mudou (Claude Code, Codex)
durante o trabalho──► PreToolUse (política)                            só Claude Code
ao terminar       ──► (nada)                                           depende de o modelo lembrar do texto
```

O que o Spock **faz por conta própria** no caminho B: o hook de sessão, o aviso por prompt e a política do `PreToolUse`.
Tudo o mais é o modelo decidindo chamar uma ferramenta.

## 2. Etapa por etapa

Legenda de classe: **IC**, **IP**, **DNU**, **II**, **NI**, como no diagnóstico.

### Etapa 1: abertura do pedido

| Pergunta | Resposta | Evidência |
| --- | --- | --- |
| O Universal Boot é acionado? | **Não** para o agente. Na interface sim. Pelo MCP só se o modelo chamar `spock_boot`, que não é citado no bloco gerado. | `HarnessComposition.cs:706-718`; só em `McpServer.cs:45` |
| O projeto e o contexto são identificados? | **Sim**: o hook de sessão entrega identidade, versões, políticas, conexões, Harness e avisos. | R11 |
| O Harness State é recuperado? | **Sim, como resumo**: linha-resumo e componentes não íntegros no pacote; as regras chegam como arquivos. | `ContextEngine.cs:363-379` |
| O Project Brain é consultado? | **Não** no caminho automático. | agente de conhecimento, item 27 |
| O contexto arquitetural é recuperado? | **Não** automaticamente. | R11 |
| Busca lexical é executada? | **Não** no começo. | `PromptSignals.cs:22` |
| Mapa estrutural considerado? | **Não** no começo. | R11 |
| Decisões anteriores consultadas? | **Não** automaticamente. | R11 |
| Skills e agentes relevantes identificados? | **Não**: ficam em disco, a IDE os lista. | R6 |
| Capacidades descobertas? | **Parcial**: `tools/list` e um parágrafo de `instructions` que cita 11 das 35 ferramentas e omite 24. | R1 |
| Permissões verificadas? | **Sim**: projeto autorizado e escopo por chamada; Boot em nível 0. | `McpProjectResolver.cs`; `McpBootProcessTests` |

**Conclusão:** o pedido começa com **identidade e restrições** (versões, política de integrações, estado do Harness), não
com **conhecimento do projeto**. A parte de conhecimento depende de o agente pedir. Classe: **IP**.

### Etapa 2: investigação

| Pergunta | Resposta | Evidência |
| --- | --- | --- |
| O agente recebe contexto recuperado pelo Spock? | Só se pedir. | R7 |
| Consegue consultar o RAG? | **Sim**: `search_project`, com atualização do índice antes. | R8; `McpIndexRefreshProcessTests` |
| Pesquisa símbolos, arquivos e dependências? | Símbolos e arquivos sim; **dependências só pelo `focus`**. | R14 |
| Informações de arquitetura e responsabilidades? | `spock_architecture_reference` e a avaliação (modo Sessão), citadas só na descrição. | R13, R14 |
| Consulta decisões anteriores? | `decisions` (filtro por substring); decisões também no índice (`@decision/`). | R14 |
| Usa o mapa do projeto? | Não o visual; só relações do `focus`. | agente de conhecimento, item 31 |
| Identifica impactos indiretos? | **Fraco**: não há ferramenta; "quem usa o BootService" não achou chamadores; Recall@5 de impacto 0,458. | R8 |
| Evidências e referências verificáveis? | **Sim, em parte**: caminho, linha inicial, `stale`, data. Sem linha final, sem score, sem canal. | `ProjectContextTools.cs:340-345` |

**Conclusão:** a recuperação existe, está ligada de ponta a ponta até a resposta do MCP e funciona (R8), mas é *pull* e
lexical. Classe: **IP** (`search_project`), **DNU** (`development`+`focus`), **II** (impacto).

### Etapa 3: planejamento

| Pergunta | Resposta | Evidência |
| --- | --- | --- |
| O plano considera as regras arquiteturais? | Só se o agente ler as regras gravadas e chamar `project_briefing`. | R6, R14 |
| O Harness fornece restrições? | Sim, como texto e arquivos. | R6 |
| As Skills pertinentes são aplicadas? | As skills ficam em disco; a IDE as carrega. Adesão não medida. | `delivery_check` marca "não medido" (`DeliveryCheckTests.cs:664`) |
| Agentes especializados são selecionados? | **Não** pelo Spock. | seção 6 do diagnóstico |
| Os Judges avaliam o planejamento? | **Não para o agente**: `judge.py` julga o plano que o próprio workflow Python gerou. | `JudgmentVerifier.cs` |
| Riscos e impactos identificados? | Sem modelo, são triviais ("áreas" pelo nome da stack, risco "sem-evidencia"). | `nodes.py:153-215` |
| Dependências consideradas? | Só as do `focus`. | R14 |
| O planejamento usa informação recuperada? | Se o agente a pedir. | — |

**`spock_boot` para um pedido de mudança** devolve, em todos os casos testados, o encaminhamento da pessoa para a tela, sem
plano, sem contexto, sem checklist (R4). Feature, bug e multimódulo recebem a mesma resposta. **O modelo planeja com a
descrição da pessoa mais o que ele mesmo buscar.** Classe: **II**.

### Etapa 4: implementação

| Pergunta | Resposta | Evidência |
| --- | --- | --- |
| O agente continua com acesso ao contexto? | Sim, por pull (MCP). | R8 |
| Consulta o conhecimento sob demanda? | Sim. | R8 |
| As regras do Harness permanecem disponíveis? | Sim, em arquivos; o Claude Code relê o arquivo da raiz após compactar (só doc: matriz de compatibilidade). | R6 |
| As Skills são aplicadas no momento adequado? | Dependem da IDE. | — |
| Pode pedir análises adicionais? | Sim (as 35 ferramentas). | R1 |
| O Spock detecta mudanças de contexto? | **Sim, em parte**: o hook por prompt avisa versão mudada ou fonte velha (Claude Code, Codex); o servidor avisa `list_changed`. Cursor não tem hook por prompt. | `PromptSignals.cs`; R11 (silencioso em 2 prompts) |
| Há acompanhamento do estado da tarefa? | **Não.** | seção 1 |
| Há checkpoints para recuperação? | Só para análise e Boot. **Não para a implementação.** | `WorkflowRecovery.cs`; `BootService.cs` |
| As permissões são respeitadas? | Política só no Claude Code; Cursor e Codex sem. | R5, R6 |
| Rastreabilidade das ações? | Chamadas MCP e hooks na auditoria, **sem id de sessão ou tarefa**; as ações do agente (edições, comandos) o Spock não vê. | R12 |

O contexto **não** é entregue só no início: pode ser puxado sempre. Mas não há *push* durante a execução (nenhum hook
`PostToolUse`), e o modelo precisa decidir puxar. Classe: **IP**.

### Etapa 5: validação e qualidade

| Pergunta | Resposta | Evidência |
| --- | --- | --- |
| Build e testes executados quando aplicáveis? | **Só pelo agente**, que roda os próprios; o Spock só os roda na tela Qualidade, com autorização da pessoa. | `QualityGates.cs` |
| Verificações de arquitetura? | Detectores `QR-ARC` na revisão e avaliação em modo Sessão. | R9, R13 |
| Code smells? | Detectores determinísticos por regra; **não pegou** `except Exception: pass`. | R9 |
| SOLID, DRY, KISS, YAGNI? | Não há detectores por princípio; o juiz por modelo (opcional, só tela) é quem poderia. | agente de qualidade |
| Riscos de segurança? | `QR-SEC-*` pelo MCP (3 de 3 achados plantados); varredura e SCA só na tela. | R9 |
| Judges acionados? | **Sim, pelo MCP, só os determinísticos**, se o agente chamar. | R9 |
| Evals pertinentes? | Evals do Harness só na tela (aplicar/validar). | R5 |
| Revisão independente? | **Sim**, independe da afirmação do agente: lê o git. | R9 |
| Resultados confrontados com critérios originais? | **Não via MCP**: sem critérios, o juiz de Requisitos fica "não verificável". | R9 |
| Evidências reais de execução? | Sim para a revisão (git, regras); não para build/teste do agente. | R9 |

Quem fecha a entrega é uma pessoa: o estado "pronto" exige assinatura humana na tela Qualidade. A parte mecânica que o
agente enxerga é: `spock_review_changes` → `spock_delivery_check`. Os dois funcionam (R9), mas:

1. Nada garante que sejam chamados (L2).
2. `delivery_check` não compara a revisão com a árvore atual: mostra "retrato da revisão" e pede que a pessoa a renove.
3. Com `item`, não acha a revisão que o MCP fez (R10).

Classe: **IP**. Não aceito como validação: "o próprio agente afirmando que está tudo certo". O Spock não aceita; o
problema é que ele também não *exige* a revisão.

### Etapa 6: conclusão e aprendizado

| Pergunta | Resposta | Evidência |
| --- | --- | --- |
| O resultado é registrado? | A revisão e as chamadas sim; o "resultado da tarefa", não. | R12 |
| O Harness State é atualizado? | Só por plano aprovado na tela. | `ApplyExecution.cs` |
| Lessons identificadas e persistidas? | **Não existe** no motor. | agente de qualidade, item "Lições" |
| Decisões arquiteturais registradas? | Só pela tela ou se o agente propor conhecimento; não há captura automática. | `KnowledgeProposeTool.cs` |
| O Project Brain recebe atualizações justificadas? | **Sim, com aprovação humana**: candidato com âncora existente, sem segredo, sem duplicata, no máximo 20 pendentes. | R12; `KnowledgeProposeToolTests` |
| Evidências ficam disponíveis? | Revisões (máx. 100), Boots (200), entregas de contexto (300). | agente de qualidade, seção 3 |
| O histórico permite reconstruir o que aconteceu? | **Só com correlação manual** por tempo e projeto. | R12 |
| Os Judges registram resultados? | Sim, na revisão. | R9 |
| O estado final da tarefa é consistente? | Não há "estado da tarefa". | seção 1 |
| O conhecimento melhora execuções futuras? | Em parte: revisões e execuções viram documentos do índice (`SpockWorkMemory`), achados repetidos viram candidatos (`ReviewRepeatProposer`). | `SpockWorkMemory.cs`; `CodeReviewService.cs:147` |

Classe: **IP** (conhecimento) e **NI** (lições, estado da tarefa, trace).

## 3. Cenários de ponta a ponta

**Como foram feitos.** Reais, no processo MCP, contra a cópia do repositório com Harness aplicado e índice montado. Como
não havia agente real, **eu fiz o papel do agente** chamando as ferramentas que as instruções geradas pedem e as que seriam
úteis. A coluna "Executado" é, portanto, o que *seria possível* e *funcionou*; o que um agente real escolheria chamar é
desconhecido (L1). A coluna "Devia ter sido usado" lista o que a tarefa pedia e nada induz.

| # | Cenário | Contexto recuperado | Capacidades identificadas | Executado (por mim) | Resultado entregue | Judges / evals / testes | Devia ter sido usado e ninguém manda |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | Correção simples de bug | Hook de sessão: identidade, versões, Harness (3.009 caracteres). Nada do código. | `spock_boot` → "abra `/pedido`" | `search_project`, `spock_git_changes`, `spock_version_check`, `spock_review_changes`, `spock_delivery_check` | Revisão `rejected`, 3 achados; entrega BLOQUEADA | Judges determinísticos; sem build/teste/lint; sem evals | `bootstrap` com `focus` (testes e quem usa), `spock_prompt_brief`, gates de teste |
| 2 | Funcionalidade nova | Idem; `project_briefing` trouxe tecnologias e comandos | `spock_boot` → mesmo encaminhamento | `project_briefing`, `spock_architecture_reference`, `search_project` | Comandos de build/teste do projeto; padrões REF-* | Idem | Plano com critérios de aceite (o juiz "Requisitos" ficou "não verificável"), `spock_work_item_context` |
| 3 | Refatoração arquitetural | Idem | `spock_boot` → **pergunta** (Pedido x Arquitetura) | `spock_architecture_assessment_prepare`, `spock_architecture_reference` | Análise real, com 1 violação (Application → SDK do MCP) | Juiz de Arquitetura (só vê o diff) | Avaliação antes e depois, sem alguém pedir; impacto das camadas |
| 4 | Investigação sem alterar código | Idem | `spock_boot` → **pergunta** (Pergunta sobre o código x Pedido) | `bootstrap(intent=investigation, focus, question)` | 24 testes do foco, última revisão, mudanças recentes do Harness | Nenhum | O próprio `investigation`, que o texto gerado não cita |
| 5 | Vários módulos | Idem | `spock_boot` → mesmo encaminhamento | `bootstrap(focus=pasta)`, `search_project` | Relações só do `focus` (uma pasta); a busca de "quem usa" não achou chamadores | Idem | Ferramenta de impacto entre módulos (não existe) |
| 6 | Risco de segurança | Idem | `spock_boot` → "abra `/seguranca`" (varredura só na tela) | `spock_review_changes` | `QR-SEC-001` (credencial), `QR-SEC-005` (SQL concatenado), `QR-SEC-006` (`eval`) | Detectores QR-SEC; SCA e varredura não disponíveis ao agente | Varredura de segurança e SCA pelo MCP; política de escrita (só no Claude Code) |
| 7 | Consulta ao conhecimento do projeto | Idem | — | `search_project` (3 consultas), `decisions`, `spock_knowledge_propose` | Seção certa do README do Boot em 1º; `decisions` vazio; candidato criado; por desenho e por teste, fora do contexto até a pessoa aprovar | — | Conhecimento aprovado no pacote de sessão; `spock_prompt_brief` |
| 8 | Revisão independente por Judges | — | — | `spock_review_changes`, `spock_delivery_check` | 5 juízes rodaram, 11 itens "não verificável", estado BLOQUEADA com o motivo, a pessoa decide | Segurança reprovou; Arquitetura, Qualidade e Regressão aprovaram (sem ver o `except: pass`) | Critérios de aceite, build/teste/lint, modelo, conformidade com o Harness (todos só na tela) |

Em **todos** os cenários, as capacidades que realmente rodaram são as que o texto gerado cita (busca, briefing, versão,
git, revisão, entrega). As que o texto não cita (`bootstrap` com foco, `prompt_brief`, `knowledge_propose`,
`architecture_reference`, `spock_boot`, o modo Sessão) ficam disponíveis e, pelo desenho, não usadas.

## 4. Recursos ignorados

| Recurso | Por que fica de fora |
| --- | --- |
| `bootstrap` com `intent=development`/`investigation` e `focus` | Nenhum hook nem regra manda chamar; é o pacote mais rico (evidência, quem usa, testes, histórico, conhecimento aprovado). |
| `spock_prompt_brief`, `spock_architecture_reference`, `spock_knowledge_propose` | Fora do bloco gerado. |
| `spock_boot` | Fora do bloco gerado; e, chamado, devolve encaminhamento. |
| Modo Sessão (10 ferramentas) | Só se a pessoa pedir; fora do bloco e do parágrafo de `instructions`. |
| Conhecimento aprovado e decisões | Fora do pacote de sessão. |
| Gates, varredura de segurança, SCA, juiz por modelo | Só na tela Qualidade. |
| Workflows Python e seus juízes | Só na interface; usam o modelo do usuário, não o da IDE. |
| Subagentes `code-reviewer` e `verifier` | Sem as ferramentas do Spock na lista de permissões (hipótese). |
| Mapa mental 3D | Só para a pessoa. |

## 5. Falhas de orquestração

1. **Ninguém decide por tarefa.** Não há um componente que escolha, pelo tipo e pelo risco, quais capacidades acionar. O Boot
   escolhe *uma capacidade por pedido* e a encaminha à tela.
2. **Três máquinas sem estado comum.** O Boot "encaminha", a tela inicia um workflow Python, o front monta um prompt para o
   agente. Seis stores de estado, sem um id que os una (L3, L12).
3. **Fechamento sem gancho.** O que deveria acontecer ao fim da tarefa (revisão, conferência, proposta de conhecimento) é
   instrução, e nenhum hook `Stop` (ou equivalente por agente) a transforma em ação.
4. **Contexto de abertura incompleto e frágil.** Falha em worktrees fora do projeto e some sem o launcher (R6, R11).
5. **Instrução e capacidade fora de sincronia.** O bloco gerado é texto escrito à mão em `HarnessComposition.cs:706-718`; o
   catálogo de ferramentas é outro arquivo. 24 das 35 ferramentas não estão no texto de `instructions`.
6. **Verificação dividida em duas metades que não se encontram.** O agente puxa a revisão determinística; a execução real
   de build/teste/lint exige a pessoa na tela. O agente não tem como pedir ao Spock que rode um gate já autorizado.
7. **`delivery_check` sem frescor e com `item` que não casa com revisão do MCP** (R9, R10).
8. **Confiança no texto "somente leitura".** A anotação `readOnlyHint` convive com gravações na pasta de dados do Spock.

## 6. Diferenças entre os agentes externos

| Capacidade | Claude Code | Codex | Cursor |
| --- | --- | --- | --- |
| Instrução persistente | `CLAUDE.md` (bloco) + 8 regras por caminho | `AGENTS.md` (mesmo bloco) | `.cursor/rules/spock.mdc` |
| Ferramentas MCP | Sim, com aprovação do servidor (hipótese) | Sim, em projeto confiável (só doc) | Sim, aprovação por ferramenta (só doc) |
| Hook de abertura | `SessionStart` | `SessionStart` | `sessionStart` (JSON) |
| Hook por prompt | `UserPromptSubmit` | `UserPromptSubmit` | **não existe** na IDE |
| Política de escrita e comandos | **`PreToolUse`** | não | não |
| Subagentes e skills de stack | 3 subagentes, 3 skills de stack | 1 skill | 1 skill |
| Estrutura de especificação (`.specs`) | sim | não | não |
| `Stop`/`PostToolUse` pelo Spock | não | não | não |
| Hook que chama ferramenta MCP (tipo `mcp_tool`) | existe na IDE, não usado | existe, não usado | não existe |
| Validado com a IDE real | não | não (a matriz diz "nunca rodou") | não (idem) |

Gemini tem só o registro do MCP (sem instrução, hook, regra ou Harness).

**O contrato é o mesmo** (as mesmas ferramentas, os mesmos esquemas), como pede o princípio de independência de
fornecedor. **A experiência não é a mesma**, porque as IDEs expõem eventos diferentes e o Spock usa só os de contexto.
