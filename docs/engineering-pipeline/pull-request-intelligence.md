# Inteligência de pull request, guarda de merge (EP-5) e operações no provedor (EP-12)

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

## 2. O que o Spock faz e não faz

**Lê** o pull request (seção 1) sem pedir nada à pessoa. **Escreve** no provedor Git só nas seis operações da seção 7, só a pedido
da pessoa, uma por vez, cada uma com a própria confirmação na tela (decisão do dono **DD-EP-1**, 2026-12-13). O Spock **não**:

- escreve no provedor sem a pessoa: não há merge automático, aprovação automática nem ação disparada pelo agente (nenhum método de
  escrita está no MCP nem no Boot);
- tem um modo "sem confirmação": o nível de confirmação é configurável por ação no motor, mas o único valor que existe é `always`
  (seção 7.3);
- mescla junto de uma aprovação: o merge é sempre uma confirmação separada;
- escreve no Jira, nem em provedores que não sejam o GitHub;
- comenta em linha de código (revisão por linha) nem ressincroniza o PR por webhook.

O agente continua abrindo o PR com o login dele quando a pessoa quiser; o hook (seção 4) continua recusando `gh pr merge` e push
para branch protegido feitos pelo agente.

## 3. Três decisões diferentes

| Decisão | Quem toma | O que significa | O que **não** significa |
|---|---|---|---|
| **Aprovar a avaliação do Spock** | a pessoa, no Spock | "o relatório do Spock (revisão, critérios, juízes) está certo e pode seguir" | não aprova o PR no GitHub e não mescla |
| **Aprovar o pull request** | a pessoa (ou quem a regra do repositório exige), no GitHub **ou** pelo Spock, com confirmação própria (EP-12) | uma revisão registrada no PR; pode ser exigida pela proteção do branch | não aprova a avaliação do Spock e não mescla |
| **Fazer o merge** | a pessoa, no GitHub **ou** pelo Spock, com confirmação própria e separada (EP-12) | o código entra no branch base | nunca vem encadeado a uma aprovação; o agente é impedido pelo hook (seção 4) e não tem método para isso |

O painel do PR e os diálogos repetem isso com avisos fixos. Cada decisão tem o próprio botão, o próprio diálogo e o próprio
token de confirmação: o token de uma não vale para outra. Um agente que veja "avaliação aprovada" não tem, por isso, nenhuma
autorização para aprovar ou mesclar.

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

## 5. Operações de escrita no provedor (EP-12)

Provedor: **GitHub**, atrás de `IPullRequestProvider` (outros provedores ficam para outra entrega). Métodos do protocolo, só para a
interface (`management.pullrequest.prepare`, `.confirm`, `.cancel`; o ator é o do **canal**: só a interface, com a credencial da sessão, é
`person`; os outros canais recebem `ACTOR_NOT_PERMITTED`, e um `actor` do corpo que diverga do canal também. Ver
[actor-authentication.md](actor-authentication.md)).

### 5.1 Duas etapas, sempre

1. **Revisar** (`prepare`): o motor lê o provedor (só leituras), avalia as pré-condições e devolve **exatamente** o que seria enviado
   (título, texto, rascunho, método de merge), o repositório, o PR, o efeito e o que a ação *não* é. Nada é escrito.
   Se `canConfirm` é falso, não existe `confirmationId`: não há o que confirmar.
2. **Confirmar** (`confirm`): a pessoa vê a revisão e confirma. O motor reavalia as pré-condições (o PR pode ter mudado) e só então
   envia ao provedor.

| Operação | Texto | Pré-condições além das comuns |
| --- | --- | --- |
| `create` | rascunho do Spock (tarefa, arquivos da branch e evidências do ciclo, ver 5.7), editável | branches de origem e destino existem, há commits entre elas, não há PR aberto para a mesma branch (idempotência), branch bate com a tarefa |
| `update` | título e descrição | PR aberto |
| `comment` | comentário escrito pela pessoa | PR aberto |
| `approve` | comentário opcional | PR aberto, não é rascunho, não é PR da própria conta |
| `request_changes` | motivo obrigatório | PR aberto, não é rascunho, não é PR da própria conta |
| `merge` | nenhum | aberto, fora de rascunho, mesclável (sem conflito), checks lidos e passando, sem alterações pedidas por revisor, commit revisado = commit atual, método permitido pelo repositório |

Comuns: permissão da conta (lida de `permissions`/escopos do token), repositório não arquivado, conteúdo sem segredo.

### 5.2 Confirmação de uso único

