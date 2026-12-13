# Arquitetura-alvo da integração do Spock com agentes externos

> Proposta derivada do [diagnóstico](spock-integration-audit.md) e da [análise do fluxo](spock-execution-flow-analysis.md);
> o caminho de entrega está no [roadmap](spock-integration-roadmap.md). Data: 2026-12-10, commit `4c61e7a1`.
> É uma proposta: nada aqui foi implementado, e as decisões marcadas **(decisão do dono)** não são minhas.

## 1. O que a arquitetura precisa resolver (e só isso)

O Spock já tem quase todos os blocos. O que falta é fazer os blocos **trabalharem juntos numa tarefa** e **provar que
trabalharam**. As quatro lacunas que a arquitetura tem de fechar, em ordem:

1. **Provar com agente real** que a integração funciona (L1). Sem isso, qualquer desenho é palpite.
2. **Dar uma identidade à tarefa** que atravesse contexto, ferramentas, juízes e auditoria (L3).
3. **Transformar instrução em gancho** nos pontos certos (abrir, durante, encerrar) onde a IDE permitir (L2, L5).
4. **Deixar o agente pedir ao Spock** o que hoje só a pessoa pede: plano, impacto, verificação real (L4, L6, L9).

**Não é objetivo:** um orquestrador novo, um agente novo, um segundo catálogo, um motor de workflows, memória vetorial,
ou trocar o raciocínio do agente. "O agente externo raciocina e executa; o Spock amplia" continua valendo.

## 2. Princípios

- **Reaproveitar antes de criar.** Cada mudança estende um componente que já existe (tabela da seção 3). Nenhum serviço novo
  sem demonstrar a necessidade (as três exceções propostas estão justificadas na seção 4).
- **Compatível e aditivo.** Contratos públicos (35 ferramentas, esquemas em `contracts/schemas/mcp`) só ganham campos
  **opcionais**; nenhuma ferramenta muda de nome nem de significado. Versão de esquema sobe pelo mecanismo existente.
- **Adaptativo, não rígido.** O plano de verificação é função de sinais determinísticos da tarefa (tipo, risco, área tocada,
  tamanho), não uma sequência fixa de chamadas, e é **mínimo por padrão** (sem inflar custo).
- **O Spock não finge impor o que não impõe.** Onde a IDE não tem gancho, o texto continua sendo texto, e a medição mostra a
  adesão em vez de presumi-la.
- **Segurança e isolamento intactos.** O agente nunca ganha escrita no projeto por meio do Spock; o que altera algo continua
  por plano aprovado ou por autorização *prévia e presa a hash* dada pela pessoa.
- **Uma fonte da verdade por assunto.** O bloco de instruções, o `instructions` do MCP e os catálogos derivam do mesmo
  registro.

## 3. Componentes existentes e a mudança mínima em cada um

