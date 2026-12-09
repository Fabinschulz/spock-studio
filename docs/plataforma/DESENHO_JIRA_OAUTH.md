# Desenho: conectar o Jira por login (OAuth), como o Claude faz

> Proposta de 2026-12-09. **Nada disto está implementado.** Os fatos sobre a Atlassian vêm das páginas oficiais lidas hoje
> (links na seção 9), de duas leituras públicas dos documentos de metadados do servidor (seção 2) e de uma **prova de
> viabilidade rodada no mesmo dia** (seção 2.1). O que não foi possível provar está marcado **não verificado**.

## 1. O problema

Hoje o Jira entra no Spock por **token de API colado** (e-mail + token), no modo clássico ou com escopos
([`JiraConnector`](../../runtime/Mariliz.Application/Integrations/Connectors/JiraConnector.cs)). Isso tem três custos:

- a pessoa cria e cola um segredo de longa vida;
- o token pessoal parado por 90 dias passa a ser revogado em 1º/03/2027 (a regra não vale para OAuth 2.0);
- o alcance do token clássico é o da conta inteira.

O Claude não usa token colado. Ele é cliente **MCP** do servidor `mcp.atlassian.com`, e a autorização é **OAuth 2.1 no
navegador**: a pessoa entra na conta Atlassian, escolhe o site e os escopos na tela de consentimento, e o cliente recebe um
token de acesso e um de renovação. Nada é colado. É esse fluxo que se quer no Spock.

## 2. O que existe do lado da Atlassian

São **duas portas de OAuth diferentes**. Elas não dão o mesmo token e não chamam a mesma API.

| | **A. Servidor MCP (Rovo)** | **B. App OAuth 2.0 (3LO)** |
| --- | --- | --- |
| O que o token acessa | Só `https://mcp.atlassian.com/v2/mcp`, por ferramentas MCP (JSON-RPC) | A API REST do Jira em `api.atlassian.com/ex/jira/{cloudId}`, a mesma que o conector já chama |
| Identidade do cliente | Registro dinâmico de cliente (DCR) ou documento de metadados de cliente | `client_id` e `client_secret` de um app registrado no console de desenvolvedor da Atlassian |
| Segredo do cliente | Não precisa: o servidor anuncia autenticação `none` e PKCE `S256` | **Exigido** na troca do código e na renovação |
| Escopos | `read:jira:agent-interface`, `search:jira:agent-interface`, `write:...`, `offline_access`, entre outros; leitura e escrita são escopos separados | `read:jira-work`, `read:jira-user`, `offline_access` (e os de escrita) |
| URL de retorno | Não documentada para clientes de terceiros (ver abaixo) | Fixa, cadastrada no app; porta aleatória não documentada |

### Verificado hoje (leitura pública, sem credencial)

- `https://mcp.atlassian.com/.well-known/oauth-protected-resource/v2/mcp` lista os escopos acima e aponta o servidor de
  autorização `auth.atlassian.com/<id>`.
- O documento de metadados desse servidor de autorização anuncia `registration_endpoint` (DCR), `code_challenge_methods_supported:
  ["S256"]`, `token_endpoint_auth_methods_supported` com `none`, `client_id_metadata_document_supported: true` e os fluxos
  `authorization_code` e `refresh_token`.

Ou seja: **tecnicamente a porta A aceita um cliente público com PKCE e sem segredo**, que é o que um app de desktop precisa.

### Lido na documentação

- **A:** a página de autorização do MCP diz que a tela de consentimento define quais apps e escopos o cliente alcança, e que o
  token vale "tipicamente" para um site (cloud ID). A lista de clientes suportados cita ChatGPT, Claude, Docker, Gemini e
  outros, sem dizer que é exaustiva nem como um cliente próprio entra. A solicitação ROVO-870 (app OAuth próprio e URLs de
  retorno próprias) está "Gathering Interest", sem resolução; o texto dela afirma que o servidor só aceita `localhost` e
  domínios de parceiros. Isso é fala de quem abriu o pedido, não da Atlassian.
- **B:** a troca e a renovação exigem `client_secret`; o fluxo é só de código de autorização; PKCE não aparece nos exemplos;
  a página diz que apps JavaScript e Electron autônomos ficam bloqueados pela falta de fluxo implícito; **o refresh token
  rotaciona** (cada uso emite um novo e desativa o anterior, com folga de reuso de 10 minutos) e expira por **90 dias de
  inatividade**. Um app é privado por padrão; para outras pessoas usarem é preciso ligar o compartilhamento, e o usuário vê um
  aviso de "não revisado" até a Atlassian revisar pelo processo do Marketplace. A página desaconselha instruir cada cliente a
  criar o próprio app.
