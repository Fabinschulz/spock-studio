# Auditoria: descoberta de repositório e preparação do ambiente de uma tarefa

> Commit de partida `d3b08bcc`, 2026-12-11. Todo fato abaixo vem de código ou de teste que roda; o que é hipótese está dito.
> Parte da [auditoria de integração](../integration-audit/README.md) (etapa 1 do fluxo: abertura do pedido) e a aprofunda
> num ponto só: **de onde vem o repositório em que o agente vai trabalhar**.

## 1. Resposta curta

O Spock **já isola uma tarefa numa worktree**, mas só se a pessoa já abriu o projeto pelo diálogo de pastas. Tudo que vem
antes (achar o projeto, achar o repositório, escolher e atualizar a branch-base) e tudo que vem depois da criação da
worktree (limpar, retomar, provar que o original não mudou) ou não existe ou é feito à mão. O motor **nunca** executa
`git fetch`, `git clone`, `git ls-remote` nem `git push`, e o conector do GitHub **não lista repositórios**.

| Pergunta do pedido | Resposta hoje | Evidência |
| --- | --- | --- |
| Onde o projeto é identificado? | Só por pasta autorizada no diálogo nativo; o id é `p-` + SHA-256 do caminho | `WorkspaceAuthorizer.cs:9`, `:116` |
| Como descobre o diretório local? | Não descobre: recebe da pessoa (diálogo) ou da lista de recentes, que o host guarda (máx. 6) | `commands/projects.rs`, `recents.rs:19` |
| Existe Project Registry? | Dois, ambos de **caminhos**, nenhum de repositórios: `IWorkspaceRegistry` (id→pasta, motor) e `RecentStore` (host). O `Registry/` do motor é de **conhecimento** | `IWorkspaceRegistry.cs`; `KnowledgeRegistryService.cs` |
| Valida que é repositório git? | Sim, no momento de preparar (`rev-parse --is-inside-work-tree`) e na leitura do retrato; **não** ao autorizar | `TaskEnvironmentService.cs:81`; `GitRepositoryReader.cs:41` |
| Identifica o remote? | Só indiretamente: `ProjectIdentityReader` lê `.git/config` para extrair nomes. Não há `remote get-url`, nem o remote chega ao contrato | `ProjectIdentity.cs:67,106` |
| Identifica a branch atual? | Sim (`GitSnapshot.Branch`, `Detached`) | `GitRepositoryReader.cs:104` |
| Sabe se está atualizado? | **Só o que o repositório local já sabe**: o retrato diz "nada é buscado do servidor" | `GitRepositoryReader.cs:97` |
| Detecta alteração não commitada? | Sim (`GitTreeState`: staged, modified, untracked, conflicted) | `GitSnapshot.cs:19` |
| Como usa o GitHub? | Issues e PRs de **um** repositório já vinculado; o token vem do cofre ou de `gh auth token`. Sem listar repositórios, sem clonar | `GitHubConnector.cs:58`; `CliCredentialReader.cs` |
| Clona? Gerencia workspace temporário? | **Não.** Só worktree de um projeto já local | busca por `clone`, `fetch`, `ls-remote`: nenhum uso em `runtime/` |
| Como o ambiente chega ao agente? | Texto `pedido-ao-agente.md` ao lado da worktree + o host digita `claude "Leia ../pedido-ao-agente.md…"` no terminal | `TaskEnvironmentService.cs:106`; [fluxo](../integration-audit/spock-execution-flow-analysis.md) §1 |

## 2. O que existe e funciona (reaproveitar)

Comprovado por `TaskEnvironmentTests` (git real, não dublê) e por leitura.

1. **`TaskEnvironmentService`**: cria `git worktree add -b spock/<tipo>/<CHAVE-N>-<slug> <dados>/tasks/<slug>-<hash>/worktree <base>` com hooks
   desligados, pasta curta (limite de 259 caracteres no Windows), idempotente (repetir devolve a mesma e só regrava o pedido),
   recusa pasta ocupada por terceiros sem apagar, recusa branch já aberta em outra pasta. Fingerprint da pasta do projeto
   igual antes e depois (teste `Prepara_a_worktree_fora_do_projeto…`).
2. **`GitRepositoryReader`**: retrato só de leitura (branch, árvore, upstream à frente/atrás, worktrees) sobre **cópia do
   índice**, sem travar nada. Reutilizável como pré-condição.
