# Handoff da implementação para o QA (EP-9)

> **Estado: implementado no motor e na tela (2026-12-12). Git, worktree, arquivos de modelo, leitor de rotas e um Edge de verdade foram usados nos
> testes; nunca com um projeto real de cliente, e a tela não foi vista no app real.** O que está provado e o que não está: §9.

Quando o agente termina de implementar uma tarefa que mexe em interface, o Spock lê a worktree da tarefa e monta a passagem para o QA: quais telas a
mudança toca, o que vale testar, qual ambiente usar e o que esse ambiente precisa. O resultado é um **rascunho** que a pessoa revisa e aprova pelo
fluxo que já existe na avaliação do sistema. **Nada roda sem a aprovação dela e nada é publicado no PR** (isso é o EP-12).

## 1. O fluxo

```text
Execução (agente já recebeu a tarefa)
  └─ cartão "Implementação concluída…" ── quality.handoff.prepare(projectId, branch)
        1. worktree da tarefa existe?          (TaskEnvironmentService, só leitura)
        2. git read-only: base...HEAD          (GitChangeReader; a base é a gravada ao criar a worktree)
        3. arquivos de modelo → variáveis      (só nomes; EnvironmentTemplateReader)
        4. há frontend? o diff tocou interface?
        5. mapa de rotas da worktree           (mesmo leitor da avaliação; RegressionSelector)
        6. critérios do ticket + do pedido     (ItemCriteriaReader, sem modelo)
        7. QaHandoff (hash do conteúdo) ──► gravado por branch ──► artefato "qa_handoff" na tarefa (tipo + hash, nunca o conteúdo)
  └─ "Abrir no QA" ── Avaliações: formulário já preenchido (ambiente + rascunho do plano)
        8. a pessoa confere o endereço, cria a avaliação, o plano entra como rascunho
        9. a pessoa revisa e APROVA o plano (hash) ── só então executa (Playwright/Edge)
       10. "Ligar o relatório do QA à tarefa" ── quality.handoff.report ──► artefato "qa_report" (hash do relatório + id da avaliação/execução)
```

Reaproveita, sem alterar: `RegressionSelector` (já era uma função pura sobre itens e arquivos alterados), `EnvironmentPolicy`/`EnvironmentChecker`, o plano
e a aprovação por hash (`quality.assessment.plan.set`, `quality.assessment.run`), as credenciais por avaliação em memória e o registro da tarefa do EP-7.

## 2. Detectado × sugerido × aprovado

| O quê | Origem | Quem decide |
| --- | --- | --- |
| Arquivos alterados, se tocam interface | **Detectado**: git da worktree, `base...HEAD`, por extensão e pasta de pacote de interface | — |
| Telas afetadas | **Detectado**: o mapa de rotas da worktree cruzado com o diff (`direct` = a declaração da tela ou o componente dela mudou; `related` = arquivo comum) | — |
| Jornadas | **Derivado**: as telas agrupadas pelo primeiro trecho do caminho. É contagem de rota, **não** conhecimento do fluxo de negócio | — |
| Cenário de critério | **Sugerido**: o texto do critério de aceite do ticket sincronizado ou do pedido ao agente, com a origem escrita. **Não é executável**: o Spock não o transforma em passos | A pessoa escreve os passos |
| Cenário de rota | **Sugerido**: "abrir a tela e conferir que carrega sem erro no console". É o único que entra no rascunho do plano | A pessoa revisa |
| Ambiente recomendado, endereço provável | **Sugerido**: local por padrão (só ele roda o código da worktree); a porta vem dos arquivos de configuração | A pessoa confere |
| Plano de testes | **Rascunho** | **A pessoa aprova (hash)**; sem aprovação nada executa |

Nenhum modelo é chamado em nenhum passo.

## 3. Métodos do protocolo

Só a interface os chama (não entram no catálogo do Boot nem no MCP). Contrato em `contracts/fixtures/golden/quality-handoff.json` e
`quality-handoff-environment.json`; schema do cliente em `desktop/ui/src/shared/schema/qa-handoff.ts`.