- **Versão:** o endereço novo é `https://mcp.atlassian.com/v2/mcp`. A partir de 1º/03/2027 o uso do v1 passa a expor as
  ferramentas do v2, e **a credencial do v1 não vale no v2** (é outro recurso OAuth).

### 2.1 Prova de viabilidade (2026-12-09, script descartável, fora do produto)

Rodada com a autorização do dono, contra o site Jira dele e um projeto, **só leitura**. Registro do cliente, token e amostra
de itens foram apagados no fim; o token foi revogado no servidor (o `initialize` seguinte deu 401).

| Pergunta | Resultado |
| --- | --- |
| O DCR aceita retorno em `http://127.0.0.1:<porta>/callback` de um cliente de fora da lista? | **Sim** (HTTP 201). O registro devolveu um `client_secret` mesmo com `token_endpoint_auth_method: none`; a troca do código **não o usou** |
| Dá para entrar como cliente público, com PKCE e sem segredo? | **Sim.** Troca do código com `code_verifier`, HTTP 200 |
| Dá para pedir só leitura? | **Sim.** Pedidos `read:jira:agent-interface`, `search:jira:agent-interface`, `read:me`, `offline_access`; o token veio exatamente com esses |
| Validade e renovação | Acesso: **8 horas**. Refresh token: veio, **rotaciona** a cada uso, e o novo funcionou no MCP |
| Revogação | `POST https://auth.atlassian.com/oauth/revoke` com o refresh token: HTTP 200, e o token deixa de valer |
| O servidor MCP aceita o token? | **Sim.** `initialize` e `tools/list` (9 ferramentas: `getAccessibleAtlassianResources`, `atlassianUserInfo`, `getJiraIssue`, `listJiraIssueComments`, `searchJiraIssuesUsingJql`, `discover`, `executeRead`, `executeWrite`, `executeDestructive`) |
| A busca devolve o que o Spock usa? | **Quase tudo.** Veja abaixo |

**Busca (`searchJiraIssuesUsingJql`, `maxResults` 5, visões `full` e `evidence`)**

- Devolve `status` com categoria, `issuetype`, `assignee`, `labels`, `created`, `updated`, `description` em Markdown,
  `priority`, `fixVersions`, `issuelinks` (com tipo, `inward`/`outward` e a direção) e o **`changelog` completo**
  (`total` igual ao número de históricos; cada item de status com `fromString` e `toString`). É o mesmo formato que
  [`JiraConnector`](../../runtime/Mariliz.Application/Integrations/Connectors/JiraConnector.cs) lê pela REST.
- Paginação por `nextPageToken` e `isLast`, como na REST.
- A resposta vem embrulhada em `data`. O servidor **omite campos nulos**: `parent` só aparece no item que tem pai.
- **`resolutiondate` não apareceu em nenhum item, nem nos concluídos** (5 itens com categoria Done, nas duas visões), e
  `duedate` também não. Pode ser que o projeto não preencha resolução, ou que a ferramenta não exponha o campo; a prova não
  separa os dois casos, porque este token não chama a REST. Hoje o conector usa `resolutiondate` como data de fechamento.
- Descobrir o `cloudId` pela API (`getAccessibleAtlassianResources`) exige o escopo `read:account`, que a prova não pediu. O
  `cloudId` também aceita o endereço do site, que a pessoa já informa no formulário.

**O que a prova não cobre:** um único projeto e cinco itens por busca; nenhuma medição de tempo ou de limite de chamadas; a
URL de retorno fixa (a porta variável não foi testada); nenhum site com muitos itens; nenhuma conta sem permissão no projeto.

### 2.2 `resolutiondate` e `duedate` (segunda rodada, 2026-12-09)

Mesma conta e mesmo projeto, só leitura; token revogado e dados apagados no fim.

