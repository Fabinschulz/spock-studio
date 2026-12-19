# Arquitetura do desktop (`desktop/ui`)

A experiência desktop é `desktop/`: `ui` (esta página) e `host` (janela Tauri). O runtime está em `runtime/` e a intelligence em `intelligence/`.

A organização é em camadas `app → features → shared`, uma pasta por feature com responsabilidades separadas e nada de
lógica no JSX. O transporte é o motor .NET via host Tauri, e não HTTP; por isso `shared/api` faz o papel de um cliente
HTTP.

## Linguagem do produto

A interface fala só do **modelo de implementação Mariliz** e da **estrutura de especificação**. Nomes de kits ou
metodologias de terceiros não aparecem como escolha, rótulo ou título; o teste da etapa "Ambiente de IA" falha se
aparecerem. Os ids das etapas são `project`, `model`, `review`, `run` e `result`.

## Áreas

O shell (`src/app/layouts/app-shell`) tem uma barra de áreas fixa (**Início**, **Engenharia**, **Gestão**, **Atividade**,
**Conexões** e **Configurações**) e, ao lado, um painel com as telas da área aberta. As áreas, as telas de cada uma, o
nome apresentado e o nome técnico ficam num só lugar, `navigation.tsx`; a área atual vem da rota (`areaOf`), e a
trilha, as abas de página e a busca (Ctrl K) saem da mesma tabela. O desenho e as decisões estão em
[workspace-unificado.md](../redesign/workspace-unificado.md).

Engenharia e Gestão leem o mesmo projeto selecionado (`features/project-selection`); nenhuma tem cadastro próprio de
projeto. `management` só consome o que `integrations` expõe pelo `index.ts` e não chama métodos de engenharia. Uma tela
que depende do projeto é remontada com `key={projectId}`: dado de um projeto não aparece em outro.

A Central "Para revisar" (`features/review-center`, área Histórico) só reúne o que espera uma decisão: cada linha leva à
tela dona da decisão (a execução, o passo do plano de modernização, o plano de infraestrutura) e nada é decidido nela.
As execuções esperando aprovação são uma leitura global e barata; o plano de modernização e a infraestrutura são por
projeto e só são lidos ao abrir a tela e quando a pessoa pede, nunca em ciclo (a conferência do plano relê o código). O
contador do menu e da barra de status (`ReviewAttention`) reaproveita a leitura de `useRunActivity`, sem um segundo ciclo, e
por isso conta só as execuções; a tela conta tudo.

A tela "Uso de modelos" (`features/usage`, área Histórico, depois de "Para revisar") lê `run.usage` e mostra tokens por
projeto e por modelo num período (7, 30, 90 dias ou tudo; padrão 30). É só leitura do diário, sem contador no menu, e só
tem tokens: o motor não tem preço, `costUsd` é sempre nulo e a tela não mostra valor em dinheiro. O teto por finalidade
continua em Conexões › Modelos de IA, para onde a tela aponta. O contrato está em
[uso-de-modelo-por-projeto.md](uso-de-modelo-por-projeto.md).

A entrada de pedidos (`features/ask`) só encaminha: o texto segue no estado da navegação (`shared/routing/handoff.ts`)
até a tela que trata aquele tipo de pedido.

O envio de erros (`features/error-reporting`, [ADR-0012](adr/0012-envio-de-relatorios-de-erro.md)) vem ligado por padrão e
a pessoa o desliga quando quiser, com um aviso na primeira abertura; sem como guardar a escolha dela, ele não liga. O domínio
(`scrub`, `reporter`) não importa o SDK: quem o importa é só `service/sentry-port.ts`, por carregamento sob demanda, e só
enquanto o envio está ligado. O destino vem de `VITE_SENTRY_DSN`, definido no build de distribuição e nunca no repositório.
Toda saída passa por `scrubEvent` antes de sair do computador. A interface é a fonte da escolha: na abertura e a cada mudança
ela a entrega ao host (`service/host-consent.ts`, comando `set_error_reporting`), que a guarda para a abertura seguinte e a
repassa ao motor; falhar em falar com o host nunca muda a escolha nem quebra a tela.

O host (`approval_notice.rs`) manda notificações do sistema a partir de eventos do motor, só quando a janela principal está
sem foco ou minimizada, e só se a preferência correspondente estiver ligada (`settings.notifications.*`, fonte no motor; o
host lê após o handshake e atualiza no `settings.notifications.set`). Três avisos, textos fixos e genéricos (nada do projeto
sai para a central): aprovação pendente (`run.state` / `awaiting_approval`), falha de rotina (`run.completed` com
`state=failed` e `kind=routine`) e sincronização concluída (`sync.finished` com `succeeded` ou `partial`). Não há som
próprio, e a UI não tem permissão sobre o plugin, que só o host usa.

