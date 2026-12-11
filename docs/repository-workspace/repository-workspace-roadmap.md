# Roadmap: repositório e ambiente isolado

> Parte 4 da série. Estado em 2026-12-11, branch `feat/preparacao-de-repositorio`, **sem commit nem PR**.

## Feito (motor e contrato)

| Incremento | Conteúdo | Prova |
| --- | --- | --- |
| RW-1 | Base por `develop → master → main` (sem cair na branch aberta), commit-base e registro enriquecido na worktree existente | `TaskEnvironmentTests`, `ProjectHarnessTests` (32) continuam verdes |
| RW-2 | Descoberta: projeto selecionado, registrado por dica, URL; validação de endereço | `RepositoryPreparationTests`, `RepositoryRemoteParserTests` |
| RW-3 | `fetch` seguro da base e decisão quando a base local está à frente/divergente | `RepositoryPreparationTests` (16, 17) |
| RW-4 | Clone gerenciado seguro e token só por ambiente | `ManagedCloneTests` |
| RW-5 | Catálogo de repositórios do GitHub (somente leitura) | `GitHubRepositoryCatalogTests` (HTTP simulado) |
| RW-6 | Ciclo de vida: listar, avaliar, retomar, descartar com evidência | `WorkspaceLifecycleTests` |
| RW-7 | Métodos `repo.*`, allowlists (host e UI), Zod e fixtures de contrato | `RepositoryContractTests`, `repository-workspace.test.ts` |
| RW-8 | Cartão "Preparação do projeto" na entrega da tarefa (`RepositoryPreparation`): lê o projeto sem criar nada, prepara por gesto, pergunta base/projeto, escolhe repositório por endereço ou pela conta do GitHub, mostra o que foi feito e o motivo de cada bloqueio. Montado antes do cartão "Implementar com o agente"; o ambiente criado por ele é relido pelo passo existente (`reload`) | `repository-preparation.test.ts`, `repository-preparation.test.tsx` (cliente simulado com as fixtures do motor), `use-task-environment.test.ts`. **Não visto no aplicativo real** |
| RW-9 | Um só caminho para criar o ambiente: o passo antigo "Prepare um ambiente isolado (opcional)" virou só o estado (pronto, caminho, ou o aviso de que o ambiente se prepara no cartão); a confirmação do que será criado (branch, base, pasta de dados, hooks que não rodam; ou a cópia do repositório a baixar) passou para o cartão; `useTaskEnvironment` só lê (`taskenv.status`) e `prepareTaskEnvironment` saiu do front. O host **não precisou mudar**: ao abrir o agente ele só lê `taskenv.status`, que enxerga o ambiente criado por `repo.prepare` (mesma pasta e mesmo registro) | `execution-page.test.tsx` (cartão cria, passo de entrega reflete, pedido copiado manda trabalhar na pasta; recusa com "Tentar de novo"), `repository-preparation.test.tsx` (confirmar/cancelar, clone, segunda chamada falha). **Não visto no aplicativo real** |

## Pendente, em ordem sugerida

| # | Incremento | Por quê / critério de aceite |
| --- | --- | --- |
| RW-10 | **Boot e índice**: feito. `IndexFreshnessChecker` compara o commit que o índice do projeto leu por último (`KnowledgeScan.Head`) com o commit-base do ambiente, só lendo: `current`, `behind` (com a contagem de commits), `ahead`, `diverged`, `unrelated` (o commit não existe neste repositório: outro repositório ou histórico reescrito, "não use o contexto dele") e `unknown` (o índice não registrou o commit, ou o valor não é um commit). `repo.prepare` devolve `index` no ambiente, põe um passo `index` e, quando o índice não é de confiança, um aviso e uma linha "Índice do Spock" no contrato do pedido. O Project Boot (tela e MCP) ganhou o passo `index`, que compara o commit aberto na pasta do projeto com o do índice (mesmo `RepositoryDiscovery` do `repo.resolve`, sem rede) e lista o aviso entre as limitações. Nada reindexa. | Não reutilizar contexto de outro repositório/commit: provado com git real em `RepositoryIndexFreshnessTests` (6 estados, valor inválido que nunca chega ao git) e `McpBootTests`. **Limites:** o Boot por pedido (texto livre) não tem o passo; um clone gerenciado só tem estado quando alguém o indexou; "atrás" mede commits do repositório, não mudança de conteúdo útil. Não visto no aplicativo real |
| RW-11 | Política de retenção: listar ambientes abandonados por idade (`repo.workspaces` já devolve `preparedAt`), oferecer limpeza em lote **só dos seguros**; retenção do clone gerenciado | Nenhuma limpeza automática de trabalho não entregue |
| RW-12 | Absorver os executores privados de git de `GitChangeReader`/`GitRepositoryReader` em `GitExecutor` | Fim da duplicação apontada na auditoria (D-§4) |
| RW-13 | Clone parcial (`--filter=blob:none`), política explícita de submódulos/LFS sob pedido | Repositórios grandes |
| RW-14 | Usar a conexão do GitHub guardada em Serviços também no `git clone` (hoje só o login do `gh`); SSH e gerenciador de credenciais do sistema, se pedido | Hoje só HTTPS com `gh` |
| RW-15 | Validação real: repositório privado de teste do dono, macOS/Linux, ponta a ponta com a interface | Nada disso foi feito; sem credencial de teste nesta máquina |

## Decisões que continuam com o dono

1. Convenção de nome da branch de trabalho (hoje a interface/host a define; o motor só valida).
2. Aposentar o método `taskenv.prepare` do motor (nenhuma tela o chama mais; segue no motor, na allowlist e na fixture `taskenv/prepare.json`). Antes, conferir se algum outro cliente (MCP, CLI) o usa.
3. Política de limpeza automática de ambientes seguros (RW-11).