- **`resolutiondate`, `duedate` e `resolution` não são expostos.** Pedidos pelo nome em `fields` (na busca e em
  `getJiraIssue`, com e sem `fieldsByKeys`), nas visões `compact`, `evidence` e `full`, e com `["*all"]`: nenhum voltou. O
  servidor devolve um **conjunto fixo de campos por visão** e descarta o resto sem erro (`getJiraIssue` com campos explícitos
  devolve `fields: {}`). A visão `full` traz 20 campos: `assignee`, `comment`, `components`, `created`, `customFields`,
  `description`, `fixVersions`, `issuelinks`, `issuetype`, `labels`, `lastViewed`, `priority`, `project`, `reporter`,
  `status`, `statuscategorychangedate`, `summary`, `updated`, `versions` e `watches`.
- **`discover` não ajuda.** Nas consultas feitas ele devolveu operações de worklog, changelog, links remotos e metadados de
  tipo de item; nenhuma devolve o item cru nem esses campos. Não achei uma operação de "requisição REST" no catálogo.
- **Substituto para a data de fechamento: `statuscategorychangedate`**, presente na visão `full` (busca e `getJiraIssue`).
  Em 10 itens com categoria Done ele **coincidiu ao segundo** com a data da última transição de status do `changelog`. É a
  data em que o item entrou na categoria atual; para um item Done, é o fechamento (e, se foi reaberto e fechado de novo, o
  último). Difere de `resolutiondate` quando um item muda de status dentro da categoria Done sem passar por outra, o que não
  muda esta data, e quando a resolução é preenchida em outro momento que a transição; nenhum desses casos apareceu na amostra.
- **`duedate` não tem substituto.** O prazo do item não chega pelo MCP. Quem usa prazo no Jira perde esse dado no modo OAuth.
  Se o projeto da prova usa prazo, a prova não diz: nenhum item o devolveu, e o campo é filtrado de qualquer forma.

**Consequência para o conector:** no modo `oauth`, `ClosedAt` = `statuscategorychangedate` quando a categoria é Done, e
`DueDate` = nulo. A visão `full` é a que traz `changelog` e `statuscategorychangedate` juntos, então a busca de sincronização
usa `view: "full"`. O custo de tamanho da resposta nessa visão não foi medido.

### Ainda não verificado

1. Se uma **porta variável** no retorno é aceita pelo DCR (RFC 8252). O desenho abaixo registra a porta fixa por instalação
   até isso ser provado. A rodada do passo 4 não separou esta pergunta.
2. Se o PKCE vale no app 3LO da porta B (a prova não tocou a porta B).
3. ~~Tamanho/tempo da resposta na visão `full`~~ **medido no passo 4** (seção 7): 4 páginas de 50 itens em cerca de 6 s num
   projeto de 194 itens. O **limite de chamadas** do servidor continua sem medida.
4. Se o servidor passa a expor `resolutiondate` e `duedate` em outra versão: o MCP v2 é novo e os conjuntos de campos podem mudar.
5. A **renovação silenciosa** depois de 8 horas (o acesso dura 8 h): a rodada durou menos que isso, então a troca do refresh token
   rotativo só foi provada na prova de viabilidade e nos testes do motor, não no aplicativo ao vivo.

## 3. Opções

**A. Spock como cliente MCP da Atlassian (recomendada para tentar primeiro).** Sem segredo no app, mesmo modelo do Claude,
leitura e escrita por escopo. Custo: o conector deixa de falar REST e passa a falar MCP, e o resultado depende do item 2
acima. Risco: a Atlassian pode restringir clientes (item 1).

**B. App 3LO do Spock + REST.** Reaproveita quase todo o `JiraConnector` (muda só a autenticação: `Bearer` no lugar de
`Basic`, e o gateway já existe no modo com escopos). Custo: o `client_secret` precisa existir em algum lugar. Dentro de um app
instalado ele **não é segredo** (qualquer um extrai). Saídas: (i) embutir e aceitar isso, com PKCE se a Atlassian aceitar;
(ii) um pequeno intermediário hospedado que guarda o segredo, o que contraria "tudo fica neste computador" e cria
infraestrutura para manter; (iii) cada pessoa registra o próprio app, que é só um token com mais passos e a própria
Atlassian desaconselha. Também traz o aviso de "app não revisado".

**C. Manter só o token.** O token com escopos já cobre leitura segura e vale enquanto for usado; fica como o caminho de quem
não pode ou não quer fazer login.