Token em memória, ligado a **projeto, integração, ação, alvo (número ou branch), ator e hash SHA-256 do conteúdo canônico** (e ao
commit, em aprovar, pedir alterações e mesclar). Validade de 5 minutos (2 no merge). Consome-se na primeira tentativa:

- confirmar com outro conteúdo, outra ação, outro PR, outro projeto ou outro ator **queima** o token (`PR_CONFIRMATION_MISMATCH`);
- reusar (`PR_CONFIRMATION_USED`), expirar (`PR_CONFIRMATION_EXPIRED`) ou revisar de novo a mesma ação no mesmo alvo (o token antigo
  deixa de valer) obrigam a revisar outra vez;
- o token de *aprovar* não confirma *mesclar*, nem o contrário: o merge é sempre uma confirmação separada e a tela exige ainda uma
  caixa de ciência ("o Spock não desfaz o merge").

### 5.3 Nível de confirmação por ação

`PrConfirmationPolicy` (arquivo opcional `pr-confirmation.json` na pasta de dados do motor, `{"actions":{"comment":"always"}}`).
O padrão e o **único valor existente** é `always`; qualquer outro valor (`none`, `auto`…) volta para `always`. O merge não
depende desta tabela. Não existe nem foi pedido modo automático.

### 5.4 Segurança

- **Credencial**: só a do armazenamento já usado pelo conector; vai apenas no cabeçalho `Authorization`. Nunca em log, trilha,
  resultado, erro, corpo do PR ou URL (teste com segredo sentinela em todas as saídas).
- **Transporte**: `IProviderWriteTransport` separado do transporte de leitura (que continua só `GET`). Só `POST`/`PATCH`/`PUT`, só
  HTTPS, corpo até 1 MiB, 30 s, sem seguir redirecionamento.
- **Erros do provedor** viram códigos estruturados (`PR_PERMISSION_DENIED`, `PR_BRANCH_PROTECTED`, `PR_NOT_MERGEABLE`,
  `PR_CONFLICT`, `PR_VALIDATION_FAILED`, `PR_RATE_LIMITED`, `PR_NETWORK`, `PR_TIMEOUT`…); o texto do provedor só classifica e nunca
  é repetido. Proteção de branch é recusa clara: o Spock não tenta contornar.
- **Auditoria** (`integration.pullrequest_write`): quem, ação, PR, resultado, `taskId`; sem texto do PR e sem credencial.
- **Agente**: nenhum método de escrita aparece no MCP nem no Boot (teste de isolamento do EP-11 estendido); o hook de política não
  mudou.
- **Conteúdo**: texto com padrão de segredo é recusado antes de ir ao provedor (`PR_CONTENT_SECRET`).

### 5.5 Ligação com o ciclo da tarefa

Ao criar ou atualizar, o motor registra o artefato "PR criado/preparado" na `PipelineTask` (número, URL, branch, hash do corpo,
origem `spock`) e conclui o passo do PR pela guarda existente. Se o passo já está concluído, a guarda não aceita outra saída: a
resposta traz `cycle.registered = false` com a nota, e o passo **não** é reaberto. O merge só registra um artefato auxiliar
`pr_merge`; não muda o estado dos 16 passos.

### 5.6 Tela

`features/pr-actions` (diálogos) montada no painel do PR (`writable`) e, para criar, na Execução. Botões distintos: **Criar PR**,
**Comentar**, **Aprovar PR no provedor**, **Pedir alterações no provedor**, **Mesclar PR** (grupo separado, vermelho). Cada diálogo
mostra o texto exato, o repositório e o PR, as pré-condições (ok/pendente/bloqueada com motivo), o efeito e, no merge, o resumo e a
caixa de ciência. Editar depois de revisar invalida a revisão. A decisão sobre a entrega (EP-11) diz que aprovar o PR e mesclar são
ações do painel do PR, com confirmação própria.

### 5.6b Escolher a base ao criar (defeito #4 da prova real)

O diálogo de **Criar PR** tem o campo «Branch de destino (base)». O padrão é a base do ambiente da tarefa (`taskenv.status`,
`base`, sem o prefixo `origin/`), que é a branch de onde a worktree partiu; sem ambiente, o campo vem em branco. A pessoa pode
trocar. A base vai em `management.pullrequest.prepare` (parâmetro `base`, que o método já aceitava) e:

