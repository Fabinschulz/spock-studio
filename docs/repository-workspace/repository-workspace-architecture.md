# Arquitetura: repositório e ambiente isolado de uma tarefa

> Parte 2 da série; a [auditoria](repository-discovery-audit.md) diz o que havia e o que faltava. Este documento descreve o que
> **foi construído** e as decisões que o sustentam. O que ficou de fora está no [roadmap](repository-workspace-roadmap.md).

## 1. Decisão central

**Não existe um segundo mecanismo de execução.** O isolamento continua sendo uma `git worktree` criada pelo
`TaskEnvironmentService` que já existia. O que mudou é o que vem antes dela (qual repositório, de que base) e o que vem depois
(listar, retomar, descartar com segurança). Para um repositório que a pessoa não tem no computador, o Spock mantém **um clone
gerenciado por repositório** e cria as worktrees das tarefas a partir dele: o mesmo caminho de execução para os dois casos.

```
RepositoryRequestHandler  (repo.resolve | prepare | catalog | workspaces | discard)
        │
        ├── RepositoryDiscovery          qual repositório (só o que já está registrado; sem varredura, sem rede)
        ├── GitHubRepositoryCatalog      repositórios acessíveis pela conexão (opcional, só leitura)
        ├── ManagedCloneService          clone seguro em <dados>/repos/<id>/repo (só quando falta o local)
        ├── RepositoryPreparationService orquestra: resolve → clona → base → atualiza → worktree → confere
        │       ├── BaseBranchPolicy / BaseBranchLister   develop → master → main → perguntar
        │       ├── BaseFreshness                          fetch só de referências remotas + relação local×remoto
        │       └── TaskEnvironmentService  (existente)    a worktree em si, com o registro enriquecido
        └── WorkspaceLifecycleService    listar, avaliar, descartar sem perder trabalho
```

Peças compartilhadas: `GitExecutor` (único lugar que monta a linha de comando do git das peças novas e do
`TaskEnvironmentService`), `RepositoryRemoteParser` (única validação de endereço), `GitFailure` (traduz stderr em mensagem e
código, nunca repete o texto cru).

## 2. Responsabilidades (uma por classe)

| Classe | Faz | Não faz |
| --- | --- | --- |
| `RepositoryDiscovery` | Projeto selecionado → projeto registrado que combina com endereço/dica → endereço a clonar | Não varre disco, não usa rede, não escolhe entre candidatos |
| `GitHubRepositoryCatalog` | `GET /user/repos` (até 3 páginas, 50 resultados), ordena por afinidade com o texto da tarefa | Não clona, não escreve, não guarda token |
| `ManagedCloneService` | Clona HTTPS para pasta parcial e renomeia; reaproveita o clone do mesmo repositório | Não aceita `file:`, `ssh:`, `ext::`, usuário/senha na URL |
| `BaseBranchPolicy` | `develop` → `master` → `main`; senão pergunta; aceita branch pedida se existir. Se a escolhida está contida por inteiro numa candidata posterior com commits a mais (ex.: `develop` parado atrás do `master`), a base é a posterior (`BaseBranchLister.PreferContainingAsync`) | Não presume a branch aberta; a branch pedida pela pessoa nunca é trocada |
| `BaseFreshness` | `fetch` da base (`+refs/heads/B:refs/remotes/origin/B`), relação local×remoto | Não altera branch nem árvore do usuário |
| `RepositoryPreparationService` | Ordem dos passos, decisões, prova de que o original não mudou, auditoria | Não executa git diretamente além do snapshot de proteção |
| `TaskEnvironmentService` | Cria a worktree, registra o ambiente | Não decide base nem repositório (recebe `TaskBase`) |
| `WorkspaceLifecycleService` | Avalia e descarta com evidência | Nunca usa `--force`; nunca descarta se houver risco |

## 3. Decisões de segurança (com o teste que as sustenta)

1. **A base é cortada de `refs/remotes/origin/<base>` recém-buscada**, não da branch local do usuário. O `fetch` só escreve
   referências remotas; a branch local e a árvore de trabalho não são tocadas. Se a base local tem commits que o servidor não
   tem (à frente/divergente), o Spock **pergunta** (`REPO_BASE_LOCAL_AHEAD`, opções servidor/local). Testes 10–17.