**Recomendação (atualizada após a prova, seção 2.1):** seguir com A. O registro com retorno local, o login sem segredo, a
leitura só com escopos de leitura, a renovação, a revogação e o formato dos itens funcionaram. A questão que sobra é a data de
fechamento resolvido por `statuscategorychangedate` (seção 2.2); sobra o prazo (`duedate`), que não chega pelo MCP. B só volta
à mesa se perder o prazo for inaceitável, porque B carrega o problema do segredo no app. C continua como caminho de quem não quer fazer login.

## 4. Desenho da opção A

### 4.1 Fluxo

1. A tela de Serviços ganha, no Jira, o tipo **Entrar com a conta Atlassian** (ao lado de token com escopos e clássico). Sem
   campos de segredo.
2. O motor descobre os metadados (`.well-known` do recurso e do servidor de autorização) e registra o cliente (DCR) com a
   URL de retorno da porta livre escolhida para esta entrada. A prova só validou porta fixa por registro; enquanto a porta
   variável não for provada, cada entrada faz um registro novo, e o `client_id` fica no cofre com a conexão. O motor **ignora
   o `client_secret` que o registro devolve** (o cliente é público).
3. O motor gera `code_verifier`/`state`, sobe um ouvinte HTTP **só em `127.0.0.1`, na porta registrada, vida curta e uma
   única chamada**, e devolve a URL de autorização (com `resource=https://mcp.atlassian.com/v2/mcp`). O host abre no navegador do sistema (nunca numa janela embutida).
4. Atlassian autentica, a pessoa escolhe o site e os escopos, e volta para o ouvinte com `code` e `state`.
5. O motor confere o `state`, troca o código (PKCE, sem segredo), guarda os tokens e chama `tools/list` para provar a
   conexão e ler o nome da conta e o `cloudId`.
6. A tela mostra a conexão como as outras. O motor emite o evento de conclusão; a UI não espera a resposta da chamada.

### 4.2 O que muda no motor

- **Segredo estruturado.** [`ISecretVault`](../../runtime/Mariliz.Application/Integrations/Interfaces/ISecretVault.cs) guarda
  uma `string` por conexão. O OAuth guarda um JSON (`access_token`, `refresh_token`, `expires_at`, `client_id`, `cloud_id`,
  escopos concedidos) na mesma entrada. Nenhum campo desse JSON sai do motor nem aparece em log, em evento ou na auditoria.
- **Renovação com trava.** O refresh token **rotaciona**, então duas leituras simultâneas que renovam ao mesmo tempo
  invalidam uma à outra. A renovação passa por uma trava por conexão: quem chega depois reusa o resultado de quem renovou.
  Gravar o par novo no cofre acontece **antes** de usar o access token novo. Se a renovação falhar por `invalid_grant`, a
  conexão vira "precisa entrar de novo" (não "token inválido") e nenhuma sincronização tenta de novo sozinha.
- **Transporte.** [`ConnectorClient`](../../runtime/Mariliz.Application/Integrations/Connectors/ConnectorClient.cs) só faz
  GET e exige HTTPS. OAuth precisa de POST (registro, troca, renovação, MCP). Entra um cliente de autorização separado, para
  não afrouxar as regras do cliente de leitura de dados (destino fixo, só HTTPS, sem seguir redirecionamento para outro host).
- **Cliente MCP mínimo.** Só o necessário: `initialize`, `tools/list`, `tools/call` sobre HTTP, com `Bearer`. Sem
  streaming de servidor. As ferramentas chamadas ficam numa lista fixa de leitura; o Spock não repassa nome de ferramenta
  recebido de fora.
- **Conector.** `JiraConnector` ganha um modo `oauth` que, em vez de montar `/rest/api/3/...`, chama as ferramentas de busca e de
  leitura de item e converte a resposta no mesmo `WorkItem`. Os testes de conversão ganham fixtures do formato real.
- **Auditoria.** Entrar, renovar, perder a sessão e sair viram eventos de auditoria, sem token.

### 4.3 Escopos e leitura

O Spock pede **só os escopos de leitura e busca de Jira** mais `offline_access` (para o token de renovação) e `read:me`
(nome da conta); foi o conjunto da prova. O `cloudId` vem do endereço do site (`/_edge/tenant_info`, como no modo com
escopos), e não do `read:account`. Escrita (BP-14) fica para quando essa decisão for tomada, e aí exige novo consentimento explícito, com o
alcance dito na tela. O cartão da conexão mostra os escopos concedidos, como o modo com escopos já faz.

### 4.4 O que muda na tela

