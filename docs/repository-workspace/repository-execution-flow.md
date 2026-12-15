# Fluxo: da tarefa ao ambiente pronto para o agente

> Parte 3 da série. Descreve a chamada `repo.prepare` passo a passo e o que a pessoa vê em cada desvio. Estados e códigos são os
> do motor (`PreparationStates`, `RepositoryErrorCodes`).

## 1. Entrada e saída

`repo.prepare { projectId? | url? | hint?, branch, brief, baseBranch?, baseSource?, fetch? }` →
`outcome { state, workspace?, resolution?, decision?, code?, message?, steps[] }`

| `state` | Significa | O que a pessoa faz |
| --- | --- | --- |
| `ready` | Ambiente isolado criado ou retomado | Nada; o agente já pode trabalhar em `workspace.workingDirectory` |
| `needs_decision` | Há mais de uma resposta razoável | Escolhe uma das `decision.options` e a chamada se repete |
| `needs_repository` | Não se sabe qual repositório | Escolhe um repositório do GitHub ou informa o endereço |
| `blocked` | Não é seguro continuar | Lê `message` (diz o motivo e o que fazer) |

A chamada é **idempotente**: repetir com a mesma tarefa devolve o mesmo ambiente (`created=false`) e preserva o que o agente já fez.

## 2. Passos (ids em `steps[]`)

```
1 locate    Qual repositório?
            a) projectId dado            → valida pasta, git, remoto, branch, árvore (sem rede)
            b) senão url ou hint         → projetos já registrados (nunca varre o disco); dois candidatos → needs_decision
            c) senão url                 → clone gerenciado (passo 2)
            d) nada                      → needs_repository
2 clone     (só se faltar o local) valida a URL → clona seguro → abre o clone como projeto
3 resume    se já existe ambiente desta tarefa → devolve-o (passa direto ao fim)
4 snapshot  guarda HEAD/branch/status da pasta original (para provar no fim que não mudou)
5 base      develop → master → main; branch pedida se existir; nenhuma conhecida → needs_decision
6 freshness fetch só da base (servidor inacessível → segue com a última versão conhecida e avisa: baseFreshness=offline)
            local à frente/divergente do servidor → needs_decision (servidor ou local)
6b files    (só clone parcial) baixa os arquivos do commit-base antes de criar a worktree; sem rede → para, sem criar branch nem pasta
7 workspace git worktree add --no-track -b <branch> <dados>/tasks/<slug>-<hash>/worktree <origin/base>
            registro com projeto, base, commit-base, tipo, URL; pedido ao agente com o bloco de contrato
7b submodules, lfs   só se a pessoa pediu (desligados por padrão); nunca derrubam a preparação, viram aviso
7c index    compara o commit que o índice do Spock leu com o commit-base (`current`, `behind`, `ahead`, `diverged`, `unrelated`, `unknown`)
8 protect   compara a pasta original com o instantâneo
```

## 3. Mensagens e decisões (o que a interface deve dizer)

| Situação | `code` | Mensagem/decisão |
| --- | --- | --- |
| Projeto selecionado sumiu | `REPO_DIRECTORY_MISSING` | A pasta não existe mais; escolher outro projeto ou informar o repositório |
| Pasta não é repositório | `REPO_NOT_GIT` | Informa e pára; nada é criado |
| Dois projetos com o mesmo remoto | `REPO_CHOOSE_PROJECT` | Pergunta qual |
| Nenhuma base conhecida / base pedida inexistente | `REPO_BASE_UNKNOWN` / `REPO_BASE_INVALID` | Lista as branches existentes |
| Base local à frente do servidor | `REPO_BASE_LOCAL_AHEAD` | "Partir da versão do servidor ou da sua local?" |
| GitHub não conectado | `catalog.state=not_connected` | "Conecte em Serviços ou informe o endereço do repositório" |
| Repositório sem acesso | `REPO_ACCESS_DENIED` | Diz para entrar no GitHub CLI (`gh auth login`) ou conectar o GitHub em Serviços; nunca pede token |
| Servidor inacessível | `REPO_UNREACHABLE` / `REPO_TIMEOUT` | Rede; tentar de novo |
| Clone interrompido | `REPO_CLONE_FAILED` | Nada fica pela metade; repetir recomeça |
| Descarte com trabalho não entregue | `WORKSPACE_UNSAFE_TO_DISCARD` | Lista os motivos (alterações, commits não enviados) |
| Falha ao remover | `WORKSPACE_DISCARD_FAILED` | Nada é apagado; tentar de novo |

## 4. Depois da preparação

1. O host abre o agente na `workingDirectory` (hoje pelo caminho existente do terminal; sem mudança).
2. Se a execução falha ou é interrompida, o ambiente **permanece**; `repo.prepare` com a mesma tarefa o retoma e o trabalho está lá.
3. Quando a entrega for publicada, `repo.workspaces` mostra `assessment.safe=true` e `repo.discard` remove pasta e branch,
   guardando `pedido-ao-agente.md`, `environment.json` e `descartado.json` como evidência.
4. `repo.workspaces` também mostra `gone` (pasta apagada à mão) e `legacy` (registro antigo): ambos tratados sem risco.

## 5. Cenários do pedido e onde são provados

Todos com **git real** em pastas temporárias (e um repositório `bare` como "servidor"), exceto onde dito.

| # | Cenário | Teste |
| --- | --- | --- |
| 1, 2 | Projeto selecionado válido / pasta removida | `RepositoryPreparationTests` |
| 3, 4 | Local identificado por dica / vários candidatos | `RepositoryPreparationTests` (discovery) |
| 5, 6 | GitHub conectado, com e sem repositório que combine | `GitHubRepositoryCatalogTests` — **HTTP simulado (contrato)** |
| 7 | GitHub desconectado + URL manual | `ManagedCloneTests` (URL redirecionada a um `bare` local) |
| 8 | Repositório privado com autenticação válida | `ManagedCloneTests`, `ManagedCloneCredentialTests`, `ManagedClonePartialTests` — **token de teste e servidor local; prova o canal do token e a ordem das credenciais, não o GitHub** |
| 9 | Repositório inacessível | `ManagedCloneTests` (classificação de falha) |
| 10–12 | develop+master / só master / só main | `RepositoryPreparationTests` |
| 13 | Branch manual | `RepositoryPreparationTests` |
| 14, 15 | Árvore limpa / suja | `RepositoryPreparationTests` (a suja é preservada) |
| 16, 17 | Base local atrás do servidor / à frente (conflito de atualização) | `RepositoryPreparationTests` |
| 18 | Clone temporário interrompido | `ManagedCloneTests` |
| 19 | Retomar ambiente | `RepositoryPreparationTests`, `WorkspaceLifecycleTests` |
| 20 | Duas tarefas no mesmo repositório | `RepositoryPreparationTests` |
| 21 | Falha na limpeza | `WorkspaceLifecycleTests` |
| 22 | Falha durante a execução (trabalho pela metade) | `WorkspaceLifecycleTests` |

Contrato do protocolo: `RepositoryContractTests` gera as fixtures `contracts/fixtures/golden/repo-*.json` com o motor real e
`repository-workspace.test.ts` confere o Zod da interface contra elas.

**Não existe** teste de ponta a ponta com a interface nem com o GitHub real (ver roadmap).