2. **A worktree é criada com `--no-track`**, para um `git push` do agente não apontar para a base.
3. **Token do GitHub só por variável de ambiente do processo** (`GIT_CONFIG_COUNT/KEY_0/VALUE_0` com `http.https://github.com/.extraheader`),
   nunca em argumento, arquivo, URL do `origin`, log, auditoria ou `clone.json`; só para `github.com`. O token vem do
   `IGitHubAccessSource`, o mesmo do catálogo: a conexão do GitHub guardada em Serviços e, depois, o login do `gh`. **Nenhum campo de
   texto pede token**. Primeiro tenta sem credencial; só se o servidor negar o acesso repete com a primeira e, se ela também for
   negada, com a seguinte (RW-14). Falha de rede não troca de credencial. Testes em `ManagedCloneTests` e `ManagedCloneCredentialTests` (token ausente de argumentos, auditoria, config).
4. **Clone sem execução de código de terceiros**: hooks desligados (`core.hooksPath`), `--no-recurse-submodules`,
   `GIT_LFS_SKIP_SMUDGE=1` com filtro lfs desativado, `protocol.ext.allow=never`, `protocol.file.allow=never` em produção.
   Submódulos e LFS detectados viram **aviso** no resultado, não download, a menos que a pessoa os peça.
5. **Clone atômico**: vai para `repo.partial-<guid>` e só então é renomeado; clone interrompido deixa um `.partial` que a
   próxima chamada limpa, nunca um clone pela metade com cara de pronto. Pasta ocupada por terceiros nunca é apagada.
6. **Endereços**: só `https://host/dono/repo`, `git@host:dono/repo` e `dono/repo`. Rejeita `file:`, `ext::`, `ssh://`, `git://`, `http://`,
   usuário/senha, porta, consulta, IP, `localhost`, espaços e argumentos com cara de opção. A pasta do clone vem de um **hash**
   do repositório normalizado, não do texto informado, então não há travessia de caminho.
7. **Proteção da pasta original**: instantâneo (HEAD, branch, `status --porcelain`) antes e depois; se mudou, o passo `protect`
   falha e o resultado diz.
8. **Descarte só do que é seguro** (`WorkspaceLifecycleService`): recusa com alterações não commitadas ou commits que o servidor
   não tem (excluindo os que já estavam no commit-base registrado); grava `descartado.json` **antes**; `git worktree remove` sem
   `--force`; a branch só é apagada depois. Se a remoção falha, nada mais é apagado e a evidência é retirada.
9. **Concorrência**: semáforo por repositório (preparo) e por id de clone; duas tarefas na mesma base não se atrapalham e a mesma
   tarefa repetida devolve o mesmo ambiente (idempotente, `Created=false`).

## 4. O registro do ambiente e o contrato com o agente

`environment.json` ganhou, sem quebrar registros antigos (campos nulos): `projectId`, `baseBranch`, `baseCommit`, `kind`
(`local`/`clone`), `repositoryUrl`. Registro antigo aparece na lista como `legacy` e **nunca** é considerado seguro de descartar.

O contrato com o agente é entregue de duas formas, ambas geradas pelo motor (não mais só pelo front):
- o objeto `PreparedWorkspace` (id, pasta de trabalho, branch, base, commit-base, URL, estado da árvore original, frescor da base,
  Harness da worktree, avisos);
- o bloco "Ambiente desta tarefa" no começo de `pedido-ao-agente.md`: projeto, repositório, pasta, branch, base, e as regras
  (trabalhar só nesta pasta, commit só na branch de trabalho, sem `push --force`, não apagar o ambiente).

## 5. Integração com o restante do Spock

| Peça | Estado |
| --- | --- |
| Universal Boot / Harness | O Harness da **worktree** (não da pasta original) vem no resultado (`harness`). O Boot ainda não chama `repo.prepare`. |
| Project Brain / Context Engine / RAG | Não alterados. A conferência do índice por commit-base **foi feita** (RW-10, seção abaixo): o `repo.prepare` devolve `index` e o Boot mostra o passo `index`; nada reindexa sozinho. |
| MCP / agentes | Sem mudança; o agente continua lendo `pedido-ao-agente.md`. |
| Auditoria | `repository.prepared`, `repository.cloned`, `workspace.discarded`; sem segredo. |
| Interface | Contrato (allowlist, Zod, fixtures) e o cartão "Preparação do projeto" na entrega da tarefa (RW-8) como único caminho para criar o ambiente (RW-9); não visto no aplicativo real. O host abre o agente lendo `taskenv.status`, que enxerga o ambiente criado por `repo.prepare`. |