- Seletor do tipo de acesso: *Entrar com a conta Atlassian* (padrão, se a prova passar), *Token com escopos*, *Token clássico*.
- No lugar do formulário de segredo: um botão **Entrar com a Atlassian**, o estado "Aguardando você no navegador…" com
  **Cancelar**, e o erro dito por extenso se o navegador não abrir ou o retorno não vier em 5 minutos.
- Conexão perdida: o cartão passa a "Entrar de novo", sem apagar os vínculos de projeto nem o histórico sincronizado.
- O texto "As credenciais ficam só neste computador" continua verdadeiro e passa a dizer que o Spock guarda uma autorização
  renovável, que a pessoa pode revogar em `id.atlassian.com`, em Aplicativos conectados, e no próprio Spock em *Desconectar*.
- **Desconectar** chama a revogação no servidor da Atlassian (há `revocation_endpoint`) além de apagar do cofre.

### 4.5 Contrato

`connection.oauth.begin`, `connection.oauth.cancel` e o evento `connection.oauth.completed` entram em `contracts/` com
fixtures, e o esquema da tela os valida, como nos demais métodos. O motor e a tela mudam juntos: a falha de hoje na tela de
Serviços (esquema novo, motor antigo) mostra o que acontece quando só um lado é reconstruído.

## 5. Segurança

| Ameaça | Resposta |
| --- | --- |
| Outro programa do computador usa o retorno local | `state` aleatório e conferido; ouvinte só em `127.0.0.1`, uma chamada, expira em 5 min; PKCE `S256` |
| Interceptação do código | PKCE; o `code_verifier` nunca sai do motor |
| Token no disco ou em log | Só no cofre do sistema (mesmo `ISecretVault`); sem cofre, a opção fica desligada como hoje; nunca em log, evento, auditoria ou mensagem de erro |
| Servidor de autorização falso | Endereços vêm só dos metadados em `mcp.atlassian.com` e `auth.atlassian.com`, com lista fechada de hosts; HTTPS obrigatório; sem seguir redirecionamento para fora |
| Alcance maior que o necessário | Escopos de leitura; o cartão mostra o que foi concedido |
| Sessão esquecida | Aviso quando o token de renovação estiver perto dos 90 dias sem uso; **Desconectar** revoga no servidor |
| Registro de cliente falso na instalação | O `client_id` fica no cofre junto da conexão e só é reaproveitado para o mesmo servidor |

## 6. Riscos

1. **Restrição de clientes na Atlassian.** A prova passou hoje, mas a Atlassian pode passar a restringir clientes de terceiros
   (o pedido ROVO-870 sugere que a política ainda está em discussão). Mitigação: o modo com token continua disponível.
2. **Prazo (`duedate`).** Não chega pelo MCP (seção 2.2). No modo OAuth o prazo do item fica vazio; quem depende dele deve
   continuar com o token, e a tela precisa dizer isso ao escolher o tipo de acesso. A data de fechamento sai de
   `statuscategorychangedate`. O histórico de transições, os links, as versões e a prioridade **vieram**.
3. **Servidor mudando.** O MCP v2 é novo (v1 migra em 1º/03/2027); nomes de ferramentas e formatos podem mudar. Mitigação:
   lista fixa, validação estrita da resposta (como o resto do contrato) e erro claro de "formato inesperado do provedor".
4. **Teste sem Jira real.** Hoje não há credencial de teste do Jira (ROADMAP §5). Sem uma conta de teste, o modo OAuth ficaria
   "implementado e nunca validado" como o modo com escopos.
5. **Linux e macOS.** O cofre nessas plataformas ainda não foi validado ao vivo; o OAuth herda essa pendência.

## 7. Plano

| Passo | O quê | Saída | Precisa de você |
| --- | --- | --- | --- |
| 0 | **Prova de viabilidade** (feita em 2026-12-09, seção 2.1): registro com retorno local, login, `tools/list`, busca só leitura, renovação e revogação | Registro aceito; formato dos itens bate, salvo `resolutiondate` e `duedate` | Feito |
| 0b | Procurar `resolutiondate` e `duedate` pelo `discover` (seção 2.2) | Fechamento por `statuscategorychangedate`; prazo indisponível | Feito |
| 0c | Provar porta variável no DCR e medir a visão `full` em projeto grande | Fecha os itens 1 e 3 de "Ainda não verificado" | Mesma conta |
| 1 | Cliente de autorização, cofre com segredo estruturado, renovação com trava, testes com servidor falso | Entrega só do motor, sem tela | Não |
| 2 | Conector no modo `oauth` e conversão para `WorkItem` | Sincronização por OAuth em teste (**feito**, ver a nota abaixo da tabela) | Não |
| 3 | Contrato, tela (seletor, entrar, cancelar, entrar de novo, desconectar com revogação) | Fluxo completo em teste (**feito**, ver a nota abaixo da tabela) | Não |
| 4 | Rodada real, depois documentação (ROADMAP §5, `transparencia-de-dados`, guia do conector) | Validação com Jira real (**feito**, ver a nota abaixo da tabela) | Conta de teste |

