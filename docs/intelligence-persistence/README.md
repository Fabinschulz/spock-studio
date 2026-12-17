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

A Home mostra, no cartão "Preparação do projeto": criados, atualizados, reaproveitados e os que pedem atenção, com o detalhe
numa lista que se abre e a lista do que falta configurar. Antes de preparar, e num clone novo, mostra o que o repositório trouxe
(`taskenv.harness` → `harness.intelligence`).

## 8. Git e PR

- Um commit `chore(spock): leva a inteligência do projeto para esta tarefa`, separado do código da tarefa, e só quando há mudança real.
- O pedido ao agente diz que a inteligência já está na branch, em qual commit, e manda não apagá-la, não recriá-la e não misturá-la
  ao código da tarefa.
- O rascunho do PR ganha a seção "Inteligência do projeto (Spock)" (arquivos por categoria, o que foi reaproveitado, o que pede
  atenção e o que configurar na máquina). Sem mudança real, a seção não aparece.
- Não há merge automático e nenhuma publicação sem a confirmação da pessoa.

## 9. Recuperação em clone novo

O clone traz `spock.yaml`, `spock.lock` e os arquivos versionados. O Spock lê o manifesto, confere os hashes, aponta o que foi
editado, está ausente ou tem segredo, e lista o que falta na máquina. Autorizar a pasta continua sendo um gesto da pessoa na
janela de pastas do aplicativo (decisão de segurança, ADR-0017). O índice é reconstruído na primeira busca.

## 10. Limites conhecidos

- A autorização da pasta no clone não é automática, de propósito.
- O índice não é portátil; é reconstruído por máquina.
- Provado com git real e um GitHub falso (testes), sem a rodada com agente e provedor reais.
- Arquivos do Harness editados à mão no projeto não são levados; a pessoa os revisa e roda o Configurar de novo se quiser.
- Atualização de uma tarefa já criada não é automática: descartar e preparar de novo.
