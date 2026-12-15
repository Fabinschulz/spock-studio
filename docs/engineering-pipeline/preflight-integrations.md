# Pré-checagem de integrações e permissões (EP-8)

> **Estado: implementado no motor e na tela (2026-12-12). Provado com servidores falsos de Jira e GitHub, nunca contra um Jira,
> um GitHub, um `gh` ou um agente reais.** O que cada verificação conclui depende do que o provedor responde; as respostas
> reais podem diferir do que os testes simulam (ver §6).

Antes de levar uma tarefa ao agente, o Spock confere se o que ela vai precisar está pronto: Jira conectado e legível, repositório
acessível, permissão de escrever (por leitura), modelo configurado, Spock registrado no agente, agente instalado e o hook que
impede o merge. O objetivo é a pessoa descobrir **antes** que falta um escopo, não depois que o agente parou no meio.

## 1. Como funciona

| O quê | Onde |
| --- | --- |
| Serviço (`PreflightService`), catálogo de exigências por propósito, textos | `runtime/Mariliz.Application/Preflight/` |
| Sondas somente-leitura de Jira e GitHub | `JiraConnector.Preflight.cs`, `GitHubConnector.Preflight.cs` (interface `IPreflightConnector`) |
| Método do protocolo | `integration.preflight` (fixture `contracts/fixtures/golden/integration-preflight.json`, schema do cliente `desktop/ui/src/shared/schema/preflight.ts`) |
| Tela | cartão "Antes de começar" em `desktop/ui/src/features/preflight/`, montado na página de Execução ao abrir a entrega ao agente |

Parâmetros: `projectId`; `purpose` (um) ou `purposes` (lista); `key` opcional (a chave da tarefa, para provar a leitura dela e
não de uma amostra). Propósito desconhecido ou ausente é `INVALID_PARAMS`.

Cada capacidade volta com um de quatro estados, com o motivo e o conserto em linguagem simples:

| Estado | Significa |
| --- | --- |
| `ok` | Provado por leitura. |
| `missing` | Provado que falta (credencial recusada, escopo ausente, sem acesso, sem modelo, não instalado). |
| `not_verified` | Não dá para provar sem escrever, ou faltou credencial, ou o tempo acabou. **Nunca impede nada.** |
| `not_applicable` | O propósito pedido não usa. |

Só `missing` em capacidade **essencial para o propósito** impede (`canProceed = false`, ids em `blocking`). Com vários propósitos,
uma capacidade é essencial se algum deles a exige.

## 2. O que é conferido por propósito

`E` = essencial (a falta impede); `A` = só avisa; `—` = não é conferida.

| Capacidade | `read_tasks` | `implement` | `deliver_pr` | `qa` |
| --- | :-: | :-: | :-: | :-: |
| Jira conectado | E | E | — | E |
| Ler a tarefa | E | E | — | E |
| Ler comentários | A | E | — | A |
| Ler anexos (metadados e download permitido) | A | E | — | A |
| Git/GitHub conectado | — | E | E | — |
| Acesso ao repositório | — | E | E | — |
| Criar branch e dar push | — | — | E | — |
| Abrir pull request | — | — | E | — |
| Aprovar pull request | — | — | A (sempre `not_verified`) | — |
| Modelo dos fluxos de engenharia | — | A | — | — |
| Modelo do juiz | — | — | — | E |
| Spock registrado no agente (MCP) | — | E | — | A |
| Agente instalado neste computador | — | E | — | — |
| Hook de política (agente não dá merge, EP-5) | — | A | E | — |
| Harness do Spock na base da tarefa (RW-16: `spock.yaml`, `.mcp.json` e o resto commitados na base; a worktree nasce sem o que não está lá) | — | A | — | — |

`implement` exige ler a tarefa inteira (descrição, comentários, anexos) porque a regra do projeto é não desenvolver sem ler o ticket
completo. A tela pede `implement` e `deliver_pr` juntos, que é o que levar a tarefa ao agente implica.

## 3. O que NÃO dá para verificar sem escrever

Dizemos isso na tela e no resultado, em vez de fingir:

- **Criar branch e abrir PR.** O motor não cria branch nem PR de teste. Conclui só por leitura: `permissions.push` do repositório,
  repositório arquivado, e o cabeçalho `x-oauth-scopes` do token (precisa de `repo`, ou `public_repo` em repositório público).
  Token de granularidade fina não expõe escopos: fica `not_verified` (`token_unscoped`). Regras de proteção de branch e permissão
  de organização podem recusar mesmo assim.
- **Aprovar PR.** Sempre `not_verified` (`cannot_verify_without_writing`).
- **Quem de fato cria a branch e o PR é o agente, com o login dele** (`gh`/`git`), que pode ser outro que a credencial da conexão
  do Spock. O resultado avisa isso. O login do agente também não é lido por aqui.
- **Anexo.** Provado pedindo 1 byte do anexo de uma tarefa de amostra, sem seguir redirecionamentos; se a tarefa não tem anexo, fica
  `not_verified` (`no_sample`). No modo "entrar com a conta" (OAuth) o download não é suportado e aparece como `missing`.
- Só a primeira integração Jira e a primeira GitHub do projeto são sondadas.

## 3b. O nível da IDE do vínculo (defeito #3 da prova real)