| Componente | Responsabilidade hoje | Mudança proposta | Contrato afetado |
| --- | --- | --- | --- |
| `McpServer` / `McpTool` | Servir ferramentas, auditar, redigir segredos | Gerar um `connectionId` por processo; carimbar em toda linha de auditoria; aceitar `trace` opcional | Campo opcional nas entradas; `_meta` nas saídas |
| `FileAuditLog` | Trilha append-only | Campos `traceId`, `connectionId`, `origin` (`mcp`/`ui`/`hook`); sem mudar o formato das linhas antigas | Linhas novas, antigas válidas |
| `BootService` / `CapabilityCatalog` | Interpretar pedido e rotear à tela | Nova ficha **`agent.task_brief`**, direta e de leitura, que devolve um *brief* ao agente (seção 5) em vez do encaminhamento | Nova capacidade; nada removido |
| `ContextEngine` | Compor pacotes por intenção | Reaproveitado como está para `development` e `investigation`; o brief **embute** o pacote com `focus` | Nenhum |
| `HarnessComposition` (bloco de instruções) | Texto escrito à mão | Gerar o bloco do catálogo de ferramentas (seção 6.4) | Texto gerado; hash do bloco muda |
| `SettingsMerger` e adaptadores de IDE | Gravar hooks de contexto e política | Acrescentar o hook de encerramento onde a IDE o oferece (seção 6.2) | `settings.json`/`hooks.json` |
| `CodeReviewService` | Revisão determinística | Gravar `origin`, `client`, `traceId` e a identidade da árvore (`HEAD` + hash do diff) na revisão | `ReviewRecord` (campos novos opcionais) |
| `DeliveryCheckTool` | Ler a última revisão | Comparar a identidade da árvore (frescor); aceitar a revisão mais recente do MCP quando `item` não casar; registrar qual revisão leu | Saída ganha `freshness` |
| `QualityGates` | Rodar build/teste/lint com a pessoa | Aceitar **autorização prévia presa a hash do comando** (seção 6.3) e expor `spock_quality_gates` ao agente | Nova ferramenta; `gatesApproved` deixa de ser booleano do cliente |
| `ProjectIndexSearch` / `graph.py` | Busca e relações | Ferramenta fina `spock_impact` sobre `graph.related`; resposta de busca com `endLine`, `score`, `channel` | Nova ferramenta; campos opcionais |
| `IdeDiagnosticsService` | Diagnóstico por IDE | Passa a medir **adesão** (seção 7) e a detectar servidor ausente | Tela existente |
| Subagentes do Harness | `code-reviewer`, `verifier` | Incluir as ferramentas do Spock na lista de permissões do arquivo gerado | Arquivos gerados |
| `ProjectTimeline` | Projeção de eventos | Incluir Boot, revisões e chamadas MCP | Tela existente |

## 4. Três peças novas, e por quê só essas

| Peça | Por que não dá para reaproveitar | Forma mínima |
| --- | --- | --- |
| **Identidade da tarefa** (`traceId`) | Nenhum dos seis stores tem id comum (`bootId`, `reviewId`, `deliveryId`, `runId`, `environment.json`, `localStorage`). | Um valor curto, gerado pelo Spock, carimbado nos registros existentes. Não é um novo store. |
| **Projeção do Execution Trace** | É uma *leitura* que junta o que já é gravado. | Função que monta o trace a partir de auditoria + registros existentes, filtrada por `traceId`. Sem tabela nova. |
| **Brief da tarefa para o agente** | Hoje só existe o encaminhamento à tela. | Uma ficha de capacidade no catálogo do Boot, que chama o `ContextEngine` e o Harness já existentes. |

Tudo o mais é extensão. Em particular, **não** se cria: um supervisor de agentes, um novo "workflow engine", outro catálogo
de capacidades, uma fila de tarefas, um serviço de memória, um segundo reconhecedor de intenção.

## 5. Contratos

### 5.1 Identidade e correlação

Três níveis, do mais robusto ao mais frágil, todos opcionais e combináveis:

1. **Sem cooperação do modelo (nível base).** O servidor MCP gera um `connectionId` ao subir (um processo `spock mcp` por
   sessão de agente) e o carimba em cada linha da auditoria. Os hooks gravam o `session_id` que a IDE manda. A junção é por
   projeto + cliente + janela de tempo. Funciona nas três IDEs; é heurística quando há duas sessões abertas ao mesmo tempo.
2. **Com id na mão do agente.** `spock_context_bootstrap` e `spock_boot` devolvem `traceId`; as demais ferramentas aceitam o
   argumento opcional `trace`. Depende de o modelo repassar, então é um reforço, não um requisito.
3. **Quando o Spock inicia o agente (caminho A).** O host Tauri já digita o comando do agente num terminal
   (`terminal/agent.rs`). Se ele definir `SPOCK_TRACE_ID` no ambiente desse processo, o servidor MCP e os hooks (processos
   filhos) o herdam e carimbam **sem depender do modelo**. *Hipótese a validar em INT-01:* que cada IDE repassa o ambiente aos
   hooks e ao servidor MCP.

### 5.2 Execution Trace (projeção)

Cadeia pedida: `Task → Boot → Context → Capabilities → Agents → Tools → Results → Judges → Evals → Evidence`. Cada nó já
tem um registro; o trace é o *índice* deles.