**Passo 2 (motor, com servidor MCP falso).** `McpClient` (`initialize`, `notifications/initialized`, `tools/call`; JSON ou fluxo de
eventos de uma resposta; lista fixa de ferramentas de leitura: `searchJiraIssuesUsingJql` e `atlassianUserInfo`) e o modo
`oauth` no `JiraConnector`, que só nasce por `IOAuthConnector.NormalizeOAuthSettings` (uma credencial colada nunca vira conexão por
login). O conector recebe o Bearer no lugar do segredo; quem renova o acesso é quem monta o `ConnectorAccess` (passo 3, com o
`OAuthTokenProvider`). O que a implementação decidiu e o que ficou aberto:

- **Conta.** `atlassianUserInfo` devolve só o `accountId`, sem o nome. O cartão mostra «Conta Atlassian em <site>» e o
  identificador da conta não aparece.
- **Escopos no cartão.** O conector devolve a lista vazia; os escopos concedidos estão na sessão, e o passo 3 os preenche.
- **Projeto.** Não há ferramenta de leitura de projeto entre as nove: a sondagem faz uma busca de um item e lê o nome em
  `fields.project.name` (projeto sem itens usa a chave). Uma recusa da ferramenta vira «recurso não existe ou a credencial não o
  alcança». O que o servidor devolve para projeto inexistente ou sem permissão **não foi observado**.
- **Fechamento.** `statuscategorychangedate` quando a categoria é Done; sem o campo, a data da última transição do histórico.
- **Tamanho da página.** 50 itens (o modo com token usa 100), pela visão `full` ainda não medida em projeto grande.
- **Não verificado contra o servidor real:** se `fields` junto com `view: "full"` entrega `statuscategorychangedate` e o
  `changelog`; se `maxResults` 50 é aceito; o formato do erro de uma consulta inválida. Tudo isso é conferido na rodada do passo 4.

**Passo 3 (contrato, motor, host e tela).** Métodos `connection.oauth.begin` (devolve só `{loginId, authorizationUrl, expiresAt}`) e
`connection.oauth.cancel`; o resultado chega pelo aviso `connection.oauth.completed` (`connected`, `cancelled` ou `failed`, com
código e mensagem, nunca token, código de autorização nem verificador). O que a implementação decidiu:

- **Um login por vez.** Um segundo pedido cancela o primeiro. O prazo de espera é do motor; a tela desiste 15 s depois dele se o
  aviso se perder, e cancela no motor ao sair da tela.
- **Entrar de novo** mantém o registro, os vínculos e o histórico e só troca a autorização (a antiga é revogada antes). Se a
  conferência depois do login falha, a autorização nova também é revogada: não fica conexão pela metade.
- **Desconectar e remover** revogam no provedor; com o provedor fora do ar, a autorização é apagada do computador do mesmo jeito e
  a trilha diz que a revogação não foi confirmada.
- **Trilha.** `connection.oauth_renewed` (renovação silenciosa) e `connection.auth_lost` (só na primeira falha que tira a conexão
  do ar); nenhuma carrega token.
- **Renovação entre processos.** O motor do aplicativo e o processo MCP da IDE leem o mesmo cofre: antes de renovar, quem renova
  confere se o outro já gravou uma sessão mais nova, porque o refresh token rotativo só vale uma vez.
- **Navegador.** A página abre sempre no navegador do sistema (`open_external_link`, com `auth.atlassian.com` na lista de
  endereços permitidos), nunca numa janela embutida. As fixtures `oauth-*.json` saem do motor (`OAuthConnectionTests`, com
  `MARILIZ_UPDATE_GOLDEN=1`) e a interface as confere com o Zod.