## Camadas

| Camada | Pasta | Regra |
| ------ | ----- | ----- |
| Rotas e moldura | `src/app/` | Monta features; não tem regra de negócio. |
| Features | `src/features/<feature>/` | Uma fatia vertical. Entre features, só a API pública (`index.ts`). |
| Compartilhado | `src/shared/` | Não depende de `features` nem de `app`. |

Os limites são executados por lint (`no-restricted-imports` em `eslint.config.js`), não por convenção.

## Dentro de uma feature

```
features/<feature>/
  index.ts          API pública (exports nomeados, sem `export *`)
  <feature>-page.tsx  Orquestra as etapas
  service/          Fronteira com o motor: chamadas, e o contrato validado com Zod
  domain/           Regra pura e testável: estado, reducers, labels, textos
  hooks/            Efeitos e estado que ligam o domínio ao service
  components/       UI da feature (sem regra de negócio)
  steps/<step>/     Uma etapa por pasta; cada parte da tela é um componente próprio
  tests/            Todos os testes da feature, espelhando as pastas acima; dublês e dados de teste em tests/support/
```

- **`service/`** é a única camada que fala com o motor. Componentes e hooks recebem o `HarnessApi` por prop, o que permite
  injetar um dublê nos testes.
- **`domain/`** não importa React nem `service/`. Rótulos e tons ficam em tabelas (`Record`) em vez de ternários aninhados.
- Um componente faz **uma** parcela da tela. Passou de uma responsabilidade, vira outro arquivo na mesma pasta.
- **Na raiz da feature** ficam só `index.ts`, as páginas (`*-page.tsx` e o `.module.scss` delas) e as pastas acima. Um arquivo solto
  que não é página vai para a camada dele: regra pura em `domain/`, efeito em `hooks/`, UI em `components/`, motor em `service/`.
- **`tests/`** é a única pasta de testes da feature. Um teste de `components/foo.tsx` mora em `tests/components/foo.test.tsx`,
  um de `domain/bar.ts` em `tests/domain/bar.test.ts`, e o da página em `tests/<feature>-page.test.tsx`. Dublê de motor, fixture
  e helper de teste ficam em `tests/support/`. Nenhum `*.test.*` fora de `tests/` dentro de `features/`.
  Essa regra é cobrada por `src/test/features-structure.test.ts`.
- `components/` com mais de uns doze arquivos se agrupa em subpastas por assunto (`components/brain/`, `components/search/`).
- Não há `constants/`, `types/` nem `context/` na feature: constante e tipo dela moram em `domain/`, e um provedor de contexto
  React (arquivo `.tsx` com estado) mora em `hooks/`. Uma feature grande também não vira minipastas na raiz (como `home/` foi um
  dia): ela se agrupa por assunto dentro das camadas (`components/<assunto>/`, `hooks/`, `domain/`).

## Compartilhado

| Pasta | Conteúdo |
| ----- | -------- |
| `shared/api/` | Cliente do motor (`EngineClient`, `EngineError`) e detecção do runtime Tauri |
| `shared/schema/` | Contratos Zod do runtime, conferidos contra as fixtures de `contracts` |
| `shared/hooks/` | Hooks sem domínio (`useCopyToClipboard`, `useScrollToTop`, `useEngineStatus`) |
| `shared/routing/` | Caminhos das rotas e o repasse do pedido entre telas |
| `shared/components/ui/` | Atomic design: `atoms/` ← `molecules/`. Os átomos genéricos (`Tooltip`, `Radio`, `StatusChip`, `CountBadge`) vêm do `@mariliz/ui-kit` e são repassados pelo barrel |
| `shared/utils/` | Utilitários puros (`cn`, datas, preferências de tela) |

## Regras de código

- TypeScript `strict`, sem `any`; `import type` para tipos.
- Um literal ou uma lista usada em dois lugares vira constante no `domain/` (ex.: `AI_ENVIRONMENTS`, `ConflictResolution`).
- Um componente só sobe para `shared/` com três consumidores; antes disso vive na feature dona.
- Comentário explica um **porquê** que o código não mostra (acessibilidade, contrato com o host, segurança). Não repete o
  nome nem o tipo, e não descreve o que o JSX já diz.

## Validação

```bash
pnpm --dir desktop/ui check
```

Roda typecheck, lint, formatação e testes.