```jsonc
{
  "schema": "spock.trace.v1",
  "traceId": "tr-9f3a1c2e",
  "projectId": "p-…",                   // nunca o caminho local
  "origin": "ui | agent",               // quem iniciou a tarefa
  "client": "claude-code",              // autodeclarado, não verificado
  "openedAt": "…", "lastActivityAt": "…",
  "task":   { "kind": "bugfix|feature|refactor|investigation|security|other", "risk": "low|medium|high",
              "workItemRef": "APP-123 | null", "requestHash": "sha256" },       // sem o texto do pedido
  "boot":   [ { "bootId": "boot-…", "capability": "agent.task_brief", "outcome": "prepared", "ms": 310 } ],
  "context":[ { "deliveryId": "ctxd-…", "channel": "ide.hook|ide.mcp", "contextVersion": "ctx-…", "items": 13,
                "tokens": 1490, "freshness": "current|stale" } ],
  "capabilities": { "planned":  ["bootstrap.development","search","review","version_check"],
                    "executed": ["bootstrap.development","search","review"],
                    "skipped":  [ { "id": "version_check", "reason": "not_called" } ],
                    "unavailable": [ { "id": "iac_status", "reason": "no_iac" } ] },
  "agents": [ { "role": "code-reviewer", "source": "harness", "toolsAllowed": ["spock_review_changes"] } ],
  "tools":  [ { "tool": "search_project", "at": "…", "ms": 90, "outcome": "ok", "items": 5, "paths": ["…"] } ],
  "results":[ { "ref": "search_project#3", "classification": "inferred|approved", "stale": false } ],
  "judges": [ { "reviewId": "rev-…", "verdict": "rejected", "findings": 3, "notVerifiable": 11,
                "treeId": "HEAD+diffhash", "fresh": true } ],
  "evals":  [ { "id": "EV-HOOK-001", "status": "passed" } ],
  "evidence":[ { "kind": "review|gate|delivery|knowledge", "id": "…", "hash": "…" } ],
  "state": "open | verifying | delivered | abandoned",      // derivado, nunca editado
  "gaps":  [ "review_not_run_after_last_edit" ]              // o que faltou, calculado
}
```

Regras: **não grava** texto do pedido, trechos de código, achados com valor, credenciais nem caminhos locais (só ids,
contagens, hashes e caminhos relativos ao projeto, como a auditoria faz hoje); passa pelo `SecretScanner`; retenção igual à
dos registros de origem; `state` e `gaps` são **calculados**, não gravados.

### 5.3 Brief da tarefa (`agent.task_brief`)

É o que `spock_boot` devolve ao agente quando o pedido é de mudança, no lugar de "abra a tela". Continua só leitura e nível
0: **não executa nem altera nada**; entrega *o que o agente precisa saber e fazer*.

```jsonc
{
  "traceId": "tr-9f3a1c2e",
  "task": { "kind": "refactor", "risk": "medium", "signals": ["touches:runtime/Mariliz.Application", "layer:application"] },
  "context": { "package": "spock://project/<id>/context?intent=development&focus=…", "evidence": [ …5 trechos… ],
               "knowledge": [ …aprovado… ], "decisions": [ … ] },
  "constraints": [ "Node.js 22: não use API mais nova", "…regras do Harness aplicáveis (ids)…" ],
  "plan": { "steps": [ { "id": "impact", "tool": "spock_impact", "when": "before_edit", "why": "…" },
                       { "id": "tests", "tool": "spock_quality_gates", "args": { "gate": "test" }, "when": "before_done" },
                       { "id": "review", "tool": "spock_review_changes", "when": "before_done" },
                       { "id": "delivery", "tool": "spock_delivery_check", "when": "before_done" } ],
            "required": ["review"], "optional": ["delivery"] },
  "approvals": [ "o que altera o projeto continua por plano aprovado na tela" ],
  "limitations": [ "sem modelo configurado: plano deterministico" ]
}
```

O `plan.steps` sai de uma tabela **determinística**:

| Sinal da tarefa | Acrescenta ao plano mínimo (`review` + `version_check` quando mexe em manifesto) |
| --- | --- |
| Toca autenticação, segredo, upload, SQL, desserialização, IaC | `review` obrigatória + varredura de segurança + política de escrita |
| Toca vários módulos ou camadas | `spock_impact` antes de editar; `architecture_assessment` depois |
| Muda API pública ou contrato | `spock_impact` + `delivery_check` com critérios |
| Refatoração | `architecture_reference`, avaliação antes e depois |
| Investigação sem alteração | só contexto `investigation`; **nenhum** passo de verificação |
| Correção pequena (poucos arquivos, sem sinal de risco) | só o plano mínimo |

