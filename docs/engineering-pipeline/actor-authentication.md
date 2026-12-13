# Quem está chamando: canal verificável e papel por método

> Fecha a lacuna "o motor não autentica `actor`" registrada no EP-11 (aprendizado governado), no EP-12 (operações de PR) e no EP-15.
> Antes, `actor: "person"` era uma declaração do cliente; o que impedia o agente era ele **não ter caminho** até os métodos. Agora o
> motor **deriva o canal de quem chamou** e recusa, por declaração, o que é só da pessoa. Este documento diz o que isso garante, o que
> não garante e como provar.

Fora do escopo: login e contas de usuário, várias pessoas ou papéis de equipe, autenticação no provedor Git, mudança de semântica do
EP-11 e do EP-12.

## 1. Mapa dos canais (o que foi verificado no código)

| Canal | Como chega ao motor | Quem é | Papel |
| --- | --- | --- | --- |
| Interface (UI) | Webview → host Tauri (`FRONTEND_METHODS` é a lista permitida) → stdin do sidecar `mariliz-runtime` | A pessoa | `person`, **só** com a credencial da sessão |
| MCP | Processo próprio `spock mcp --project-dir`, composição própria e lista **fixa** de ferramentas; não fala o protocolo | O agente | `agent` (as portas do agente fixam o ator `agent`) |
| Boot e rotinas | Despacho interno do motor (`DispatchInternalAsync`): Boot só lê e prepara (catálogo de capacidades, modo `Direct`); rotinas são do sistema | O agente (Boot) e o sistema (rotinas) | `agent` e `system` |
| CLI e ganchos (`spock db`, `spock context ...`) | Processo próprio, sem o protocolo da interface | Quem digita ou a IDE | fora do protocolo; não chegam aos métodos da pessoa |
| Teste e incorporação em processo | `new EngineSession(...)` sem autenticador | O próprio teste | `person` por padrão (canal `inprocess`), nunca em produção |

Achados que mudaram o desenho:

1. **Quem escreve a `actor` é o cliente.** `pipeline.decision.*`, `learning.lesson.*`, `pipeline.task.skip/reopen/advance/register/create` e
   `management.pullrequest.prepare/confirm/cancel` liam `actor` dos parâmetros; sem `actor`, o padrão era `person`.
2. **O agente alcança o protocolo completo.** Ele não chega ao motor que a interface abriu (os pipes são privados), mas um processo
   do mesmo usuário pode subir o **próprio** motor (`mariliz-runtime`, sem argumentos, sobre a mesma pasta de dados) e falar todo o
   protocolo. Antes desta entrega esse motor tratava o chamador como a pessoa.
3. **O agente CLI que o motor mesmo inicia (`agent.run`) não herda a credencial.** O processo filho tem o stdin redirecionado e usa o
   ambiente saneado (`ChildEnvironment`); a credencial **não está** no ambiente, na linha de comando nem em arquivo.
4. O gancho `mariliz-policy.py` é guarda-corpo por texto, não fronteira de segurança.

## 2. Desenho

**A credencial é da sessão, não do pedido.** O host gera 256 bits aleatórios a cada partida do motor (`getrandom`), mantém só na memória
e a manda no campo `auth` do envelope de **todo** pedido, começando pelo `engine.hello`. Uma nova partida (reinício do motor) gera outra.

No motor (`ChannelAuthenticator`, `ChannelIdentity`):

- O primeiro `engine.hello` com credencial válida (32 a 128 caracteres ASCII imprimíveis) **a vincula**; só o SHA-256 fica na memória, a
  comparação é de tempo constante, e uma credencial diferente depois não troca a vinculada.
- Cada pedido vira uma `ChannelIdentity`: credencial confere → `person` (canal `ui`); ausente → `agent`; presente e errada, de outra
  sessão ou antes de qualquer vínculo → `agent` com o motivo (`credential_invalid`, `not_bound`).
- O `engine.hello` devolve `channel: { role, channel }`. **O host confere** que o papel é `person`; se não for, a partida falha com
  `CHANNEL_NOT_AUTHENTICATED` e uma mensagem clara. Não existe volta para "pessoa" sem credencial.
- A produção sobe com `ChannelAuthenticator.RequireCredential()`; `EngineSession` sem autenticador usa o canal em processo
  (`InProcess`), que só os testes e embutimentos confiáveis usam.