3. **`GitChangeReader.Env/Prefix`**: `GIT_TERMINAL_PROMPT=0`, sem paginador, sem fsmonitor. É o ambiente seguro de todo comando git.
4. **`IProcessRunner`**: sem shell, executável e argumentos separados, `Environment` e `InheritedSecrets` por chamada
   (o segredo vai por variável de ambiente, não por argumento).
5. **`ICliCredentialReader`** (`gh auth token`): leva o token do login do `gh` sem guardá-lo.
6. **`ProjectHarnessDetector`**: lê o Harness de qualquer pasta; serve para dizer se a base tem Harness.
7. **`StableProjectId`** (`project.id` no `spock.yaml`): clone e worktree do mesmo repositório são reconhecidos como o mesmo
   projeto pelo MCP (`McpProjectResolver.cs:7`).

## 3. Lacunas e riscos (comprovados)

| # | Lacuna | Prova | Risco |
| --- | --- | --- | --- |
| D1 | **A base da tarefa não segue a regra `develop` → `master` → `main`.** `BaseRefAsync` usa `origin/HEAD`, depois `main`, `master`, e por último `HEAD` (a branch aberta, que é justamente o que não se deve presumir) | `TaskEnvironmentService.cs:181-190` | PR contra a branch errada; trabalho partindo de uma feature aberta |
| D2 | **Nunca consulta o remoto.** A base é o que está no disco, possivelmente semanas atrás; nada diz "atrasada" | nenhum `fetch` no motor | Conflito só no PR; agente trabalha em código velho |
| D3 | **Sem clone.** Quem não tem o repositório local precisa clonar à mão e autorizar a pasta | ausência | Quebra a promessa de delegar sem gerir Git |
| D4 | **Sem lista de repositórios do GitHub nem busca por URL.** `Resource` é um texto `dono/repositório` digitado | `GitHubConnector.cs:22` | Nenhuma descoberta; erro de digitação |
| D5 | **Sem descoberta local por associação.** Não liga tarefa → repositório (a fonte vinculada tem `dono/repo`, o projeto tem `.git/config`) | `ProjectIdentity.cs` só usa para conferir promoção | A pessoa escolhe a pasta toda vez |
| D6 | **Registro da worktree é pobre**: guarda `Branch`, `Base` (texto), `PreparedAt`. Sem commit-base, sem URL, sem tipo, sem id de workspace | `TaskEnvironmentService.cs:52` | Não dá para detectar base mudada, nem listar, nem limpar com critério |
| D7 | **Sem ciclo de vida**: nada lista, retoma por critério, limpa ou descarta; worktree abandonada fica para sempre na pasta de dados | ausência | Disco e `.git/worktrees` crescem; descarte à mão pode perder trabalho |
| D8 | **Conflito de atualização inexistente**: como nunca atualiza, nunca decide o que fazer com base local à frente do remoto ou divergente | ausência | Ao incluir `fetch`, criaria o risco que hoje não existe |
| D9 | **Contrato para o agente é texto livre** escrito no front (`briefFor`); o motor não garante que o brief diga "trabalhe só nesta pasta", a base, o commit | `use-task-environment.ts:48` | Agente pode editar o repositório original (hipótese: depende do modelo obedecer) |
| D10 | **`Gate` é um semáforo estático global**: duas tarefas de repositórios diferentes esperam uma pela outra (até 3 min por `git worktree add`) | `TaskEnvironmentService.cs:43` | Latência; ok para a segurança |
| D11 | **Estado da tarefa não é persistido no motor** (já apontado na auditoria de integração) | [fluxo](../integration-audit/spock-execution-flow-analysis.md) §1 | Retomada depende do `localStorage` da tela |
| D12 | **Boot e Harness não participam da preparação.** O Boot só encaminha; o harness é lido da pasta do projeto, não da worktree | `TaskEnvironmentService.HarnessOf` usa `RequireRoot` | Agente trabalha numa base cujo Harness o Spock não conferiu |
| D13 | **Submódulos e LFS sem política**; hooks sim (desligados na criação da worktree) | ausência (hooks: `TaskEnvironmentTests.Os_hooks…`) | Clone completo baixaria código e binários não pedidos |

## 4. Duplicações e fronteiras

- A leitura de git existe em **três** classes (`GitChangeReader`, `GitRepositoryReader`, `TaskEnvironmentService.Git`), cada uma
  com seu `GitCli` privado. A proposta **não cria um quarto**: precisa de um executor de git comum, mínimo, que as novas peças
  usem e que, depois, absorva o privado de `TaskEnvironmentService` (ver roadmap, RW-0).