Os sinais saem do que já existe: o mapa estrutural (camadas, "quem usa"), o `ArchitectureAnalyzer`, as regras `QR-*`, o
perfil de tecnologias e o `focus`. Se um sinal não está disponível, entra em `limitations` em vez de ser inventado.

### 5.4 Autorização prévia de gates, presa a hash

Hoje `gatesApproved` é um booleano do cliente. Proposta: a pessoa, na tela Qualidade, **registra uma regra** "permitir que
agentes rodem o gate `test:backend`", com a **hash do comando montado pelo motor** (como já ocorre com as regras "sempre
permitir"). `spock_quality_gates(gate)`:

- recusa se não houver regra ou se a hash do comando atual divergir (resolve também o TOCTOU hipotético da lista);
- roda com o mesmo executor, timeout de 5 min e redação de saída de hoje;
- grava o resultado como evidência do trace e na revisão (`gate_passed`/`gate_failed`);
- nunca roda comando que o agente forneça.

**(decisão do dono)** se agentes podem disparar gates, e quais classes de comando entram. Sem essa decisão, o plano de
verificação cita o gate como "peça à pessoa", como hoje.

### 5.5 Frescor da conferência de entrega

`spock_delivery_check` passa a devolver `freshness`:

```jsonc
{ "review": "rev-…", "reviewedTree": "4c61e7a1+d41f…", "currentTree": "4c61e7a1+9b02…", "fresh": false,
  "advice": "Há alterações depois da revisão: chame spock_review_changes de novo." }
```

A identidade da árvore é `HEAD` + hash do diff da pasta de trabalho, o que o `GitChangeReader` já lê.

## 6. Ganchos por agente

### 6.1 O que cada IDE permite (da matriz de compatibilidade do repositório)

| Gancho | Claude Code | Codex | Cursor |
| --- | --- | --- | --- |
| Abertura com contexto | `SessionStart` | `SessionStart` | `sessionStart` |
| Por prompt com contexto | `UserPromptSubmit` | `UserPromptSubmit` | não |
| Hook que chama ferramenta MCP | `mcp_tool` | sim | não |
| Política antes de usar ferramenta | `PreToolUse` | a verificar | a verificar |
| Encerramento do turno | **a verificar** (a matriz não cobre) | **a verificar** | **a verificar** |

A coluna "encerramento" é a mais importante do desenho e a menos documentada no repositório; **verificá-la com cada IDE é o
primeiro passo do INT-05**.

### 6.2 Hook de encerramento (o gancho que falta)

Comportamento, onde a IDE oferecer um evento de fim de turno:

1. Lê `git` (mesma leitura de `spock_git_changes`). **Sem alteração desde a última verificação: não faz nada** (custo zero
   em conversa e em investigação).
2. Com alteração e sem revisão fresca: devolve ao modelo uma mensagem curta "chame `spock_review_changes`" (e, se o brief
   marcou, os gates). Isso transforma a instrução em *evento*.
3. Com revisão `rejected` em aberto: devolve os achados bloqueantes.
4. Nunca bloqueia a IDE além de uma volta; no máximo reabre o turno uma vez por revisão pendente (evita laço).

Onde a IDE **não** oferece o evento, o contrato continua sendo texto, e o INT-05 mede a adesão em vez de prometer.

### 6.3 Pontos de contato com a política

O hook de política hoje só existe no Claude Code. Para Codex e Cursor, o desenho **não promete equivalência**: usa o que a
IDE oferecer e registra a diferença na tela Agentes ("o que esta IDE impõe e o que apenas sugere"), em vez de a pessoa
descobrir por incidente.

### 6.4 Uma fonte para as instruções

O bloco do `CLAUDE.md`/`AGENTS.md`/`.mdc` e o texto de `instructions` do MCP passam a ser **gerados do mesmo registro** que
já anuncia as ferramentas (`McpCatalog`), com um campo curto "quando chamar" por ferramenta e uma marca `agentFacing` (as
internas, como `spock_context_deliveries`, ficam de fora de propósito). Um teste falha se uma ferramenta `agentFacing` não
aparecer no texto, o que fecha a deriva das 24 ferramentas omitidas hoje. O bloco ganha:

