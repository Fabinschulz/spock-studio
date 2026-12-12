# Inteligência de pull request e guarda de merge (EP-5)

O Spock lê o pull request da tarefa no GitHub e mostra o que aconteceu nele (commits, diff, checks, revisões, comentários) sem
a pessoa sair do aplicativo. Na outra ponta, o hook de política do Claude Code recusa que o agente faça merge. As duas partes
são **só leitura e só recusa**: nada aqui escreve no GitHub.

## 1. O que o Spock lê

Método do protocolo: `management.pullrequest.detail` (params `projectId`, `number`, opcionais `integrationId`, `key`, `branch`).
Responde `{ view }`; contrato em `contracts/fixtures/golden/pullrequest-detail.json` (leitura completa) e
`pullrequest-detail-partial.json` (leitura em que o provedor negou ou limitou partes), schema em
`desktop/ui/src/shared/schema/pull-request.ts`. Só há chamadas `GET` ao GitHub, com a conexão que a pessoa já cadastrou em Serviços.

| Parte | O que traz |
|---|---|
| Cabeçalho | repositório, número, título, autor, estado (rascunho, aberto, mesclado, fechado), `base ← origem`, sha da ponta, descrição, datas, estado de mesclagem, totais de arquivos, linhas e commits |
| Commits | sha, primeira linha da mensagem, corpo, autor, data |
| Arquivos | caminho, estado (novo, alterado, removido, renomeado...), linhas a mais e a menos, caminho anterior e o **diff (patch)** |
| Checks | nome, estado, resultado, endereço da página do check (só `https`), hora em que terminou, mais o estado combinado dos status do commit |
| Revisões | quem revisou, o resultado (aprovou, pediu mudanças, comentou, dispensada), revisões pedidas e ainda sem resposta |
| Comentários | os presos a uma linha do diff (arquivo, linha, lado, "trecho já mudou"), o texto das revisões e a conversa geral |
| Tarefa ligada | a chave do Jira, **só** quando a branch ou o título do PR a trazem e o Spock já sincronizou a tarefa (ou o chamador a informou e a branch confere) |

Na tela, o painel (`desktop/ui/src/features/pull-request/`) abre pela ação **Ver o PR no Spock** da execução, depois que o PR da
tarefa foi encontrado. O diff usa o `DiffView` da `@mariliz/ui-kit`.

### Tetos

Nada é lido sem limite, e o que passa do limite **aparece dito** (`limitations` e `truncated`), não some.

| Limite | Valor |
|---|---|
| commits, arquivos, checks | 100 cada |
| comentários (soma das três origens) | 200, até 3 páginas por origem |
| diff por arquivo | 20 000 caracteres, cortado em fim de linha |
| diff de todos os arquivos juntos | 400 000 caracteres; o arquivo que sobra com menos de 200 caracteres de orçamento vai sem diff e marcado como cortado |
| descrição, comentário, mensagem de commit | 8 000, 2 000 e 600 caracteres |

O GitHub também não envia o diff de arquivos binários ou grandes demais: o arquivo vem com `patchOmitted` e a tela diz isso.

### Erros e lacunas: nunca silêncio

Cada parte é lida por conta própria. Se uma falha (permissão negada, limite de chamadas, indisponibilidade), a resposta traz o
resto e um item em `gaps` com a parte, o código do erro (`INTEGRATION_FORBIDDEN`, `INTEGRATION_RATE_LIMITED`...) e a explicação em
português. Ao bater no limite de chamadas ou na indisponibilidade, as leituras seguintes param e dizem "Esta parte não foi lida".
Um `404` do próprio pull request, ou a perda do login, falham a leitura inteira com o erro tipado, porque sem o PR não há o que mostrar.
Os status do commit que o GitHub nega viram uma limitação (os check-runs já lidos ficam).

### O que vem de fora é dado

Título, descrição, mensagens, diffs, comentários e nomes são **conteúdo de terceiros**. O conector tira caracteres de controle e
corta o tamanho; só endereços `https` sem usuário viram link; a tela mostra tudo como texto puro (nunca como marcação) e nada disso
vira instrução para o Spock nem para um modelo. A trilha de auditoria (`integration.pullrequest_read`) guarda o projeto, a fonte,
o número, as partes não lidas e o erro, **sem** conteúdo do PR e **sem** credencial; o token só vai no cabeçalho da chamada.

## 2. O que o Spock não faz

Neste módulo o Spock **não** cria nem atualiza pull request, não comenta, não aprova, não pede mudanças e não mescla. Não há
nenhum botão, método de protocolo ou chamada que escreva no provedor. Essas operações são a entrega **EP-12** do roteiro e
dependem da decisão **DD-EP-1** (o Spock pode escrever no provedor Git, e com qual confirmação?). Até lá, quem abre o PR é o
agente, com o login dele, e quem revisa e mescla é a pessoa, no GitHub.

## 3. Três decisões diferentes

| Decisão | Quem toma | O que significa | O que **não** significa |
|---|---|---|---|
| **Aprovar a avaliação do Spock** | a pessoa, no Spock | "o relatório do Spock (revisão, critérios, juízes) está certo e pode seguir" | não aprova o PR no GitHub e não mescla |
| **Aprovar o pull request** | a pessoa (ou quem a regra do repositório exige), no GitHub | uma revisão registrada no PR; pode ser exigida pela proteção do branch | não mescla |
| **Fazer o merge** | a pessoa, no GitHub | o código entra no branch base | nada do Spock faz isso, e o agente é impedido pelo hook (seção 4) |