- `WorkspaceAuthorizer` diz que "o diálogo nativo é a única origem de caminhos". **Essa invariante continua valendo para
  caminhos vindos da pessoa.** Um clone gerenciado é criado pelo próprio motor dentro da pasta de dados; autorizá-lo
  internamente não abre caminho novo vindo de fora: a pasta do clone sai de um hash do repositório (teste `A_pasta_do_clone_vem_do_hash…`)
  e a branch de trabalho é validada antes de qualquer coisa (teste `Nome_de_branch_de_trabalho_invalido_e_recusado…`, com
  `..`, barras e opções).
- O `Registry/` do motor é de conhecimento, não de projetos. O nome "Project Registry" do pedido corresponde, hoje, ao par
  `IWorkspaceRegistry` + `RecentStore`.

## 5. Oportunidades

1. Reusar a worktree como **o** mecanismo de isolamento, para pasta local **e** para clone (um clone gerenciado por
   repositório, uma worktree por tarefa): um só caminho de execução, sem "segundo mecanismo".
2. Cortar a branch de trabalho do **ramo remoto recém-buscado**, em vez de atualizar a branch local do usuário: o `fetch` só
   mexe em referências remotas, então atualizar a base deixa de ser operação que possa perder trabalho.
3. Guardar no registro de ambiente o que o agente e a limpeza precisam: commit-base, URL, tipo (`local`/`clone`), id.
4. Usar `gh` já autenticado (sem pedir token na interface) para listar repositórios e clonar repositório privado.

## 5b. Situação das lacunas em 2026-12-14

As seções 1 a 5 descrevem o commit de partida (`d3b08bcc`) e ficam como estavam. O que mudou desde então:

| Lacuna | Situação | Entrega |
| --- | --- | --- |
| D1 base `develop → master → main` | Resolvida; `develop` parada dentro do `master` não serve de base | RW-1, #642 |
| D2 nunca consulta o remoto | Resolvida: `fetch` só de referências remotas; sem rede segue com a última versão e avisa | RW-3 |
| D3 sem clone | Resolvida: clone gerenciado, parcial, com a conexão do GitHub ou o `gh` | RW-4, RW-13, RW-14 |
| D4 sem lista nem busca por URL | Resolvida: catálogo do GitHub (somente leitura) e endereço validado | RW-2, RW-5 |
| D5 sem descoberta local por associação | Resolvida: projetos já registrados, sem varrer o disco | RW-2 |
| D6 registro pobre | Resolvida: projeto, base, commit-base, tipo, URL, `branchCreated` | RW-1, #640 |
| D7 sem ciclo de vida | Resolvida: listar, avaliar, retomar, descartar, retenção em lote pedida pela pessoa | RW-6, RW-11 |
| D8 conflito de atualização | Resolvida: base local à frente ou divergente pergunta, nada é mesclado | RW-3 |
| D9 contrato com o agente é texto do front | Parcial: o motor gera o contrato, mas ele continua sendo texto, não bloqueio | RW-7 |
| D10 `Gate` global | Resolvida: um semáforo por repositório também no `TaskEnvironmentService` | #761 em diante, `TaskEnvironmentGateTests` |
| D11 estado da tarefa fora do motor | Parcial: o motor guarda a entrega ao agente no ciclo da tarefa (EP-15) e a tela passa a lê-la; o texto do pedido e as opções marcadas seguem em `localStorage` | EP-15 e esta rodada |
| D12 Boot e Harness fora da preparação | Parcial: o Harness da worktree e o passo `index` vêm no resultado e no Boot; o Boot não chama `repo.prepare` | RW-1, RW-10 |
| D13 submódulos e LFS sem política | Resolvida: desligados por padrão, sob pedido, com limites | RW-13b |

## 6. O que **não** foi provado

- Nada foi rodado contra o GitHub real nem contra um repositório privado: não há credencial de teste nesta máquina e o
  pedido proíbe tokens em texto. A rede é coberta por repositório remoto **local** (um `git init --bare` real) e por
  transporte HTTP simulado (isso é teste de contrato, não validação de integração, e é assim rotulado).
- Ninguém verificou o comportamento no macOS/Linux: os testes novos rodaram só no Windows (git real, caminhos curtos).
- (Atualizado em 2026-12-14) O cartão "Preparação do projeto" foi construído (RW-8, RW-9) e testado só com cliente simulado; **não foi visto no aplicativo real**.