| Método | O que faz | Escreve? |
| --- | --- | --- |
| `quality.handoff.prepare` (`projectId`; `taskId`, `key` ou `branch`; `base` opcional) | Calcula e devolve o handoff; grava por branch; registra o artefato `qa_handoff` se a branch pertence a uma tarefa do ciclo | Só o registro do handoff e o artefato da tarefa |
| `quality.handoff.get` | O último handoff gravado, sem recalcular (`null` se ainda não foi preparado) | Não |
| `quality.handoff.environment` (`remote` opcional) | Prontidão do ambiente local e, se pedido, a política e a resposta de um ambiente remoto | Não |
| `quality.handoff.report` (`projectId`, `assessmentId`, `taskId` ou `key`) | Liga o relatório da última execução à tarefa (hash e referência) | Só o artefato da tarefa |

Erros estruturados: `HANDOFF_NO_WORKTREE`, `HANDOFF_NO_BRANCH`, `HANDOFF_NO_BASE`, `HANDOFF_NO_REPORT`, `HANDOFF_TASK_REQUIRED`, mais os da política de rede
e de parâmetros. Todos entram na varredura `ProtocolSweepTests`.

## 4. Variáveis de ambiente e credenciais

- **Só estes arquivos são lidos**: `.env.example`, `.env.sample`, `.env.template`, `.env.dist` (e o sufixo equivalente), `appsettings*.json` (só os de modelo
  e desenvolvimento), `docker-compose*.yml`, `package.json`, `launchSettings.json`, `vite.config.*` e `*.csproj`. O `.env` verdadeiro **nunca é aberto**: só se
  consulta se ele existe ao lado do modelo, para o checklist. Há teste que registra cada arquivo aberto e prova isso.
- **Só os nomes saem.** O valor de exemplo é lido apenas para decidir se a variável "pede valor" (placeholder ou vazio) e é descartado. Provado: um valor
  sentinela no modelo e outro no `.env` verdadeiro não aparecem no resultado, nos arquivos gravados nem em erro (também com modelo ilegível).
- **Segredo por nome**: nomes com token, secret, key, password, senha etc. saem marcados `secret`. É uma heurística: uma variável de segredo com nome neutro não é marcada.
- **Credenciais**: o handoff só **diz** quando a tela tem login ou há variável de autenticação. O usuário e a senha entram **na avaliação** (campos já existentes,
  só na memória do motor, nunca em disco nem em log). **Limite declarado:** o mecanismo existente é um par usuário/senha por avaliação; o Spock **não coleta
  valores de variáveis de ambiente arbitrárias**: quem preenche o `.env` é a pessoa, na máquina dela.

## 5. Ambiente

**Local (leitura).** O checklist confere: worktree existe, modelos lidos, dependências instaladas (`node_modules`, `obj/project.assets.json`), comando de
iniciar, porta declarada, serviço externo declarado (banco, fila…) e `.env` ao lado do modelo. Serviço no ar e porta livre **não são provados** (`not_verified`).
**O Spock não instala dependência, não sobe serviço e não inicia a aplicação**: o QA existente só confere uma URL já no ar, e não há hoje um mecanismo de subir a
aplicação sob teste. Fazer isso exigiria autorização explícita da pessoa (como `QualityGates`) e é um passo futuro.

**Remoto.** `quality.handoff.environment` com `remote` passa primeiro pela `EnvironmentPolicy` do QA: produção, rede interna sem autorização, origem fora da
lista, endereço com consulta ou credencial embutida são **recusados antes de qualquer conexão**. Só depois a `EnvironmentChecker` confere a disponibilidade. O endereço
recusado volta sem a consulta (`?token=…`).

## 6. Na tarefa do ciclo (EP-7)

O catálogo `pipeline.steps.v1` tem 16 passos e **nenhum de QA**, e o vocabulário de artefatos é fechado (um passo produtor por tipo). Para não mudar o catálogo, os tipos
`qa_handoff` e `qa_report` são **artefatos auxiliares** presos ao passo da implementação (`PipelineAttachments`): não destravam nem bloqueiam passo nenhum; repetir o mesmo
conteúdo não duplica; um conteúdo novo substitui o anterior; reabrir a implementação os substitui; passo dispensado recusa com o motivo. Só tipo, hash, referência
(`branch` ou `assessmentId/runId`) e fatos curtos (`frontend`, `screens`, `result`, `pr`…) entram. O texto do relatório fica na avaliação.

O item `handoff_not_recorded` do rastro da tarefa trata da passagem **ao agente**, não ao QA; não foi alterado. Quando o catálogo ganhar um passo de QA (v2), estes
tipos viram saída dele.

## 7. Na tela

