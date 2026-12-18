# Persistência da inteligência no repositório

O conhecimento de engenharia que o Spock constrói (Harness, regras, skills, MCP, hooks, declaração) acompanha o projeto: chega à
branch da tarefa num commit à parte e, por ele, ao PR. Quem clonar o repositório recebe o mesmo preparo e só configura o que é da
própria máquina.

Este documento não cria uma estrutura nova. Ele junta o que o Spock já tinha (`spock.yaml`, `spock.lock`, `.spock/`, regiões
gerenciadas) com um passo que faltava: **levar** o que foi aplicado para onde o time o versiona.

## 1. Diagnóstico

| Peça | Onde mora | Antes desta mudança |
|---|---|---|
| Declaração do projeto (`project.id`, ambientes de IA, componentes excluídos, bancos sem credencial) | `spock.yaml` | Só na pasta do projeto; versionada se a pessoa commitasse |
| Manifesto do que o Spock gravou (caminho, componente, modo, hash) | `spock.lock` | Idem |
| Regras, skills, agentes, hooks, blocos de `CLAUDE.md`/`AGENTS.md` | `.claude/`, `.cursor/`, `.agents/`, `.codex/` | Idem; escrita só por regiões gerenciadas (`ManagedRegion`), nunca por arquivo inteiro quando o arquivo é do time |
| MCP | `.mcp.json`, `.cursor/mcp.json`, `.codex/config.toml` | Já portátil: só a chave `spock`, comando `spock`, sem token e sem caminho absoluto |
| Conhecimento aprovado, decisões, arquitetura | `.spock/knowledge/`, `.spock/decisions/`, `.spock/arquitetura/` | Já compartilhado pelo repositório; importado como candidato no clone |
| Índice, checkpoint, execuções, auditoria | `<dados>/projects/<p-id>/` | Local por máquina; reconstruído sob demanda (o índice, na primeira busca) |
| Credenciais de banco | cofre do sistema e `<dados>/databases/<spk-id>.json` | Nunca no repositório; `.spock/dbhub.toml` só traz `${VARIAVEL}` |

## 2. Lacunas encontradas

1. **A entrega.** A tarefa roda numa worktree cortada do commit da base. O que o Configurar gravou na pasta do projeto (sem
   commit) não existia nela: o MCP e os hooks falhavam, e o PR nunca levava a inteligência. A decisão RW-16 era "só avisar".
2. **Sem classificação.** Nada dizia, arquivo a arquivo, o que é inteligência compartilhável, o que é estado local e o que é código.
3. **O PR não separava as coisas.** O corpo do PR não tinha seção própria; o agente decidia sozinho.
4. **Clone novo.** Não havia leitura do que o repositório trouxe nem lista do que falta configurar na máquina.
5. **Estado local sem `.gitignore`.** Rascunhos do Spock (`.spock/proposal.json` e afins, `settings.local.json`) podiam ser
   commitados por engano.

## 3. Arquitetura

```
pasta do projeto (só leitura)          worktree da tarefa
  spock.lock ──► HarnessCarryPlanner ──► plano (carry | update | reused | kept | conflict | modified | blocked | excluded)
  arquivos       (puro, 3 vias)               │
                                              ▼
                                     HarnessCarryService
                                       grava (WriteScope.Intelligence, com desfazer)
                                       git add (só os caminhos do plano)
                                       commit — só se houve mudança real
                                              │
                          ┌───────────────────┼───────────────────────┐
                          ▼                   ▼                       ▼
                 environment.json     pedido ao agente        rascunho do PR
                 (IntelligenceCarry)  (contrato + seção)      (seção "Inteligência do projeto")
```

- `IntelligencePolicy`: uma tabela só, lida por tudo (levar, PR, `.gitignore`). Categorias: `declaration`, `harness`,
  `integration`, `knowledge` (compartilháveis), `local` e `product` (nunca levados). Também decide se um conteúdo é seguro.