- "No início de uma tarefa: `spock_boot` com o pedido" (devolve o brief);
- `spock_context_bootstrap(intent=development, focus=…)` quando o brief não vier;
- `spock_knowledge_propose` ao fechar, só quando algo valeria lembrar.

Se o launcher `spock` não existir, o bloco **não** cita o servidor nem o hook (hoje cita, R6), ou o plano grava a configuração
com o caminho absoluto do executável e declara a dependência.

## 7. Observabilidade

### 7.1 Perguntas que uma execução tem de responder

| Pergunta | De onde sai |
| --- | --- |
| Quais recursos foram usados, e por quê? | `capabilities.planned/executed/skipped` do trace; o motivo vem das regras da tabela 5.3 |
| Que informação foi recuperada? | `context[]`, `tools[].paths`, `results[]` |
| Que agentes participaram? | `agents[]` (subagentes do Harness) e `client` |
| Que juízes avaliaram? | `judges[]` com `fresh` |
| Que validações rodaram? | `evidence[]` (revisão, gate, entrega) e `evals[]` |
| Quanto tempo cada etapa levou? | `ms` por ferramenta e por pacote de contexto |
| O que falhou ou não estava disponível? | `capabilities.unavailable`, `tools[].outcome`, `gaps[]` |

### 7.2 Métricas que medem contribuição, não volume

Nenhuma métrica é "número de ferramentas chamadas": isso premia o ruído.

| Métrica | Definição | Para que serve |
| --- | --- | --- |
| **Adesão ao plano** | Passos `required` executados antes do fim / passos `required` do plano | Mostra se o gancho funciona |
| **Revisão fresca no fim** | Tarefas com alteração que terminaram com revisão fresca / tarefas com alteração | O número mais direto de qualidade do processo |
| **Defeitos pegos antes da entrega** | Achados confirmados da revisão corrigidos antes da assinatura, por tarefa | Valor entregue pelo juiz independente |
| **Utilidade da evidência** | Arquivos devolvidos pela busca que depois entram no diff / arquivos devolvidos | Aproximação de relevância sem ler o modelo |
| **Tempo até o primeiro contexto útil** | Abertura → primeira evidência entregue | Custo para o agente |
| **Taxa de `stale` e de falha** | Respostas com `stale` e erros por ferramenta | Saúde do índice e da conexão |
| **Intervenção humana** | Aprovações, recusas e correções da pessoa por tarefa | Confiança |
| **Custo de contexto** | Tokens entregues por tarefa, por canal | Evita inflar |

**Prova de valor (A/B).** O mesmo conjunto de tarefas, com e sem Spock, por agente real, medindo tempo, arquivos lidos,
defeitos achados na revisão e retrabalho. É o único jeito de responder "o Spock amplifica?" (INT-00). Nenhuma das métricas
acima o substitui.

### 7.3 O que fica fora do trace (privacidade e segurança)

Texto do pedido, código, corpo de achados, valores de segredo, caminhos absolutos, credenciais, identidade de pessoas.
Entram: ids, contagens, hashes, caminhos relativos ao projeto, nomes de ferramenta, tempos e desfecho. Retenção: a dos
registros de origem; a auditoria hoje não rotaciona (L-colateral), e passa a ter política de retenção antes de ganhar campos.

## 8. Fluxo recomendado

```text
SessionStart (hook)   ─► contexto de abertura + traceId (se houver) + "comece com spock_boot"
agente                ─► spock_boot(pedido)        ► brief: tipo, risco, contexto com foco, restrições, plano mínimo
                         └ sem brief (versão antiga/erro): bootstrap(development, focus)  ► degrada, não falha
durante o trabalho    ─► search_project / spock_impact / decisions  (pull; hook por prompt avisa o que mudou)
                         PreToolUse (Claude Code): política de escrita e comandos
antes de editar       ─► (se o plano pedir) spock_impact do arquivo
fim do turno (hook)   ─► se houve alteração sem revisão fresca: lembra review_changes (e gates, se o plano pedir)
agente                ─► spock_review_changes ─► corrige o que bloqueia ─► spock_delivery_check (com frescor)
agente                ─► spock_knowledge_propose (só se valer lembrar)  ► candidato; a pessoa aprova na tela
pessoa                ─► assina a entrega na tela Qualidade (como hoje)
Spock                 ─► monta o Execution Trace da tarefa; mostra lacunas e adesão
```

