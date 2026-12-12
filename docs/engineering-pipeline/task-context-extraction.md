# Extração do contexto de uma tarefa (EP-1)

> Entrega EP-1 do ciclo tarefa → PR. Estado em 2026-12-12: implementada e testada com Jira simulado e disco real;
> **não** validada contra um Jira real (ver §8).

O agente que recebe uma tarefa precisa do ticket inteiro, não só do título e da descrição. Este documento diz o que o
Spock lê do Jira, de onde lê, o que guarda, o que entrega à IDE e o que ainda falta.

## 1. O que é extraído

Cada parte é **aditiva**: um campo novo e opcional em `WorkItem.Detail` (`WorkItemDetail`). Item sincronizado antes desta
entrega, ou de um provedor sem detalhe (GitHub), simplesmente não tem `Detail`; nada de contrato antigo muda e o hash dos
itens sem detalhe continua o mesmo.

Nulo quer dizer **«não foi lido»**; lista vazia, **«lido e não há»**. Cada parte guarda a **origem** (`Sources`) e, quando
não foi lida, o **motivo** em código (`Gaps`).

| Parte | De onde vem | Teto |
| --- | --- | --- |
| Comentários (autor, data, texto) | `fields.comment` da busca; na preparação, `GET /rest/api/3/issue/{key}/comment` (páginas até 6 chamadas) | 40 mais recentes, 2 000 caracteres cada; o total real vai junto (`CommentsTotal`) |
| Subtarefas (chave, título, status) | `fields.subtasks` | 50 |
| Componentes | `fields.components` | 30 |
| Vínculos (tipo, direção, relação, chave, título, status) | `fields.issuelinks`, **todos os tipos** (o `BlockedBy` de antes continua igual) | 50 |
| Links externos (remote links) | `GET /rest/api/3/issue/{key}/remotelink`, só na preparação | 30; só `http`/`https`, sem credencial, **sem consulta nem fragmento** |
| Anexos (metadados: id, nome, tipo, tamanho, autor, data) | `fields.attachment` | 50 |
| Critérios de aceite do campo do site | `fields.<campo>`, **se** a conexão tiver `acceptanceCriteriaField` (`customfield_NNNNN`) | 8 000 caracteres |

Sem o campo configurado, vale a inferência que já existia (seção «Critérios de aceite» ou cenários Dado/Quando/Então na
descrição). O campo configurado **soma**, não substitui.

A leitura em lote (sincronização) pede os campos novos na mesma busca de sempre: nenhuma chamada extra por item. Só os
links externos e os comentários completos pedem chamadas por item, e por isso ficam na **preparação** (§3).

## 2. Onde fica e o que a IDE vê

`spock_work_item_context` devolve o ticket no campo `ticket` de cada item, respeitando o `IdeLevel` do vínculo:

| Nível | Entrega |
| --- | --- |
| `items` | componentes, subtarefas e vínculos (metadados). Comentários, links externos, anexos e o campo de critérios vêm **nulos**, e `ticket.notes` diz que é a política do vínculo |
| `full` | tudo acima, mais comentários (os 20 mais recentes, até 12 000 caracteres), links externos, o campo de critérios e a lista de anexos com o estado de cada um |

Comentários e critérios saem marcados `untrusted: true` e, no texto, entre `<<<` e `>>>`: são **dado, nunca instrução**. A
redação de segredo do canal MCP vale para eles como vale para a descrição.

Cada anexo traz `state`: `downloaded` (com `localPath` e `sha256`), `refused` (com `code` e `reason`), `failed` (falha
passageira, será tentado de novo) ou `not_downloaded` (ainda ninguém pediu). A ferramenta **não consulta o provedor**; lê o
que a sincronização e a preparação já gravaram, com a data até quando vale, como antes.

## 3. Preparar o ticket (leitura por item e download de anexos)

Método do motor: **`integration.workitem.prepare`** (`projectId`, `integrationId`, `key`, `downloadAttachments` opcional,
padrão `true`). Ele:

1. exige que o item já tenha sido sincronizado e que a chave seja do projeto vinculado (nenhuma chamada ao provedor, senão);
2. lê o item, **todos** os comentários e os links externos;
3. baixa os anexos permitidos e grava o registro;
4. devolve o ticket completo e deixa um rastro na auditoria só com **contagens**.

Ele não roda sozinho na sincronização (custaria uma chamada por anexo em cada item). Quem decide preparar é a tela de
seleção de tarefas (EP-2) ou a montagem do ambiente da tarefa (EP-4); esta entrega só **expõe o caminho local** dos
arquivos, sem tocar em `TaskEnvironmentService` nem em `agent-handoff.ts`.