## 6. Limitações conhecidas (honestas)

- Nada foi validado contra o GitHub real nem repositório privado real. A rede é coberta por git real sobre repositório **local**
  e por HTTP simulado (teste de contrato).
- Só HTTPS. SSH e credenciais do gerenciador do sistema não foram tratados.
- O clone é parcial (`--filter=blob:none`, RW-13) e os arquivos da base são baixados antes da worktree; isso não foi medido num
  repositório grande, e comandos de histórico (`log -p`, `blame`) buscam arquivos antigos sob demanda e precisam de rede.
- Submódulos e LFS só são baixados se a pessoa pedir (`submodules`, `lfs` em `repo.prepare`), dentro da worktree da tarefa e com os limites do RW-13b; sem o pedido a resposta diz como baixar à mão.
- `GitChangeReader` e `GitRepositoryReader` continuam com seus executores privados de git (a duplicação foi reduzida, não zerada).
- Só testado no Windows.

## Índice do projeto e commit-base (RW-10)

O índice de busca do Spock guarda o commit que leu por último (`KnowledgeScan.Head`). `IndexFreshnessChecker` o compara com o commit-base do ambiente, só lendo (`cat-file`, `merge-base --is-ancestor`, `rev-list --count`): `current`, `behind` (com a contagem), `ahead`, `diverged`, `unrelated` (o commit não existe neste repositório) e `unknown`. Só `current` deixa o agente confiar no índice sem conferir o arquivo. O `repo.prepare` devolve o resultado em `index`, acrescenta um passo e, fora de `current` e `unknown`, um aviso e uma linha no contrato do pedido. O Project Boot (tela e MCP) faz a mesma conferência do commit aberto na pasta do projeto, por `ProjectIndexCheck`, e a lista entre as limitações. Nada reindexa: a conferência só informa. O valor lido do arquivo de registro só chega ao git se for um identificador de commit (40 ou 64 hexadecimais).

## Retenção (RW-11)

`WorkspaceRetention` planeja e `repo.cleanup` aplica. Um ambiente é **abandonado** quando a última mexida (o preparo ou o último commit da própria tarefa, o que for mais recente) tem `minIdleDays` ou mais (padrão 14), e é **seguro** pela mesma avaliação do descarte manual. O plano oferece os dois juntos e explica os que ficam; ambiente sem pasta de trabalho não entra. Aplicar exige a lista escolhida pela pessoa (até 50 itens), reavalia cada item na hora e usa `WorkspaceLifecycleService.DiscardAsync` (sem `--force`, evidência `descartado.json` com `reason: retention`). `ManagedCloneRetention` trata o clone gerenciado (30 dias ou mais, nenhum ambiente em uso, árvore limpa, nenhum commit só local, nenhuma outra worktree, reconhecido como projeto do Spock, pasta filha direta de `repos/`) e grava `repository.clone_removed` na auditoria da máquina. A limpeza pedida pela pessoa nunca roda sozinha. A **limpeza automática** (`repo.autocleanup`, `AutoCleanupService`) é diferente: vem **ligada** (a pessoa pode desligar, e arquivo de escolha ilegível conta como desligada) e o app a dispara ao abrir, no máximo uma vez por dia. Primeiro tira os ambientes seguros que estão abandonados (idade mínima de 14 a 365 dias, padrão 30) ou que são de uma **tarefa concluída** (`IConcludedTasks`: o ciclo da tarefa da mesma branch tem o merge do PR registrado, `pr_merge`); depois refaz o plano e tira os clones gerenciados que ficaram **sem ambiente nenhum**, sem a espera de 30 dias. Em tudo vale a mesma avaliação de segurança (árvore limpa, nenhum commit só local, nenhuma outra worktree), sem `--force`, com a evidência `reason: auto-retention`.