Em investigação ou conversa, o plano é vazio e o fluxo para na linha 3: **nenhuma chamada a mais**.

## 9. Delegação, checkpoints e retomada

- **Delegação entre agentes.** Sem mecanismo novo: os subagentes do Harness (`code-reviewer`, `verifier`) já existem; a
  mudança é dar-lhes as ferramentas do Spock na lista de permissões e fazer o brief dizer quando usá-los. A independência
  autor/revisor, hoje não verificada, passa a ser registrada (`client` do revisor diferente do autor) mas **não** exigida.
- **Checkpoint da implementação.** O ponto de recuperação é a **identidade da árvore** (`HEAD` + hash do diff) mais o trace.
  Retomar é chamar `bootstrap(intent=delivery|investigation)`, que já traz a última revisão e as pendências; o brief lista
  o que falta (`gaps`). Não se cria máquina de estados de tarefa: o `state` do trace é derivado.
- **Falhas.** Servidor MCP ausente ou parado passa a aparecer como diagnóstico acionável na primeira sessão (hoje só como
  `never-seen` após 14 dias); a falta do launcher aparece na tela Agentes como `no-connection`, com o conserto (o bloco da equipe não muda), e o hook SessionStart / `additional_context` antepõe o mesmo aviso na abertura.

## 10. Atualização do conhecimento do projeto

- **Continua:** só a pessoa aprova conhecimento; o agente só propõe (limite de 20 pendentes, âncora existente, sem segredo).
- **Muda:** ao fechar a revisão, achados repetidos já viram candidatos (`ReviewRepeatProposer`); o brief passa a lembrar de
  propor quando o trace tem decisão de arquitetura ou correção de causa raiz. Lições gerais **não** ganham um serviço:
  continuam sendo conhecimento aprovado (`known-problem`, `convention`), entregue no pacote de sessão (`development`).
- **Mede:** conhecimento proposto que foi aprovado, e que depois apareceu em evidência de outra tarefa.

## 11. O que não será feito

| Tentação | Por que não |
| --- | --- |
| Reescrever o `IntentRecognizer` ou juntar os dois reconhecedores agora | Resolve duplicação interna, não a lacuna do agente. Fica no backlog de saúde. |
| Embeddings ou vetor | A decisão registrada (PB-8) vale; o ganho medido não separa do acaso. |
| Fazer o Spock rodar o agente (supervisão) | Muda o modelo de confiança e o custo; os ganchos resolvem o essencial. |
| Um "orquestrador de agentes" | O agente decide o raciocínio; o Spock fornece plano, contexto e verificação. |
| Estado de tarefa persistido e editável | Cria uma segunda fonte da verdade; o estado derivado do trace basta. |
| Telemetria externa da tarefa | Violaria a política de dados do produto (ADR-0012). |
| Tornar obrigatório o que a IDE não consegue impor | Prometeria o que não se cumpre; mede-se a adesão. |

## 12. Mapa de aceitação da arquitetura

A arquitetura está pronta quando, **numa rodada com agente real em cada IDE**:

1. Uma tarefa com alteração termina com revisão fresca em ≥ 90% das execuções onde a IDE oferece o gancho de encerramento, e
   o `gaps` do trace mostra as demais.
2. Todo registro de auditoria da tarefa carrega o mesmo `traceId` (nível 1 sem cooperação, nível 3 no caminho A).
3. `spock_boot` devolve um brief utilizável para bug, funcionalidade, refatoração, investigação e segurança, com planos
   diferentes entre si.
4. Em investigação, o número de chamadas ao Spock é o mínimo (contexto e busca).
5. Não há regressão de segurança: nenhuma ferramenta nova altera o projeto; gates só rodam com regra prévia presa a hash.
6. A tela Agentes diz, por IDE, o que é imposto e o que é sugestão, com a adesão medida.