- **Aviso na tela.** O formulário diz que o prazo (data de vencimento) não chega por este acesso e que a data de conclusão é
  aproximada; vem do catálogo (`oauth.limits`), não de texto fixo da tela.

**Passo 4 (rodada real, 2026-12-09).** Aplicativo completo (`tauri dev`, identificador e dados à parte), com a conta de trabalho
do dono, só leitura, um site e um projeto. O que passou, de ponta a ponta pela tela:

- Login pelo navegador do sistema, com os escopos `read:jira-agent-interface`, `search:jira-agent-interface`, `read:me` e
  `offline_access`; o teste da conexão e o nome do projeto no vínculo.
- Sincronização de **194 itens** em 4 páginas de 50, em cerca de 6 s. `view: "full"` junto com `fields` entrega
  `statuscategorychangedate` e o `changelog`, e `maxResults` 50 é aceito. O fechamento por `statuscategorychangedate` bateu com
  a data da última transição do histórico em 184 de 184 itens concluídos. Nenhum item trouxe `duedate`.
- Projeto inexistente: o motor mostra «O recurso não existe ou a credencial não o alcança».
- **Desconectar** revogou no provedor (`revoked: true` na trilha) e esvaziou o cofre, com o vínculo e os dados mantidos.
  **Entrar de novo** manteve o vínculo e registrou `credential_updated`. **Remover** apagou a conexão e revogou a autorização.
  A trilha não carrega token.

A rodada achou dois defeitos de tela, já corrigidos: a mensagem antiga de «desconectada» continuava no cartão depois de «Entrar
de novo», e os avisos (espera do navegador, recusa, sucesso, erro de vínculo) ficavam no fim do formulário ou da seção, fora do
olhar de quem clicou. Agora o andamento do login fica no topo do formulário, com «Cancelar o login» dentro dele, e o resultado
de uma ação aparece no topo do cartão ou da seção e rola até a altura do olhar.

Não coberto: renovação silenciosa depois de 8 h no aplicativo, porta variável no DCR, o teste de Rust do host (`links`, o
compilador caiu por falta de memória na máquina da rodada) e o cofre no Linux e no macOS.

Os passos 0 e 0b passaram. O OAuth entra **ao lado** do token, não no lugar dele, enquanto o prazo (`duedate`) não chegar pelo
MCP. Os passos 1 a 3 podem começar sem o 0c.

## 8. Decisões

| # | Decisão | Recomendação |
| --- | --- | --- |
| DD-JO-1 | Autorizar a prova de viabilidade (cria um registro de cliente na Atlassian) | **Decidida e feita** em 2026-12-09, com a conta do dono |
| DD-JO-2 | Qual conta usar para a rodada real do passo 4 | Uma de teste, se existir |
| DD-JO-3 | Perder o prazo (`duedate`) no modo OAuth é aceitável, ou vale ir para B com PKCE | Aceitar e manter o token ao lado, com aviso na tela |
| DD-JO-4 | OAuth vira o padrão da tela ou fica ao lado do token com escopos | Padrão só depois da rodada real |
| DD-JO-5 | Escrita no Jira (BP-14) entra neste desenho ou fica separada | Separada |

## 9. Fontes

- Servidor MCP da Atlassian, [autenticação e autorização](https://developer.atlassian.com/cloud/rovo-mcp/guides/authentication-and-authorization/),
  [OAuth 2.1](https://developer.atlassian.com/cloud/rovo-mcp/guides/configuring-oauth-2-1/),
  [clientes suportados](https://support.atlassian.com/atlassian-rovo-mcp-server/docs/setting-up-clients/),
  [migração v1 para v2](https://support.atlassian.com/atlassian-ai-gateway/docs/how-to-upgrade-from-atlassian-mcp-v1-to-atlassian-mcp-v2/).
- Pedidos em aberto: [ROVO-870](https://jira.atlassian.com/browse/ROVO-870) e [ROVO-1202](https://jira.atlassian.com/browse/ROVO-1202).
- OAuth 2.0 (3LO): [apps 3LO](https://developer.atlassian.com/cloud/jira/platform/oauth-2-3lo-apps/) e
  [refresh tokens](https://developer.atlassian.com/cloud/oauth/getting-started/refresh-tokens).
- Metadados lidos em 2026-12-09: `mcp.atlassian.com/.well-known/oauth-protected-resource/v2/mcp` e o `oauth-authorization-server`
  do servidor de autorização que ele indica.