- `HarnessCarryPlanner`: compara três lados (o lock da pasta do projeto, o arquivo da tarefa e o que o Spock quer gravar). Em
  arquivos de região (blocos, chaves JSON, tabelas TOML, hooks) mexe só na região do Spock.
- `HarnessCarryService`: o único ponto do motor que commita, e só na branch criada pelo próprio Spock para a tarefa.
- `IntelligenceInspector`: leitura do que o repositório traz (clone novo), sem gravar nada.
- A pasta original **nunca é escrita**: só lida.

## 4. Estrutura de arquivos (responsabilidade, dono, evolução)

| Arquivo | Responsabilidade | Dono | Evolução |
|---|---|---|---|
| `spock.yaml` | Declaração do projeto | Time | Levada só se a tarefa não tem; uma declaração existente nunca é sobrescrita |
| `spock.lock` | Manifesto com hash por arquivo | Spock | Regenerado na tarefa só com as entradas levadas (mais as que a tarefa já tinha) |
| Regras, skills, agentes | Orientação ao agente | Spock (arquivo inteiro) | Atualiza só se a tarefa tem a versão anterior intacta do Spock |
| `CLAUDE.md`, `AGENTS.md`, `.mcp.json`, hooks | Integração com a IDE e o MCP | Time e Spock (regiões) | Só a região do Spock é inserida ou trocada |
| `.spock/knowledge`, `decisions`, `arquitetura` | Conhecimento aprovado | Time | Fora do levar: já viajam pelo repositório |
| `.gitignore` | Mantém o estado local fora do Git | Time e Spock (bloco `spock.local`) | Bloco gerenciado, criado só quando há o que levar |

Nunca versionados: `.claude/settings.local.json`, `.claude/worktrees/`, rascunhos de `.spock/`, `*.spock-backup`, temporários,
credenciais, caches, o índice e qualquer caminho absoluto da máquina.

## 5. Segurança

- Credencial nunca vai a arquivo versionado. Antes de gravar, o conteúdo passa pelo detector de segredos do Spock e por uma
  verificação de caminho absoluto (`C:\Users\...`, `/home/...`). Se falhar, o arquivo é `blocked` e a tela e o PR dizem por quê.
- Escrita pelo escopo `WriteScope.Intelligence`: só o ambiente gerenciado e o `.gitignore`; qualquer outro caminho é recusado.
- Edição manual é preservada. Arquivo editado na pasta do projeto vira `modified` (não é mais conteúdo do Spock, não é levado).
  Arquivo editado na tarefa vira `conflict` (a edição fica).
- O commit não executa hooks do projeto, e o executor de git do motor já os desliga. Sem identidade configurada, usa uma
  identidade neutra do Spock só nesse commit.
- Nada é publicado, enviado nem mesclado pelo Spock. O PR continua sendo da pessoa, com a confirmação de sempre.
- O que a pessoa configura na máquina (o comando `spock`, as variáveis de ambiente dos bancos declarados) aparece como lista
  "falta configurar nesta máquina", sem valores.

## 6. Integração com o Harness e o MCP

O MCP já era portátil; a mudança é que agora **chega**. O que é levado é exatamente o que o `spock.lock` diz que o Spock gravou,
com o mesmo hash. Quando o Harness já está na base, nada é regravado (`reused`) e nenhum commit é criado.

## 7. Integração com o ciclo da Home

`repo.prepare` ganhou o passo `intelligence`, depois de criar a worktree e antes de entregar o ambiente ao agente. É idempotente:
retomar a tarefa não leva nada de novo. O resultado vem em `workspace.intelligence` (estado, itens por ação, contagens, commit,
configuração local) e fica gravado em `environment.json`. O parâmetro `persistIntelligence` (padrão ligado) permite desligar.

A Home mostra, no cartão "Preparação do projeto", indicadores separados (cada um com um `Tooltip` do kit, que abre também pelo
teclado, no lugar do atributo `title`):