- **Execução**: cartão "Implementação concluída. A alteração envolve fluxos de interface que precisam de validação", depois que a tarefa foi levada ao agente. Mostra telas
  afetadas, jornadas, cenários (com a origem), ambiente recomendado, variáveis (só nomes), credencial e dados de teste, prontidão e **"O que o Spock não provou"**. Carregando,
  erro (com "Tentar de novo") e vazio têm estado próprio; sem worktree ou sem interface alterada o cartão não aparece.
- **"Abrir no QA"**: navega para Avaliações com o ambiente e o rascunho no estado da navegação; a tela abre no formulário com o painel "Avaliação da tarefa" já preenchido
  (o formulário manual continua logo abaixo). Criar guarda o rascunho do plano; se o motor o recusar, a tela diz o motivo e deixa abrir a avaliação.
- **"Ligar o relatório do QA à tarefa"**: só aparece para a avaliação criada a partir do cartão (a lembrança fica neste computador).

## 8. Onde está o código

| Parte | Onde |
| --- | --- |
| Detecção, descoberta, prontidão, serviço, contrato | `runtime/Mariliz.Application/Quality/Handoff/` |
| Artefatos auxiliares da tarefa | `runtime/Mariliz.Application/Pipeline/PipelineAttachments.cs` |
| Registro por branch | `runtime/Mariliz.Infrastructure/Pipeline/FileHandoffStore.cs` |
| Protocolo | `QualityHandoffRequestHandler.cs`, `ProtocolMethods`, `ProtocolDeadlines`, `EngineSession`, `protocol.rs`, `engine-client.ts` |
| Tela | `desktop/ui/src/features/qa-handoff/` (um ponto de montagem em `execution-page.tsx` e um em `assessments-workspace.tsx`) |

## 9. O que está provado e o que não está

**Provado (testes automatizados):**

- Git, worktree e arquivos de modelo **reais** (repositório temporário, `git` do sistema, worktree criada pelo `TaskEnvironmentService`): mudança numa tela do frontend vira a rota afetada
  com arquivo e linha; sem frontend não há tela nem jornada; sem leitor de rotas há "sem mapa" com o motivo; alteração sem commit é dita; base inválida é recusada.
- Descoberta de variáveis: só nomes, marca de segredo, nenhum valor (nem de modelo, nem do `.env` verdadeiro) em resultado, arquivo gravado ou erro; o `.env` nunca é aberto.
- Prontidão: dependência ausente apontada sem instalar nada; serviço externo fica "não verificado".
- Política do ambiente remoto: produção, endereço privado sem autorização e endereço com consulta recusados antes de qualquer conexão.
- Tarefa do ciclo: artefato por hash, sem duplicar, substituição por conteúdo novo, relatório ligado por hash e referência (sem o texto).
- **De ponta a ponta com o Edge de verdade**: o rascunho do handoff, aprovado pelo mesmo caminho de qualquer plano, abre a tela contra a aplicação de exemplo e passa; o
  relatório liga à tarefa. (Windows, Edge; pulado onde isso não existe.)
- Protocolo: golden fixtures, paridade com `protocol.rs`/`engine-client.ts`, `ProtocolSweepTests`; tela com vitest (estados, acessibilidade, "Abrir no QA", criação da avaliação).

**Não provado:**

- **Nada foi visto no app real** (Tauri). O cartão e o painel foram vistos só num preview temporário do Vite (a resposta real do motor gravada na fixture, tema do app, sem motor ligado) e em teste de componente; a navegação "Abrir no QA" entre as telas só foi provada em teste, não clicada.
- Nenhum projeto real de cliente. O leitor de rotas cobre React Router e ASP.NET; rotas por arquivo (Next.js, Remix) e rotas por convenção ficam fora do mapa, e a tela afetada não é apontada (o cartão diz "sem tela" em vez de inventar).
- Subir a aplicação, instalar dependência e subir serviço **não existem**; portanto "o ambiente local funciona" nunca é afirmado.
- Jornada é agrupamento de rota, não fluxo de negócio; cenário de critério é texto, não passos.
- Valores de variáveis arbitrárias não são coletados (limite do mecanismo de credenciais atual).
- Ambiente remoto: só a política e a conferência de disponibilidade; o código publicado lá não é provado ser o da branch.
- Linux e macOS; Chrome sem Edge.
- Publicar evidência no PR ou comentar no ticket (EP-12); gravar vídeo ou imagem; várias tarefas ao mesmo tempo.