**Política por declaração** (`Protocol/MethodRoles.cs`): cada método do protocolo é `Open` (leitura, que o agente também faz) ou `Person`
(grava, gasta, instala, aprova, mexe em credencial). **O que não está declarado é `Person`**: um método novo nasce fechado. Um teste
falha se uma constante de `ProtocolMethods` ficar sem declaração, e outro garante que tudo o que o Boot executa direto é `Open`.

**O portão** fica em `EngineSession.DispatchAsync`, antes do handler, para todo método servido (método desconhecido continua
`METHOD_NOT_FOUND`):

- método `Person` e canal que não é `person` → `ACTOR_NOT_PERMITTED`;
- `actor` do pedido diferente do ator do canal → `ACTOR_NOT_PERMITTED` (motivo `actor_mismatch`): o campo deixou de ser fonte de verdade;
- os handlers passaram a ler `p.Actor()`, que devolve **o ator do canal** (`person`, `agent` ou, para `system`, `engine`), nunca o campo.
  A trilha de decisões, lições e PRs registra o ator do canal.

Boot e rotinas passam pelo mesmo portão com identidades fixas (`ChannelIdentity.Boot`, `ChannelIdentity.Routine`).

**Auditoria da recusa**: ação `channel.denied` (global, em `AuditActions.MachineWide`) com `{ method, channel, role, required, reason }` e
**nada mais**: sem parâmetros, sem credencial, sem texto do pedido. No máximo 50 registros por sessão, mais uma linha `suppressed`, para um
agente em laço não encher a trilha. Um `engine.hello` com credencial inválida também é auditado; sem credencial, não (é o caso normal do
agente).

**Protocolo e contratos.** O envelope de requisição ganhou `auth` (opcional, texto de 1 a 128 caracteres) e o resultado do hello ganhou
`channel`. Os dois são aditivos: clientes antigos continuam válidos. Esquemas em `contracts/schemas/protocol/`, exemplos em
`contracts/fixtures/valid` e `invalid`, e as fixtures `golden/protocol-hello-channel.json` e
`golden/protocol-error-actor-not-permitted.json` **saem do motor** (teste de golden), não são escritas à mão. O valor de credencial nas
fixtures é sentinela de teste.

## 3. Política por método (resumo; a fonte é `MethodRoles.cs`)

- **Open**: `engine.hello`, `engine.shutdown`, `runtime.health`, listas, detalhes e históricos (projeto, execuções, modelo, integrações,
  decisões, linha do tempo, auditoria, busca, contexto, nuvem e IaC de leitura, Boot de leitura, qualidade de leitura, rotinas de
  leitura, configurações de leitura, `pipeline.task.get/list`, `pipeline.decision.get`, `learning.lesson.get/list`) e
  `quality.review.start` (é capacidade do Boot).
- **Person**: tudo o que muda estado ou gasta: autorizar pasta, aplicar ou reverter o Harness, execuções (cancelar, ligar), fluxos,
  modelo e orçamento, conexões e integrações (ligar, configurar, sincronizar, anexos), `decision.record`, conhecimento (registro e
  compartilhado), `agent.run`, ambiente de tarefa, repositório, IDE, busca (limpar, ajustar, rodar), correção de segurança, projeto
  (desenho e andaime), nuvem e IaC que alteram, Boot que inicia ou retoma, sessão de trabalho (`append`), qualidade (decisões, entregas,
  handoff, dados), banco, regras de permissão, rotinas, configurações de gravação, planejamento (analisar, ajustar, aprovar), tarefas do
  ciclo (criar, avançar, registrar, pular, reabrir, abrir, sincronizar, entregar), decisões do ciclo (aprovar, pedir mudanças, recusar,
  analisar), PR no provedor (preparar, confirmar, cancelar) e aprendizado (propor, avaliar, versionar, promover, rejeitar).

## 4. Modelo de ameaça (honesto)

**O que a credencial impede.**
- Um agente que chega pelo MCP, pelo Boot ou por um motor que ele subiu **sem** a credencial: todo método `Person` volta
  `ACTOR_NOT_PERMITTED`, com `actor: "person"` forjado ou não.