- **Recuperados do repositório**: só num clone novo (`harness.versioning.state = versioned`), o que o repositório já trazia.
- **Criados / Atualizados / Reaproveitados / Precisam de atenção**: o que o levar fez na branch da tarefa.
- **Validações feitas / pendentes**: as conferências do Spock (ver seção 9).
- **Criados na tarefa**: o que o agente ou a pessoa produziu depois (ver seção 8).
- **Incorporados ao PR**: o que já está num commit da branch e, portanto, no PR (`counts.inPullRequest` do levar mais os criados
  já commitados).

Antes de preparar, e num clone novo, mostra o que o repositório trouxe (`taskenv.harness` → `harness.intelligence`). Com o
ambiente pronto, lê também `taskenv.intelligence` (silenciosa, sem derrubar o cartão se falhar).

**Onde a inteligência é lida no ciclo.** O pré-flight (`harness.versioned`) já avisa se o Harness não está na base e agora diz que
o Spock o leva à branch num commit à parte. O resumo antes do PR é o próprio rascunho do PR, que já carrega a seção; o pedido ao
agente ganhou a linha que manda commitar à parte o que ele criar. Ficaram de fora, de propósito: o resumo de resultado da entrega
(`delivery-result-artifacts`), que trata da inteligência *usada* (contexto, conhecimento, juízes), não da persistida, e a faixa de
postura da Home, que é outro assunto. Retomar uma tarefa continua não levando nada de novo.

## 8. Git e PR

- Um commit `chore(spock): leva a inteligência do projeto para esta tarefa`, separado do código da tarefa, e só quando há mudança real.
- O pedido ao agente diz que a inteligência já está na branch, em qual commit, e manda não apagá-la, não recriá-la e não misturá-la
  ao código da tarefa. Também manda commitar à parte qualquer conhecimento, decisão, regra, skill ou agente que ele criar e diz **onde
  registrar uma decisão**: na pasta de ADRs que o projeto já tem (`docs/adr`, `adr` ou `docs/decisions`), no modelo dos arquivos que
  existem; sem uma, em `.spock/decisions/AAAA-MM-DD-assunto.md`. O mesmo texto (`DecisionRecords.Guidance`) vai no bloco do `CLAUDE.md` e do
  `AGENTS.md` e na regra do Cursor, para valer também fora de uma tarefa preparada pelo Spock.
- O rascunho do PR ganha a seção "Inteligência do projeto (Spock)". Sem mudança real, a seção não aparece. Ela traz, só quando há
  conteúdo de verdade:
  - o que o Spock levou, por categoria, e o que foi reaproveitado ou pede atenção;
  - **Contexto criado durante a tarefa**: conhecimento, decisões e arquitetura novos ou alterados;
  - **Regras, skills e agentes criados durante a tarefa**;
  - **Dependências** (nada disso é gravado no repositório): o comando `spock` e as variáveis de ambiente dos bancos declarados,
    que a pessoa configura na máquina. Antes era "Para usar na sua máquina"; o conteúdo é o mesmo, só aparece quando existe.
- Não há merge automático, nenhum commit do que a tarefa criou e nenhuma publicação sem a confirmação da pessoa.

### Inteligência criada durante a tarefa

`ExecutionIntelligenceDetector` compara a worktree com o commit da base, só com git de leitura (`diff --name-status`,
`ls-files --others`, `status`, `log -1 -- <caminho>`), e ignora tudo o que está no lock da tarefa (isso é do levar, não da
execução). Cada arquivo passa por `IntelligencePolicy.ExecutionKind`, que só reconhece conhecimento, decisão, arquitetura, skill,
regra e agente; código, estado local (`.spock/proposal.json` e afins, `settings.local.json`) e a pasta `.spock/` inteira ficam de fora.
Uma decisão também pode estar na pasta de ADRs do projeto: `DecisionRecords.IsRecord` reconhece arquivo `.md` em `docs/adr`, `docs/adrs`,
`docs/decisions`, `docs/architecture/{adr,adrs,decisions}`, `doc/{adr,adrs,decisions}`, `adr` e `adrs`, sempre na raiz do repositório
(sem diferenciar maiúsculas). Esses arquivos contam como decisão, categoria `knowledge`. A lista e o texto de orientação ao agente saem da
mesma classe, e um teste cobra que o que se pede é o que se enxerga. Uma rodada real com um agente de verdade achou o defeito que isto
corrige: sem orientação, o agente gravou a decisão em `docs/adr/`, e o detector, que só olhava `.spock/`, devolveu vazio.

