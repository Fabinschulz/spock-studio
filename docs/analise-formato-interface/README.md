# Análise do formato da interface

> O Spock decide sozinho, a partir do escopo do projeto, **qual é o formato da interface**: se é uma SPA de painel, um site
> de várias páginas ou os dois; se a navegação é uma barra superior ou um menu lateral; e, para cada recurso (cada
> entidade que a pessoa lista, cria, edita ou apaga), se criar e editar acontecem numa janela, numa gaveta lateral ou numa
> página própria. Ninguém precisa pedir. A decisão fica registrada com os sinais, o motivo e as perguntas que o escopo não
> respondeu, e o resto do Spock (Harness, esqueleto do projeto, briefing do agente, revisão de código) passa a segui-la.
>
> Entrega de 2026-12-18. Continua o que o [`@mariliz/ui-kit` por padrão](../organizacao/ARCHITECTURE_REFERENCE_CATALOG.md#4-design-system-marilizui-kit)
> começou: o kit diz **com que peças** se monta a tela, esta análise diz **que tela** montar.

## 1. O que é analisado

Tudo vem de artefatos do projeto, nunca de palpite solto. Cada número é gravado ao lado da recomendação.

| Sinal | De onde vem |
| --- | --- |
| Recursos (entidades com lista, cadastro, detalhe) | Contrato OpenAPI (JSON ou YAML) numa pasta do projeto: caminhos, verbos, esquemas; senão a especificação, o backlog e o escopo da criação do projeto (texto); senão o código que já existe |
| Campos por formulário, filtros da lista, paginação, relações com outros recursos, coleções filhas | O contrato: propriedades do esquema de entrada, parâmetros de consulta, `page`/`size`/`limit`, referências a outros recursos |
| Áreas (agrupamento do menu) | Seções do escopo e do backlog; prefixo comum dos caminhos; o campo `area` quando existe |
| Papéis | Texto dos requisitos (perfis citados) |
| Autenticação, conteúdo público, tempo real, necessidade de buscador | Texto da especificação e do backlog, esquema de segurança do contrato, stack escolhida na arquitetura |
| Telas planejadas e rotas existentes | Backlog; código do frontend, quando já existe (navegação detectada, número de rotas) |

O que o escopo **não** diz vira premissa marcada, nunca silêncio: sem contrato, o formulário assume 5 campos; sem sinal de
login, assume painel autenticado. Cada premissa gera uma pergunta objetiva (seção 4).

## 2. Regras e limites

Os limites moram num só lugar testável, `InterfaceLayoutRules` (`runtime/Mariliz.Application/Design/InterfaceLayoutRules.cs`).
Mudar um número é mudar uma constante e o teste que a cita.

### Tipo do projeto

| Situação | Tipo |
| --- | --- |
| Conteúdo público sem login (palavras de público negadas, como "sem SEO", e "API pública" de outro sistema não contam; "catálogo" sozinho só conta sem login, chave nem uso interno) | Site de várias páginas: cada página tem endereço, título e HTML próprios |
| Catálogo público indexável e painel autenticado no mesmo projeto | Híbrido |
| Demais casos (dados atrás de login, telas trocadas no cliente) | SPA autenticada (painel) |

### Navegação

| Limite | Valor | Efeito |
| --- | --- | --- |
| `TopBarMaxDestinations` | 6 | Até 6 destinos **e** menos de 3 áreas: barra superior |
| `SidebarMinAreas` | 3 | 3 áreas ou mais, ou mais de 6 destinos: menu lateral agrupado por área |
| `CollapsibleMinDestinations` | 8 | Menu lateral recolhível (ícones) a partir daqui |
| `SubmenuMinChildren` | 2 | Páginas avulsas de uma área (conta, perfil, segurança) viram submenu |
| `BreadcrumbMinDepth` | 3 | Breadcrumb quando a rota passa de 3 níveis (área, recurso, item, subcoleção) |
| `ExistingTopBarOverflow` | 8 | Projeto com barra superior e mais destinos que isso: pergunta se migra para o menu lateral |

No celular, o menu lateral vira uma gaveta com a mesma lista; o site público usa barra superior e rodapé.

### Criar, editar e detalhar

| Limite | Valor | Efeito |
| --- | --- | --- |
| `ModalMaxFields` | 3 | Até 3 campos e poucas dependências: janela (modal) |
| `DrawerMaxFields` | 6 | De 4 a 6 campos: gaveta lateral, mantendo a lista visível; acima, página própria |
| `RelationsToBump` | 2 | 2 relações ou mais com outros recursos sobem um degrau (janela vira gaveta, gaveta vira página) |
| `AssumedFields` | 5 | Campos assumidos quando não há contrato (marcado como premissa) |
| `DetailPageMinFields` | 8 | Detalhe com 8 campos ou mais, ou com subcoleções: página; abaixo disso, uma gaveta de leitura |

Recurso único por pessoa (perfil, segurança, preferências) fica no cartão da própria tela. Apagar sempre pede confirmação
numa janela.

### Lista e filtros

| Limite | Valor | Efeito |
| --- | --- | --- |
| `InlineFiltersMax` | 4 | Até 4 filtros: formulário na barra acima da lista; acima disso, busca na barra e "mais filtros" numa gaveta |
| `PagedListMinFields` | 4 | Sem contrato, lista com 4 campos por linha ou mais é paginada no servidor, com filtros e página na URL |
| `ConfirmResourcesAbove` | 12 | Mais de 12 recursos reconhecidos pelo texto: pergunta quais têm tela própria |

Toda lista trata os estados de carregamento, vazio e erro (REF-R10).

## 3. O exemplo: um frontend de referência com Next.js

O formato foi calibrado lendo um frontend real de recrutamento (`EMP-FE` no [catálogo](../organizacao/ARCHITECTURE_REFERENCE_CATALOG.md),
leitura estática, nada executado). O que ele faz e o que o Spock tirou daí:

| O exemplo faz | Padrão |
| --- | --- |
| Grupos de rota para login, área autenticada, páginas públicas e páginas de status; uma casca só na área autenticada | REF-R13, REF-R14 |
| Menu lateral agrupado por área, recolhível, com cabeçalho, atalho "pular para o conteúdo" e a mesma lista numa gaveta no celular | REF-R13, REF-R19 |
| Menu montado pelos papéis da pessoa; o destino some sem a permissão | REF-R20 |
| Lista com barra de filtros, paginação no servidor e estado na URL | REF-R15 |
| Criar e editar em **página própria**, com cabeçalho de ações fixo e os mesmos campos nas duas | REF-R16 |
| Formulário curto de conta dentro de um cartão | REF-R17 |
| Apagar com janela de confirmação | REF-R18 |

**O que não vem do exemplo.** Ele não usa janela nem gaveta para cadastro e não tem breadcrumb. Os degraus de janela (até 3
campos) e de gaveta (4 a 6), a gaveta de detalhe de leitura, a gaveta de "mais filtros", o breadcrumb e os números de
`InterfaceLayoutRules` são **regras do Spock**, escolhidas por critério de uso ("cabe sem rolar", "mantém a lista à vista").
O catálogo diz qual é qual, para ninguém citar o exemplo como autoridade do que ele não faz.

Os ids `REF-R13` a `REF-R21` (e `REF-R22` a `REF-R26`, da estrutura de pastas) estão na seção 3.2 do catálogo, e a ferramenta `spock_architecture_reference` os devolve como
os demais (por id ou por tecnologia).

## 4. Onde fica registrado

`.spock/arquitetura/interface.json`, chave `layout` (a decisão do design system continua na chave `designSystem`, do mesmo
arquivo):

- `signals`: os números da seção 1;
- `kind`, `navigation`, `resources[]`: a recomendação, cada item com o `reason` em português que mostra a conta;
- `questions[]`: o que o escopo não respondeu (`auth`, `resources`, `contract`, `fields`, `resources-confirm`, `seo`,
  `existing-navigation`, `integration`), cada uma com a premissa assumida;
- `declared`: decisões diferentes da recomendação, com o motivo (seção 6);
- `origin`: `recommended` ou `declared`.

A análise roda **sozinha** em três momentos: ao gerar e ao revisar o desenho em Da ideia ao projeto (entra na arquitetura e
no backlog, e na aprovação), e quando uma tarefa de interface chega a um projeto que ainda não tem a análise (o briefing e o
Harness a calculam na hora, sem gravar nada).

## 5. Quem segue a decisão

| Consumidor | O que faz |
| --- | --- |
| **Da ideia ao projeto** (tela) | Mostra o bloco "Formato da interface" na arquitetura e um resumo no backlog (seção 7) |
| **Harness** | A regra de React ganha o formato decidido, em inglês e com os padrões `REF-R*`, para o agente da IDE |
| **Esqueleto do projeto** | Com recursos conhecidos, gera a casca da aplicação: `navigation.ts` e `routes.ts` com as rotas por recurso, `app-layout.tsx` com menu lateral (MUI `List` + `Drawer`/`Button` do kit no celular + `Breadcrumb` do kit) ou barra superior, e um teste que renderiza a casca e passa no axe. A conferência do esqueleto tem 3 verificações novas: casca, rotas e teste |
| **Briefing da tarefa** | As restrições do formato do recurso entram nas restrições da tarefa que o agente recebe |
| **Revisão de código** | `QR-UI-005` (padrão diferente do decidido: formulário como página onde se decidiu gaveta, ou o contrário, apagar sem confirmação) e `QR-UI-006` (lista sem as partes decididas: filtros, paginação, estados). Heurísticas: **nunca bloqueiam sozinhas**, como `QR-UI-001` a `004` |

## 6. Como corrigir uma recomendação

A recomendação não é trocada sem o motivo. Duas vias, as duas gravadas e revistas por quem aprova:

1. **Pelo agente**, na arquitetura da etapa Da ideia ao projeto: `interfaceLayout` com `kind`, `navigation` e/ou `resources`
   (`name`, `create`, `edit`, `detail`) e o `reason`. O motor confere valores conhecidos e a presença do motivo (verificação
   `interface-layout`).
2. **À mão**, em `.spock/arquitetura/interface.json`, em `layout.declared` com o mesmo formato. Sobrevive a uma nova
   análise.

A decisão corrigida aparece como `Decidido no desenho, diferente da recomendação`, e a divergência fica listada com o motivo.

## 7. Na tela Da ideia ao projeto

Na etapa Arquitetura: tipo do projeto, navegação (com recolhimento, agrupamento e breadcrumb), quantidade de recursos e se o
contrato da API foi lido; a justificativa; a lista de recursos com o padrão de cada um e, em "Por que este padrão", a conta
feita; as divergências; e um aviso com as perguntas em aberto e o que o Spock assumiu por enquanto. Na etapa Backlog entra só
o resumo. A análise é calculada pelo motor: ao aprovar, a tela não a devolve como se fosse decisão da pessoa.

## 8. Como foi provado

- Testes do motor para: painel pequeno; painel com muitos recursos e CRUD; site público; OpenAPI grande (JSON e YAML);
  projeto sem contrato; registro e correção; Harness; esqueleto; briefing; revisão de código.
- Contrato orientado a tarefa (`InterfaceTaskContractTests`, sintético e sem nomes de empresa, com a forma de rotas do caso
  real): JSON, YAML, convivência com o cadastro clássico, reconhecimento tolerante de nomes, recurso declarado sem rota,
  sinal público (negação, catálogo, bloco gravado pelo Spock, híbrido que continua híbrido). Conferido também, só leitura, com
  o contrato do caso real fora do repositório: 4 recursos de trabalho (pedidos, catálogo, locatário, dados de referência) e
  os 5 nomes declarados pelo agente reconhecidos.
- **Prova de ponta a ponta**: o plano do esqueleto foi materializado numa pasta temporária (menu lateral com 9 recursos em 2
  áreas, e barra superior com 3 recursos) e passou por `tsc -b`, `npm run build`, `npm run lint` e `npm run test` (22 e 16
  testes), com o axe sem violações; a casca foi vista no navegador.
- **Achado no kit** (`@mariliz/ui-kit` 0.11.1): o componente `Menu` reprova no axe (um item de lista fora da lista e, com
  submenu, controles dentro de controles). Por isso a casca monta a lista de navegação com o MUI e usa o `Drawer`, o `Button`
  e o `Breadcrumb` do kit. Quando o kit corrigir, o esqueleto volta a usar o `Menu`.

## 9. Contratos orientados a tarefa (correção de 2026-12-18)

Achado numa rodada real: um painel sobre uma API de administração com rotas como `/api/orders/not-imported`,
`/api/tenants/{tenantId}/enable` e `/api/reference-data/brands/sync` saiu da análise com dois recursos errados (um deles,
uma rota de entrada de outro sistema) e nenhum dos recursos de trabalho. O `OpenApiSurface` agora lê assim:

| Rota | O que vira |
| --- | --- |
| Primeiro segmento depois de `/api` e da versão | O recurso (área do caminho). Segmentos de ação (`not-imported`, `enable`, `reprocess`, `sync`) nunca são recurso |
| `GET /area/consulta` (sem `{id}`) | Uma consulta de leitura: tabela com filtros e paginação; várias consultas na mesma área são abas (`ReadViews`). Detalhe em gaveta; sem criar nem apagar |
| `GET /area/{id}/filho` | Seção do item (subcoleção) |
| `POST /area` com corpo | Cadastro só quando a área também tem lista ou item (`GET`/`PUT`/`DELETE` por `{id}`); sozinho é uma ação com formulário |
| `POST`/`PUT`/`DELETE` em rota de ação | Ação (`Actions`). De impacto (`DELETE`, nome da rota como `enable`, `disable`, `reprocess`, `redrive`, `sync`, `link`, ou `POST` sem corpo) abre confirmação em janela; a que pede dados segue a regra de formulário (`ActionFields`) |
| Área sem lista, com itens por identificador e ações | Área de trabalho (`Workspace`): entra no menu, a tela é a página do item com seções e ações |
| Área só de `POST`/`GET` sem chave de acesso, num contrato em que as outras exigem chave | Integração entre sistemas: não é tela; vira a pergunta `integration` |

**Reconhecimento do recurso declarado pelo agente.** O nome é comparado sem acento, caixa nem plural; depois por palavras
em comum com o nome, a área e os trechos de caminho do recurso, com um glossário curto português-inglês (pedido/order,
vínculo/link, prazo/deadline, agenda/schedule...) e seis letras iniciais em comum. Se mesmo assim nada bate, o recurso entra
como **declarado, sem rota correspondente** (marcado como premissa) e o aviso diz o que fazer: expor a rota na API ou repetir
a escolha com o nome de um recurso lido. Escolha que o contrato não permite (criar numa lista de leitura) é dita na
divergência, em vez de sumir.

**Sinal público.** Duas causas do "Híbrido" indevido: a palavra de domínio "catálogo" e o bloco "Formato da interface" que o
próprio Spock grava na arquitetura ("área pública", "SEO"), relido como se fosse o escopo. Agora o leitor ignora esse bloco,
descarta menções negadas e "API pública" de outro sistema, e trata "catálogo" como sinal público só quando nada diz que o
acesso é restrito. Palavras como público, visitantes, vitrine, landing, blog e buscadores continuam valendo.

## 10. O que ficou para depois

- Gravar a análise calculada na hora quando uma tarefa de interface chega a um projeto sem desenho (hoje só vive na memória
  do briefing e do Harness).
- Corrigir a recomendação pela própria tela (hoje é pelo agente ou à mão).
- Baixar um OpenAPI remoto (hoje a análise só lê o contrato que está numa pasta do projeto e pergunta o resto).
- Heurísticas de texto mais ricas para áreas e papéis; breadcrumb e menu por área e por papel no esqueleto (REF-R20 ainda é
  só orientação para o agente).
- A estrutura de pastas do código (pasta por feature, service por domínio) é decidida junto e documentada em [../estrutura-de-pastas-do-codigo/README.md](../estrutura-de-pastas-do-codigo/README.md).
- Casca para outros frameworks (Angular consome a decisão no Harness e no briefing, mas o esqueleto só gera React).
- Propor ao kit componentes de layout e um `Menu` acessível (REF-R13).