- **entra no hash do conteúdo**: outra base dá outro hash, a revisão e o token da base anterior deixam de valer
  (`PR_CONFIRMATION_EXPIRED`), e o hash de uma base não confirma a outra (`PR_CONFIRMATION_MISMATCH`). A confirmação nunca leva
  base: vale a que a pessoa viu;
- **é validada** como nome de branch antes de qualquer chamada ao provedor: sem `..`, caracteres de controle, espaços, `;`,
  barra no fim, `.lock`, nem `-` na frente (este último passava até aqui e agora é recusado, também para a origem);
- **é conferida no provedor** na revisão: se não existe, a pré-condição «Branch de destino» fica bloqueada e não há token;
- em branco, o motor usa a branch padrão do repositório e mostra qual foi na revisão.

A base só vale ao criar: nas demais ações ela é recusada (`PR_INVALID_INPUT`), como `head` e `draft`.

### 5.7 O rascunho que o motor gera (título e corpo)

Ao criar sem título nem texto, o motor (`PullRequestDraftBuilder`) monta o rascunho **por regra, sem modelo**, só do que ele já sabe. A pessoa não precisa escrever
nada para ter um PR com conteúdo, e continua podendo editar tudo: o texto editado vira outra revisão, com outro hash, e o token do rascunho anterior deixa de valer
(5.2). Nada disto relaxa o EP-12: criar e atualizar seguem só pela pessoa, com confirmação de uso único por ação.

| Seção | De onde vem | Quando falta |
| --- | --- | --- |
| Título | chave da tarefa + título do item sincronizado; sem tarefa, o nome da branch | usa a branch |
| O que muda | diff **real** da branch da tarefa contra a base do ambiente (`TaskBranchChanges`, só leitura do git): contagem de criados, modificados, removidos e renomeados, linhas `+`/`-`, áreas (primeira pasta) e os nomes. **Nunca o conteúdo** | "Não informado: o Spock não conseguiu ler os arquivos…" (sem ambiente pronto ou sem git) |
| Testes | artefato de testes da tarefa; observado: execuções, aprovadas e falhas e, da revisão, ferramenta e resultado de cada verificação de teste | "Não verificado pelo Spock" (nada registrado) ou "declarado pelo agente; o Spock não observou" |
| Revisão e juízes | registro da revisão da Qualidade: veredito, achados, e por juiz o nome, regra ou modelo, veredito, razão e **critérios** | "Não verificado pelo Spock" ou "declarado… o Spock não conferiu" |
| Contexto usado | registro da entrega de contexto: fontes por seção, orçamento, e cada item **omitido com o motivo** | "Não informado" ou "declarado…" |
| Ativos de inteligência usados | o que o preparo gravou na branch (por categoria) e o conhecimento e as decisões entregues ao agente | ver abaixo |
| Riscos e pendências | tudo o que não está observado e aprovado: artefato ausente ou só declarado, testes com falha, revisão reprovada ou com achados a conferir, juiz de regra que não rodou, evals do Harness incompletos ou falhos, **avaliação da entrega incompleta, bloqueada ou não fresca**, revisão de outro commit, leitura parcial do diff | "Nenhum risco ou pendência nas evidências que o Spock leu" (não substitui a revisão de uma pessoa) |
| Evidências do ciclo | referências (tipo, fatos, origem, 12 caracteres do hash) | "Nenhuma evidência registrada" |

Regras que o texto cumpre:

- **Observado × declarado.** `basis=observed` (o motor leu e calculou) aparece como "observado pelo Spock"; `basis=declared` aparece como "declarado pelo agente" (ou
  "pela pessoa") e **nunca** vira resultado: um artefato declarado não aponta para o registro do motor, então o rascunho não lê revisão, entrega nem testes por ele.
- **Nunca conteúdo nem segredo.** Só nomes de arquivo e contagens. Não entram: diff, trecho de achado, comando das verificações, saída de log, texto do contexto. O
  corpo ainda passa pela varredura de segredos de sempre (`PR_CONTENT_SECRET`) antes de haver token. Nomes de arquivo, de juiz e razões saem em uma linha, sem
  caractere de controle e sem o acento grave que fecharia o código do Markdown.
- **Nunca inventar.** Sem o dado, o texto diz "não informado" ou "não verificado pelo Spock". Não há resumo escrito por modelo: o resumo é a contagem e as áreas.
- **Só o commitado.** O PR leva o que está na branch: alteração na worktree sem commit não entra na lista.
- **Tamanho.** Cada lista tem teto ("e mais N"), e o corpo todo é cortado no limite do provedor (20 000 caracteres), com um aviso.
- **Ativos de inteligência: só o que o motor prova.** O Spock prova o que **gravou** na branch (registro do preparo) e o que **entregou** ao agente (registro da
  entrega de contexto). O uso efetivo de regras, skills do Harness e ferramentas MCP pelo agente durante a tarefa **não é rastreado hoje**, e o texto diz isso em vez
  de listar. A seção "Inteligência do projeto (Spock)" (arquivos do commit exclusivo) continua como antes.