Cada item traz o tipo, a mudança (criado, alterado, removido), se já foi commitado e a **origem**:

| Origem | Como o Spock reconhece |
|---|---|
| Spock | commit do levar, identidade neutra do Spock ou assunto `chore(spock):` |
| Agente | trailer de coautoria ou "Generated with" de um agente de código no commit, ou arquivo ainda sem commit na worktree |
| Pessoa | qualquer outro commit |

Limites honestos: se o agente commitar em nome da pessoa e sem trailer, aparece como pessoa; e o Spock não separa o arquivo
escrito por uma ferramenta MCP do escrito pelo agente, então o que está sem commit conta como do agente. Arquivo com segredo ou
caminho da máquina aparece com o caminho e o motivo, nunca com o conteúdo. A lista tem teto (200 itens) e avisa quando corta.
O resultado é informação para a tela e o PR: o Spock não commita nada disso. O método é `taskenv.intelligence` (papel de pessoa,
leitura).

## 9. Recuperação em clone novo

O clone traz `spock.yaml`, `spock.lock` e os arquivos versionados. O Spock lê o manifesto, confere os hashes, aponta o que foi
editado, está ausente ou tem segredo, e lista o que falta na máquina. Autorizar a pasta continua sendo um gesto da pessoa na
janela de pastas do aplicativo (decisão de segurança, ADR-0017); não existe um segundo caminho de aplicar. O índice é reconstruído
na primeira busca.

As conferências (`checks`, cada uma `ok`, `pending` ou `attention`, com detalhe e próximo passo) só olham o que dá para verificar
sem rodar código do projeto, por meio de uma sonda (`MachineProbe`):

- `integrity` e `safety`: hashes do manifesto e segredos ou caminhos da máquina.
- `command`: o comando `spock` está no `PATH` (só quando há arquivos de integração).
- `database:<id>`: banco de rede declarado, com as variáveis de ambiente que faltam **pelo nome** (o valor nunca é lido nem
  mostrado); banco sqlite, se o arquivo existe.

Sem sonda (a leitura estática), o Spock não afirma nada: as conferências ficam `pending`. `nextStep` diz, em linguagem comum, o
próximo passo (por exemplo, configurar a variável tal ou autorizar a pasta). `recovered` conta o que o repositório já trazia.

## 10. Limites conhecidos

- A autorização da pasta no clone não é automática, de propósito.
- O índice não é portátil; é reconstruído por máquina.
- Provado com git real e um GitHub falso (testes). Uma rodada local com o motor real e o Claude Code real (projeto de teste, `origin`
  local) confirmou o levar, o MCP e o clone novo; faltam a seção do PR com um provedor real e o aplicativo instalado.
- Pastas de ADR só são reconhecidas na raiz do repositório; um monorepo com `servicos/x/docs/adr` não aparece como decisão criada.
- A orientação ao agente cita `.spock/decisions`; num projeto configurado antes da troca de nome (`.mariliz/`), o detector ainda enxerga
  as duas pastas, mas o texto sugere a nova.
- Arquivos do Harness editados à mão no projeto não são levados; a pessoa os revisa e roda o Configurar de novo se quiser.
- Atualização de uma tarefa já criada não é automática: descartar e preparar de novo.
- Arquivo do lock alterado pelo agente na tarefa não entra em "criados na tarefa"; quem o reporta é o `harness.status`.
- Arquivos de região (`CLAUDE.md`, `AGENTS.md`, `.mcp.json`, hooks) editados fora da região do Spock não são listados como criados.
- A origem "agente" é uma heurística (seção 8), não uma prova.
- As conferências da máquina não cobrem o que exige rodar código do projeto (versões de runtime, conexão com o banco).
