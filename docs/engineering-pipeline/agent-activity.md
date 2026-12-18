# Acompanhar o agente que roda fora do aplicativo

> Estado em 2026-12-18. Em PR, sem merge. Fala de um problema real: o agente que implementa a tarefa (Claude Code em modo
> headless, IDE, Cursor, Codex, um script) roda **fora** do Spock. O aplicativo não o inicia, não o ouve e, até aqui, só
> reconhecia o PR depois de sincronizado e depois de a pessoa ter clicado em "Implementar com o agente" naquele computador.
> Resultado: a Execução deixava "Implementação" e "Entrega (PR)" como "próximas" mesmo com o agente já trabalhando, e a pessoa
> concluía que "o Spock não fez nada".

## O que mudou

O motor passa a **ver** a implementação da tarefa a partir do que ele controla, sem exigir clique nenhum, e a tela mostra esse
estado em vez de depender da memória do navegador.

### 1. O registro (`agent-run.json`)

Ao lado do `environment.json` do ambiente da tarefa (`<pasta de dados>/tasks/<slug>-<hash>/`), o motor guarda o que o agente
declarou e o que o Spock viu passar: início, último sinal, fim, fase, nome do agente, uma frase, número e endereço do PR que o
agente informou e até 20 marcos (os mais recentes). Só existe para ambientes que o Spock criou (têm `environment.json`).

Três fontes alimentam o "último sinal de vida":

| Fonte | O que conta | Como entra |
| --- | --- | --- |
| Aviso do agente | `spock_task_progress` (ferramenta MCP, barata) | `phase`: `started`, `progress`, `done`, `failed`, `blocked`, com uma frase e, ao terminar, `prNumber` e `prUrl` |
| Chamada MCP | qualquer ferramenta `spock_*` chamada por um servidor MCP cuja pasta de trabalho está dentro do ambiente da tarefa | batimento automático (no máximo um a cada 10 s), sem nota; cria o registro na primeira chamada e depois só renova o sinal |
| Git | data do último commit da branch e a hora de alteração do arquivo não commitado mais recente | lido na hora, nunca gravado |

O batimento nunca reabre um trabalho que o agente já declarou terminado; só um aviso `started` ou `progress` reabre. A nota é
sempre uma linha curta; texto com segredo (`SecretScanner`) é recusado e nada é gravado.

### 2. A leitura (`taskenv.agent`)

Método do canal da pessoa (`MethodRoles.Person`), só leitura. Devolve o estado que a tela mostra:

| `status` | Quando |
| --- | --- |
| `none` | ambiente pronto, nenhum sinal, nenhum commit, nenhuma alteração, nenhum PR |
| `working` | há sinal ou trabalho nos últimos 20 minutos (`stallAfterMinutes`) e o agente não declarou fim |
| `stalled` | houve trabalho, mas o último sinal (aviso, chamada MCP, commit ou alteração) tem mais de 20 minutos e nada disse que acabou |
| `completed` | o agente declarou `done`, ou o PR da branch foi achado |
| `failed` / `blocked` | o agente declarou. **Um PR achado vale mais do que uma falha declarada** |

Junto vão: o trabalho que o git mostra (`commitsAhead`, `head`, `lastCommitAt`, `uncommittedFiles`), a base da tarefa e se ela é
empilhada, o PR e `limitations` (o que o Spock não vê). Os commits são contados contra o `BaseCommit` do ambiente (ou `Base`),
nunca contra a branch principal por suposição: numa tarefa empilhada só entram os commits da própria tarefa.

**PR, em ordem:** (1) PR já sincronizado pela branch de origem (qualquer estado; aberto ou rascunho vence mesclado, que vence
fechado; depois o mais recente), (2) busca ao vivo do PR aberto da branch pelo provedor ligado ao projeto, (3) o PR que o agente
informou (`state: declared`, o provedor ainda não confirmou). A base do PR é devolvida como veio: num PR empilhado ela é a
branch de outra tarefa, e a tela diz isso.

Falha ao falar com o provedor não derruba a leitura: entra em `limitations` ("Não consegui perguntar ao provedor...") e o que o
git mostra continua valendo.

### 3. A tela