Ler o Jira com a credencial da conexão não basta: o agente lê a tarefa **pelo Spock** (`spock_work_item_context`), e o que sai é
decidido pelo nível «IDE» do vínculo, em Serviços. Um vínculo novo nasce em «Números e datas» (`summary`), que não entrega item
nenhum. Antes, a pré-checagem dava `ok` para `jira.read_item` nesse caso e o pedido ao agente avisava que não havia item nas fontes
liberadas. Agora o nível entra na conclusão (`PreflightService.IdeGate`), depois da leitura:

| Nível do vínculo | O que a IDE recebe | `jira.read_item` | `jira.read_comments` e `jira.read_attachments` |
| --- | --- | --- | --- |
| `none` («Nada») | nada da fonte | `missing`, `ide_level_too_low` | `missing`, `ide_level_too_low` |
| `summary` («Números e datas») | contagens e datas, nenhum item | `missing`, `ide_level_too_low` | `missing`, `ide_level_too_low` |
| `items` («Números e dados de cada item») | título, situação, prioridade etc. do item pedido pelo id; sem descrição, comentários, anexos | segue o que a leitura concluiu (`ok`) | `missing`, `ide_level_needs_full` |
| `full` («… e descrição de cada item») | tudo o que o ticket tem | segue a leitura | segue a leitura |

Os cortes vêm do código que entrega o ticket: `WorkItemLookup.Find` exige `Items`; comentários, links externos, anexos e o campo de
critérios só saem em `Full` (`WorkItemTicketJson.Build`). Daí `implement`, que exige comentários e anexos, só passa em `Full`, e
`read_tasks`, que os trata como aviso, passa em `Items` com o aviso.

- A ação sugerida é subir o nível em Serviços (`target: connections`). **O Spock nunca muda o nível sozinho**: ele decide o que sai
  da máquina para a IDE.
- Falta já provada pela leitura (credencial recusada, sem permissão, redirecionamento recusado) continua com o seu motivo; o nível
  só entra quando a leitura funcionou ou não deu para provar (`not_verified`), porque o nível é fato de configuração, não de rede.
- Não se aplica ao GitHub: criar branch, abrir PR e ler o repositório são feitos pelo agente com o login dele (`gh`/`git`), sem
  passar pelo nível da IDE. O nível também vale para as issues do GitHub e para o PR lido por `spock_pull_request_status`
  (`Items`/`Full`), mas a pré-checagem não tem capacidade para elas hoje; ver §7.

## 4. Segurança

- **Só leitura.** As sondas usam GET (o mesmo `ConnectorClient`, com os mesmos limites); nada é escrito no Jira nem no GitHub.
- **Sem segredo no resultado.** Token, cabeçalho e URL assinada de anexo não entram no log, na auditoria, no resultado nem no erro.
  O resultado só tem texto escrito pelo motor; nenhum texto do provedor passa. Há teste que procura o token e `http(s)://` na
  fixture e na tela.
- **Erro do provedor vira motivo estruturado:** `credential_rejected`, `permission_denied`, `sso_required`, `not_found`,
  `rate_limited`, `provider_unavailable`, `timeout`, `invalid_response`, `redirect_refused`; nunca o texto bruto.
- **Tempo.** Cada sonda tem prazo (8 s) e a conferência inteira tem orçamento (25 s): estourado, devolve parcial (`partial = true`)
  com o que faltou como `not_verified`, sem travar. O prazo do protocolo é o orçamento mais uma margem.
- **Parâmetros hostis** voltam como `INVALID_PARAMS`; a rota está na varredura `ProtocolSweepTests`.

## 5. Na tela

O cartão aparece quando a pessoa abre "Implementar com o agente". Mostra o resumo, o que precisa de atenção (motivo, como resolver,
botão para Serviços, Agentes, Modelos ou Harness, voltando à execução) e, recolhido, o que já está pronto.

- Nada essencial falta: a entrega segue sozinha; `not_verified` só aparece como aviso.
- Falta algo essencial: o preparo do repositório e o cartão do agente ficam atrás de **"Continuar mesmo assim"**, explícito.
- A conferência falhar (motor ocupado, erro): o cartão avisa e **não prende** a pessoa.

## 6. Provado e não provado

Provado, com testes automatizados: a lógica de decisão por propósito; sondas contra servidores falsos de Jira e GitHub (token sem
escopo, sem acesso ao repositório, conta só de leitura, token de granularidade fina, repositório arquivado, SSO exigido, anexo
proibido, redirecionamento para host estranho, 401, 429, sem tarefa de amostra); sem modelo; MCP, hook e CLI do agente em
vários estados; prazo por sonda e orçamento total; o manipulador do protocolo com parâmetros hostis; o contrato (fixture gerada
pelo motor e lida pelo schema do cliente); o cartão e o portão na página de Execução.

**Não provado:** Jira e GitHub reais (formatos reais de `permissions`, `x-oauth-scopes`, `x-github-sso`, Jira Server/Data Center
versus Cloud); `gh` e login real do agente; o cartão visto no app real.

## 7. Limites e próximos passos

- Não lê o login do agente nem a proteção de branch.
- Não há capacidade de pré-checagem para as issues do GitHub nem para o PR lido pela IDE, que também dependem do nível da IDE do vínculo (§3b).
- O cartão só está na página de Execução; a fila de N tarefas (EP-2/EP-7) pode chamar o mesmo método por tarefa.
- Não há cache: cada abertura confere de novo (o botão "Conferir de novo" refaz).