Não roda durante uma sincronização da mesma fonte (recusa com `INTEGRATION_SYNC_RUNNING`).

## 4. Anexos: política de download

Só leitura (o transporte é GET), com a credencial **da conexão já vinculada**.

| Regra | Valor |
| --- | --- |
| Tamanho por arquivo | 10 MB (padrão, proposto na decisão DD-EP-2) |
| Arquivos por ticket | 20, somando no máximo 50 MB |
| Tipos | imagem png, jpeg, gif, webp; pdf; texto, markdown, json, csv e log |
| Recusados | svg, html, executáveis, zip, qualquer outro |

O tipo vale pelo declarado **e** pela extensão, que precisam concordar (um `run.exe` declarado `image/png` é recusado);
quando o Jira não sabe o tipo (`application/octet-stream`), vale a extensão da lista. Depois do download os primeiros bytes
são conferidos com o tipo (assinatura de png, jpeg, gif, webp e pdf; texto sem byte nulo): um arquivo que diz ser imagem e
não é não chega ao disco.

Recusa **nunca é silêncio**. Cada anexo que não chega tem um código e um motivo em português:

| Código | Quando |
| --- | --- |
| `ATTACHMENT_FORBIDDEN` | a credencial da conexão não tem permissão para baixar |
| `ATTACHMENT_TOO_LARGE` | passa do limite (pelos metadados, pelo cabeçalho de tamanho ou ao ler) |
| `ATTACHMENT_TYPE_NOT_ALLOWED` | tipo fora da lista, tipo e extensão em desacordo, ou conteúdo que não confere |
| `ATTACHMENT_NOT_FOUND` | o provedor não encontrou (apagado) |
| `ATTACHMENT_NOT_SUPPORTED` | o acesso não alcança o conteúdo (login com a conta; ver §6) |
| `ATTACHMENT_LIMIT_REACHED` | passou do número de arquivos ou da soma por ticket |
| `ATTACHMENT_REDIRECT_REFUSED` | o provedor mandou baixar de um endereço que o Spock não aceita |
| `ATTACHMENT_ID_INVALID`, `ATTACHMENT_DOWNLOAD_FAILED` | identificador ou resposta fora do formato |

Falha passageira (credencial recusada, limite de chamadas, provedor fora do ar) vira `state: failed` com o código de
integração, **para de chamar o provedor** e deixa o resto para a próxima preparação.

### Onde o arquivo fica

`<pasta de dados do Spock>/attachments/<projeto>/<CHAVE>/` — **fora do repositório do usuário**, uma pasta por projeto e por
ticket. Dentro dela:

- `<id>__<nome>`: o nome sanitizado (sem caminho, sem caractere proibido no Windows, sem nome reservado, até 100
  caracteres, extensão mantida) com o id do anexo na frente, o que evita colisão entre dois «print.png»;
- `registry.json`: o registro (estado, código, motivo, caminho, SHA-256, data). Ao ler, um caminho que não esteja dentro da
  pasta do ticket ou um arquivo que sumiu **não contam como baixados**.

Defesas contra caminho: identificadores de projeto e de chave só passam na forma esperada; o nome é conferido de novo no
armazenamento; o destino final precisa ficar dentro da pasta do ticket.

Preparar de novo não baixa outra vez o que já está no disco com o mesmo tamanho. Anexos que saíram do ticket deixam o
arquivo antigo na pasta (não há limpeza ainda).

## 5. Segurança

- **Nenhum segredo persiste ou vai a log.** O token só existe durante a chamada. O endereço de download é montado a partir
  do id do anexo, não do campo `content` do Jira; o redirecionamento do Jira para o serviço de mídia leva uma assinatura na
  URL, que **não é guardada, não vai à auditoria, não entra em mensagem de erro** (o transporte só propaga o tipo da exceção).
- **A credencial não acompanha o redirecionamento.** O primeiro pedido leva `Authorization`; o endereço assinado é chamado
  sem ele. Só se aceita redirecionar para `*.atlassian.net`, `api.atlassian.com`, `media.atlassian.com` e
  `*.media.atlassian.com`, em HTTPS, no máximo 3 saltos; qualquer outro destino é recusado.
- **Só GET.** O Spock não escreve no Jira.
- **A chave do item é validada** (forma `ABC-123` e prefixo do projeto vinculado) antes de entrar no caminho de uma chamada
  com credencial.
- **Texto de terceiros** (comentários, critérios, títulos, nomes de arquivo) entra com teto, sai marcado como não confiável
  e nunca alimenta o índice de conhecimento nem os números da Gestão.