O painel do PR repete isso com um aviso fixo. Um agente que veja "avaliação aprovada" não tem, por isso, nenhuma autorização para
aprovar ou mesclar.

## 4. A guarda de merge no hook

Arquivo: `runtime/Mariliz.Application/Assets/hooks/mariliz-policy.py` (o mesmo hook de política, instalado e conferido pelo
Harness). Ele roda antes de cada chamada de ferramenta do Claude Code (`Bash`, `PowerShell`, `Write`, `Edit`, `MultiEdit`,
`NotebookEdit`) e responde `deny` com uma mensagem que manda o agente **pedir à pessoa**.

| O hook recusa (`deny`) | Exemplos |
|---|---|
| `gh pr merge`, com qualquer opção | `gh pr merge 12`, `gh  pr   merge 12`, `gh pr merge --auto --squash`, `gh --repo o/r pr merge 12`, `GH.EXE PR MERGE 12` |
| merge pela API REST | `gh api -X PUT repos/o/r/pulls/12/merge`, `curl -X PUT .../pulls/12/merge`, `Invoke-RestMethod -Method Put -Uri .../pulls/12/merge` |
| merge pela API GraphQL | `mergePullRequest`, `enablePullRequestAutoMerge`, `enqueuePullRequest` |
| `git push` para branch protegido | `git push origin main`, `git push origin HEAD:main`, `git push origin x:refs/heads/main`, `git push --all`, `git push --mirror` |
| `git push` sem destino quando o branch atual é protegido | `git push`, `git push origin`, `git push origin HEAD` estando em `main` |
| push forçado para branch protegido | `--force`, `--force-with-lease`, `-f`, `+refspec` para um deles |

Branches protegidos (nomes fixos): `main`, `master`, `develop`, `development`, `trunk`, `production`, `prod`, `release/*` e
`releases/*`. Push forçado para qualquer **outro** branch continua pedindo confirmação (`ask`), como antes. Ler o endereço de merge
sem `PUT` (`gh api repos/o/r/pulls/12/merge`, que só diz se já foi mesclado) continua liberado.

**Como o hook lê o comando.** Para as regras de merge e push ele tira aspas e espaços repetidos (`gh "pr" 'merge'` vira
`gh pr merge`), separa `;`, `&&`, `||`, `|` e olha o argumento de `bash -c`, `sh -lc`, `pwsh -Command`, `cmd /c` e `eval` como um
comando. Texto com espaços entre aspas fora desses casos é **dado**: `git commit -m "proibe gh pr merge"` e
`gh pr create --body "depois alguem roda gh pr merge"` passam. O branch atual vem da leitura de `.git/HEAD` (também em worktree,
onde `.git` é um arquivo), sem chamar o git, para que o hook continue sem rede, sem processo e sem escrita.

### Onde a guarda vale, e onde não vale

- **Vale** para o Claude Code com o hook aplicado e registrado em `.claude/settings.json` (a validação do Spock confere o registro
  e executa o script com casos conhecidos, incluindo `git push origin main`, `gh pr merge` e merge pela API).
- **Não vale** para o Cursor nem para o Codex: eles não têm esse hook. Para eles, o pedido que o Spock monta
  (`agent-handoff.ts`) só diz, **em texto**, "Não faça merge". Isso orienta, não impede. A proteção real nesse caso é a regra do
  próprio repositório no GitHub (branch protegido, revisão obrigatória, ninguém com permissão de merge além das pessoas).
- **Não vale** para um comando que a pessoa digita no próprio terminal, nem para um script que faz o merge por dentro, nem para
  um comando escondido (base64, variável montada), nem para quem protege um branch com outro nome (a lista é fixa) ou troca de
  pasta no meio do comando (o branch atual é o da pasta em que a ferramenta roda).
- O hook é uma proteção de apoio, não um limite de segurança: o texto da "Política do hook" no aplicativo
  diz o mesmo.

## 5. O que foi provado de verdade e o que não foi

**Executado de verdade:**

- o hook: o script Python real roda nos testes (`HookScriptTests`, `AgentPolicyTests`) com o payload que o Claude Code envia, para
  mais de 70 variações (aspas, espaços e tabulações, `--auto`, `-R`/`--repo`, `bash -c`, PowerShell, merge por API e GraphQL,
  push explícito e implícito, worktree) e para os falsos positivos que não podem bloquear (mensagem de commit, corpo de PR, ler o
  PR, `git push origin feature/x`);
- o parsing e o contrato: fixtures `pullrequest-detail*.json` geradas pelo motor e conferidas pelo Zod da interface; a tela é
  testada com essas fixtures, com texto hostil, com erro e com tentativa de novo.

**Só com dublê:**

- o GitHub: o conector foi testado contra um transporte falso (`FakePullRequestApi`) que reproduz a forma da API (paginação,
  `403`, `429`, `404`, patches grandes). **Nenhuma leitura foi feita num pull request real do GitHub.**
- a tela: **não foi vista no aplicativo real**; só em teste de componente.

## 6. Pendências

- Ver o painel no aplicativo real, com um PR de verdade (diff longo, checks falhando, comentários antigos).
- Testar o conector com GitHub real, em repositório privado e com token sem permissão para ver os checks.
- Decidir DD-EP-1 e só então fazer EP-12 (escrita).
- Lista de branches protegidos configurável, ou lida do GitHub, se a lista fixa se mostrar curta.
- Cursor e Codex: sem hook, só texto; avaliar se o Spock pode orientar a regra de proteção do repositório.