Não mudou nenhum contrato do protocolo: `management.pullrequest.prepare` devolve o mesmo `PrProposal`; só o `content.text` gerado ficou mais rico.

## 6. O que foi provado de verdade e o que não foi

**Executado de verdade:**

- o hook: o script Python real roda nos testes (`HookScriptTests`, `AgentPolicyTests`) com o payload que o Claude Code envia, para
  mais de 70 variações (aspas, espaços e tabulações, `--auto`, `-R`/`--repo`, `bash -c`, PowerShell, merge por API e GraphQL,
  push explícito e implícito, worktree) e para os falsos positivos que não podem bloquear (mensagem de commit, corpo de PR, ler o
  PR, `git push origin feature/x`);
- o parsing e o contrato: fixtures `pullrequest-detail*.json` e `pr-ops-*.json` geradas pelo motor e conferidas pelo Zod da
  interface; a tela é testada com essas fixtures, com texto hostil, com erro e com tentativa de novo;
- o rascunho gerado (5.7): o texto por regra com tarefa toda observada, só declarada, sem testes, sem juízes, com avaliação incompleta e sem leitura do diff; a
  prova de que nenhum conteúdo de arquivo, comando, log nem segredo entra no corpo; e a leitura do diff **com git e worktree reais** (criado, modificado e
  removido, só nomes e contagens). Os registros de revisão e de entrega de contexto desses testes são montados em memória, não saíram de uma rodada real;
- a escrita (EP-12), **contra um GitHub falso com estado** (`FakeProviderRepo`, em processo): cada operação e cada falha (401, 403,
  SSO, 404, 409, 422, 429, 5xx, rede, tempo esgotado, branch protegido, checks pendentes, PR fechado ou rascunho), a idempotência,
  o token (uso único, validade, hash, outra ação, outro PR, outro projeto, outro ator), o merge não encadeado, a independência
  entre aprovar a avaliação do Spock, aprovar o PR e mesclar (nenhuma chamada ao provedor na avaliação), a trilha, o artefato na
  tarefa, a ausência do segredo sentinela, `HttpsProviderWriteTransport` com manipulador falso, e a varredura de parâmetros hostis
  pelo processo real do motor.

**Só com dublê (nada disto foi provado contra o GitHub real):**

- o GitHub: leitura e escrita foram testadas contra transportes falsos que reproduzem a forma da API. **Nenhum PR real foi lido,
  criado, comentado, aprovado nem mesclado. Nenhum branch real foi usado.** Mensagens reais de erro, regras de proteção, merge
  queue, `mergeable_state` e escopos de token fine-grained do GitHub podem diferir do dublê;
- a tela: **não foi vista no aplicativo real**; só em teste de componente.

## 7. Pendências

- Ver o painel e os diálogos no aplicativo real, com um PR de verdade (diff longo, checks falhando, comentários antigos).
- Provar a escrita com GitHub real, em repositório de teste, com token de escopo mínimo e um branch protegido (EP-14).
- Testar o conector com GitHub real, em repositório privado e com token sem permissão para ver os checks.
- **Decisão pendente:** outro nível de confirmação (por exemplo, dispensar a confirmação de comentário). Hoje só existe `always`.
- **Decisão pendente:** revisão em linha de código (comentários por arquivo e linha na revisão).
- **Decisão pendente:** outros provedores Git (GitLab, Azure DevOps, Bitbucket) atrás de `IPullRequestProvider`.
- `actor` deixou de ser declaração do cliente: o motor o deriva do canal (credencial por sessão) e recusa os métodos de escrita fora do
  canal da pessoa. **Limite que fica:** um processo do mesmo usuário que sobe um motor próprio com credencial própria ou edita os
  arquivos de dados não é barrado pelo motor ([actor-authentication.md](actor-authentication.md), §4); a escrita no provedor também
  segue sem método no MCP/Boot.
- Lista de branches protegidos configurável, ou lida do GitHub, se a lista fixa do hook se mostrar curta.
- Cursor e Codex: sem hook, só texto; avaliar se o Spock pode orientar a regra de proteção do repositório.