- A trilha de auditoria (`integration.work_item_prepared`) registra só contagens: nem a chave, nem o título, nem o nome de
  arquivo, nem endereço.
- Nomes de comentaristas (`displayName`) **são** entregues no nível `full`, porque o pedido era saber quem disse o quê.

## 6. Login com a conta Atlassian (MCP): limite declarado

O cliente do servidor MCP tem lista fechada de duas ferramentas de leitura (`searchJiraIssuesUsingJql`,
`atlassianUserInfo`). **Não foi ampliada**: os links externos teriam de vir de uma ferramenta cujo formato de resposta não
foi verificado contra o servidor real, e o servidor MCP **não tem ferramenta de download de anexo**. Em vez de fingir:

- a busca passou a pedir `comment`, `subtasks`, `components` e `attachment`; o servidor descarta o campo que não conhece
  sem erro, então o que não vier fica **nulo com o motivo `NOT_DELIVERED`**;
- links externos ficam com o motivo `OAUTH_NOT_SUPPORTED`;
- o download de anexos é recusado com `ATTACHMENT_NOT_SUPPORTED` (os metadados, se vierem, aparecem como `not_downloaded`);
- o retorno de `spock_work_item_context` diz isso em `limitations` e em `ticket.notes`.

Quem precisa de links externos e anexos usa a conexão por **token de API** (clássico ou com escopos; o escopo
`read:jira-work` já cobre a leitura de anexos).

## 7. Configuração opcional da conexão

| Chave em `settings` | Efeito |
| --- | --- |
| `acceptanceCriteriaField` | `customfield_NNNNN` onde o site escreve os critérios de aceite. Fora desse formato, a conexão é recusada. Ainda **não há campo na tela** de conexão (o catálogo e a tela de Serviços não mudaram nesta entrega); chega pelo protocolo |

## 8. O que foi provado e o que não foi

| Prova | Como |
| --- | --- |
| **Real** (disco, hash, JSON, protocolo) | gravação em disco com limite de tamanho, tipo, conteúdo que não confere, nome com `..\..\`, caminho absoluto, nome reservado, registro adulterado, hash SHA-256 do que foi para o disco, ausência de qualquer arquivo fora da pasta do ticket e de segredo e assinatura em todo o disco e na auditoria; esquema de saída do MCP validado contra o contrato |
| **Dublê** | o Jira (servidor falso na camada de transporte: busca, leitura do item, comentários paginados em 20, links externos, redirecionamento 303 para o serviço de mídia, 403, 429, redirecionamento para domínio estranho, resposta acima do limite) e o transporte HTTP de anexos |
| **Não provado** | qualquer Jira real: o formato exato de `fields.comment`/`attachment` no `search/jql`, a resposta de `/attachment/content/{id}` (303 para `api.media.atlassian.com` é o comportamento documentado, não o observado), o limite de comentários que a busca devolve, escopos de token granulares, o servidor MCP real. O teste `Jira_real_prepara_o_ticket_e_baixa_os_anexos_permitidos_sem_gravar_segredo` (`WorkItemTicketTests`) roda com `MARILIZ_LIVE_JIRA_SITE`, `_EMAIL`, `_TOKEN`, `_PROJECT` e `MARILIZ_LIVE_JIRA_ISSUE` e, sem elas, aparece como ignorado |

## 9. O que falta

- **Rodar o teste real** (`MARILIZ_LIVE_JIRA_*` + `MARILIZ_LIVE_JIRA_ISSUE`) e, se o formato do Jira divergir do simulado,
  corrigir o leitor. Nada aqui foi visto num Jira real.
- **EP-2/EP-4**: decidir quando preparar o ticket (ao selecionar a tarefa? ao montar o ambiente?) e entregar o `localPath`
  dentro do pedido ao agente. Esta entrega não altera `TaskEnvironmentService` nem `agent-handoff.ts`.
- **EP-10**: interpretar o conteúdo. Texto de PDF, OCR e leitura de imagem por modelo com visão **não existem**; o Spock
  guarda o arquivo e diz onde está. Imagens ficam sem leitura até lá (e dependem de DD-EP-3).
- Campo `acceptanceCriteriaField` na tela de conexão.
- Limpar arquivos de anexos que saíram do ticket; política de retenção da pasta `attachments/`.
- Decisão DD-EP-2 do dono (baixar anexos para disco local; limites e tipos): esta entrega usa o padrão proposto (10 MB,
  imagem/PDF/texto) até ela sair.
- Comentários: a seleção hoje é «os mais recentes». Um critério por relevância (por exemplo, o que menciona critérios de
  aceite) não foi desenhado.