A Execução (`#/execucao/<run>`) passa a perguntar `taskenv.agent` assim que a análise termina: a cada 15 s com o agente
trabalhando, a cada minuto nos demais estados em que ainda pode mudar, e nunca depois de o PR ser confirmado ou de uma falha
que pede a pessoa. Falhar ao perguntar não apaga o que a tela já sabia.

- **Etapas:** "Implementação em andamento", "Implementação concluída", "Implementação precisa de atenção" e "Entrega: PR aberto".
- **Fraseado:** sempre pelo estado do motor; parado diz "precisa de atenção" e lista as causas possíveis sem acusar o agente;
  falha e bloqueio trazem a frase do próprio agente. Nada promete retomada.
- **Gestos:** com o agente visto, "Implementar com o agente" some e o gesto vira "Ver o pedido ao agente" e "Procurar o PR".
- **PR empilhado:** chip "Empilhado sobre <branch>" e aviso de que o PR só entra depois do PR de baixo; o merge é sempre da pessoa.
- **Sem agente, ou motor anterior:** a tela se comporta como antes.

### 4. O pedido ao agente

O texto que a pessoa copia (e o que o launcher entrega) ganhou a seção "AVISE O ANDAMENTO": chamar `spock_task_progress` ao
começar, nos marcos, ao terminar (com PR) e ao falhar ou parar. A mesma orientação vai nas instruções do servidor MCP
(`McpToolGuide`), que chegam a qualquer agente conectado, inclusive os que não receberam o pedido pela tela.

## O que **não** foi feito, de propósito

- **O hook de política do Harness (`mariliz-policy.py`) não foi alterado.** Ele é documentado como somente leitura e travado por
  hash no catálogo e em `harness.json`, e outra frente mexe no lançador dele. O sinal de vida vem do MCP e do git, que o Spock
  já controla. Se o agente não usa o MCP do Spock nem avisa, só o git (commits e arquivos alterados) e o PR aparecem.
- **Não há botão "Rodar o agente aqui"** (iniciar o Claude Code da pessoa na pasta do ambiente, com consentimento, orçamento
  visível e cancelamento). É um recurso de execução de processo e de custo, que pede decisão própria; ficou como próximo passo
  no [ROADMAP](../ROADMAP.md).
- A lista de execuções, o Início e o ciclo completo ainda não mostram o estado do agente; só a tela da Execução.
- O Spock não vê dentro do agente. "Concluído" é o que o agente avisou ou o PR que existe, não uma prova de que o código está certo:
  quem confere é o gate de entrega e a revisão de código, como antes.

## Onde está

| Peça | Arquivo |
| --- | --- |
| Regras (estados, janela de 20 min, marcos, segredo) | `runtime/Mariliz.Application/TaskEnvironments/AgentActivity.cs` |
| Leitura de git e PR, gravação atômica | `.../TaskEnvironments/AgentActivityService.cs` |
| Fonte do PR (sincronizado, ao vivo, declarado) | `.../TaskEnvironments/AgentPullRequestSources.cs` |
| Batimento automático por chamada MCP | `.../TaskEnvironments/AgentHeartbeat.cs`, `McpDispatcher` (`onCall`), `McpEntry` |
| Ferramenta MCP | `.../Mcp/TaskProgressTool.cs` (`spock_task_progress`, contrato em `contracts/schemas/mcp/`) |
| Método do protocolo | `taskenv.agent` (`ProtocolMethods`, `MethodRoles`, `TaskEnvironmentRequestHandler`, lista do host Tauri e do cliente) |
| Interface | `desktop/ui/src/features/execution/` (`hooks/use-task-agent.ts`, `domain/run-guide.ts`, `execution-page.tsx`) |
| Contrato | `contracts/fixtures/taskenv/agent.json` e `agentActivitySchema` |

## Provado e não provado

Provado em teste: cada estado (sem agente, trabalhando, parado, concluído sem PR, concluído com PR empilhado, falha, bloqueado),
git real com ambiente real (commits, alterações, base empilhada), a ferramenta MCP pelo servidor de verdade, o contrato do
método contra o Zod da interface e a tela por estado.

**Não provado:** a tela no aplicativo aberto, uma rodada real com Claude Code headless chamando `spock_task_progress`, o PR achado
pelo GitHub real (só com provedor falso), Linux e macOS.