- Credencial errada, curta ou longa demais, de **outra** sessão (outro motor) ou apresentada a um motor que ainda não tem vínculo.
- Esquecimento: método novo sem declaração é fechado; o teste falha antes do código chegar ao `master`.
- Vazamento acidental: a credencial só existe na memória do host e do motor, não vai a disco, log, trilha, erro, ambiente de processo
  filho nem à UI (a webview nunca a vê; o host medeia). O `Debug` do host não a imprime.

**O que ela **não** impede** (limites reais, não ressalvas de rodapé).
- **Um processo do mesmo usuário que quer enganar o motor.** Quem sobe um processo controla o stdin dele: o agente pode subir o próprio
  motor, apresentar a **própria** credencial no hello e ser tratado como pessoa *naquele motor*. Esse círculo não fecha por dentro do
  motor. O que o desenho garante é que o caminho **sem querer** (subir um motor sem credencial) vira agente, que o motor que a pessoa
  está usando não aceita outra credencial e que o motor do agente não é o da pessoa. Quem tem o próprio motor sobre a **mesma pasta de
  dados** ainda pode gravar ali: a proteção real contra isso é o que o sistema operacional dá (usuário e permissões), mais o isolamento do
  agente que a IDE oferece.
- **Edição direta dos arquivos de dados.** O agente do mesmo usuário lê e grava a pasta de dados sem passar pelo protocolo.
- **O primeiro hello vence.** A vinculação é a primeira credencial; o host a apresenta antes de qualquer outro cliente, mas o motor não
  prova que quem fez o hello é o host. Endurecimento possível, **não feito**: conferir o processo pai ou assinatura do executável.
- **O gancho `mariliz-policy.py`** continua sendo guarda-corpo por texto.
- **Não é login.** Não há conta, senha nem mais de uma pessoa: "pessoa" é o canal da interface desta máquina.

## 5. Compatibilidade

- A interface funciona sem atrito: o host injeta a credencial; a UI segue mandando `actor: "person"`, que confere com o canal.
- Testes e ferramentas internas usam `InProcess` (pessoa) ou uma identidade explícita (`ChannelIdentity.Boot`, `.Routine`). Os testes de
  processo real sobem o motor com credencial (`EngineClient.Start`) ou sem ela (`StartUnattested`).
- O motor simulado da UI em desenvolvimento não passa pelo host nem pelo protocolo: não muda.
- Se a credencial falhar (motor não reconhece, motor antigo sem `channel`, sem entropia do sistema), a partida falha com
  `CHANNEL_NOT_AUTHENTICATED` ou `ENGINE_START_FAILED`, **sem reinício automático** e sem cair em "pessoa" sem credencial.

## 6. Como provar

Pelo motor, em memória (`runtime/tests/Mariliz.Application.Tests/ActorAuthenticationTests.cs`):

```powershell
dotnet test runtime/tests/Mariliz.Application.Tests --filter "FullyQualifiedName~ActorAuth"
```

Cobre: toda constante de `ProtocolMethods` declarada; método sem declaração exige a pessoa; o que o Boot executa direto é aberto; o
agente tentando **cada** método da pessoa servido (a lista nasce da política) com seis variações (sem credencial, `actor` forjado,
credencial errada, de outra sessão, curta e longa demais), sempre `ACTOR_NOT_PERMITTED`, sem valor sentinela em resposta ou trilha;
a interface legítima passa e a trilha registra `person`; Boot e rotina pelo mesmo portão; contrato e fixtures.

Com o motor de verdade, em outro processo (`runtime/tests/Mariliz.Runtime.IntegrationTests/ActorAuthenticationProcessTests.cs`, mais a
varredura `ProtocolSweepTests`):

```powershell
dotnet test runtime/tests/Mariliz.Runtime.IntegrationTests --filter "FullyQualifiedName~ActorAuthenticationProcess"
```

No host Rust (`desktop/host/src-tauri`): o envelope leva `auth` só quando há credencial, o hello só serve a interface se o canal for
`person`, toda partida gera uma credencial nova e o `Debug` não a mostra.

```powershell
cargo test --manifest-path desktop/host/src-tauri/Cargo.toml
```

**Não provado:** o host Rust conversando com o motor real de ponta a ponta (cada metade foi provada com a outra simulada: o host contra o
formato do envelope e o motor contra o cliente de teste); a interface no aplicativo real; nenhum agente de verdade tentou os caminhos.
