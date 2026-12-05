# Redesign · Regras e assistentes em área de trabalho

Terceiro módulo no padrão do [Banco de dados](banco-de-dados-workspace.md) e do [Conhecimento](conhecimento-workspace.md), em
2026-12-05. "Regras e assistentes" tinha duas telas de leitura empilhadas (`/projeto/harness`: Harness aplicado e Revisões) e uma
terceira à parte (`/projeto/catalogo`: biblioteca, política do hook e servidores MCP). Agora as duas rotas de leitura são uma
`Workspace`: as áreas numa lista ao lado e o painel da escolhida no centro. A jornada **Configurar** continua sendo uma página
passo a passo, fora da área de trabalho.

**O que não mudou:** nenhuma função. Os painéis (`HarnessSection`, `RevisionsSection`, `McpSection`, `PolicySection` e o corpo
da biblioteca) mantêm o texto, os estados e os testes que já tinham. "Dispensar" e "Voltar a aplicar" continuam abrindo o
Configurar com o pedido: a tela segue só de leitura, e nada muda sem plano, diferença e aprovação.

**Como foi visto:** num harness temporário com as fixtures de contrato (sem motor real), nos testes e no axe. Sem imagem de
referência e sem capturas no repositório.

## Diagnóstico

| Problema | Onde | Efeito |
| --- | --- | --- |
| Três blocos (Harness, revisões e, noutra rota, biblioteca, política e MCP), cada rota com suas seções empilhadas | `harness-page.tsx`, `catalog-page.tsx` | Para chegar à política ou aos servidores MCP era preciso rolar o catálogo inteiro (36 cartões) |
| Nada dizia, à vista, se o Harness pedia atenção | `HarnessSection` | Só abrindo a tela se via "1 modificado à mão" |
| A biblioteca, a política e o MCP liam seus dados ao abrir a rota, mesmo sem serem olhados | `CatalogView` | Três leituras a cada abertura |

## Arquitetura

```
Regras e assistentes  svc-pedidos                                   [Configurar]
┌ Áreas ─────────────────┬──────────────────────────────────────────────────┐
│ NESTE PROJETO          │ Harness aplicado                [Conferir de novo]│
│ ▸ Componentes aplic.   │ …painel da área escolhida, rola sozinho…          │
│   12 componentes · 1   │                                                    │
│   pede atenção         │                                                    │
│   Revisões             │                                                    │
│ CAPACIDADES            │                                                    │
│   Biblioteca de cap.   │                                                    │
│   Servidores MCP       │                                                    │
│   Política do hook     │                                                    │
└────────────────────────┴──────────────────────────────────────────────────┘
```

| Área | Painel | Dados |
| --- | --- | --- |
| Componentes aplicados | `HarnessSection` | estado do Harness, lido **uma vez** no workspace (`useHarnessStatus`) |
| Revisões | `RevisionsSection` | lê o que é dela |
| Biblioteca de capacidades | `CatalogLibrary` | idem; cartões sobre o canvas pontilhado |
| Servidores MCP | `McpSection` | idem |
| Política do hook | `PolicySection` | idem (não depende de projeto) |

Só a área escolhida existe, então só ela lê o que é dela: ao abrir a tela, o motor responde a uma leitura (o Harness), não a cinco.

### Rotas

| Rota | Abre em |
| --- | --- |
| `/projeto/harness` | Componentes aplicados |
| `/projeto/catalogo` | Biblioteca de capacidades (o catálogo era a aba "Biblioteca de capacidades") |
| `/configurar` | Continua página: a jornada passo a passo não cabe numa área de trabalho |

As duas primeiras rotas renderizam o mesmo `HarnessWorkspace`; a segunda só muda a área inicial. Trocar de área dentro da tela não
muda o endereço.

### Sem projeto aberto

`/projeto/catalogo` sempre aceitou abrir sem projeto (catálogo geral). Continua: a lista lateral traz só o que não depende de um
projeto, **Biblioteca de capacidades** e **Política do hook**; o cabeçalho diz "Catálogo geral" e não há botão Configurar.
`/projeto/harness` sem projeto continua mostrando o convite para abrir um.

### Lista lateral

A lista só mostra um número quando o motor o leu: "12 componentes · 1 pede atenção" (modificado à mão + ausente), "4 componentes
íntegros", "Ainda não aplicado" ou "Lock ilegível". Enquanto o Harness não foi lido, o item fica só com o nome. As demais áreas
aparecem só com o nome, como no Conhecimento, para não disparar leituras que ninguém pediu.

## Design system

| Peça | Papel |
| --- | --- |
| `Workspace`, `WorkspaceList` | Reaproveitados sem mudança |
| `PageSection` | Cada painel tem o título, a descrição e as ações da área |
| `dot-canvas` | Fundo dos cartões da biblioteca, como o canvas do Banco; filtros e texto corrido ficam no fundo liso |
| `NavTab.layout` (novo) | Uma aba pode ter layout próprio. A jornada Configurar divide o item "Regras e assistentes" com a área de trabalho e precisa seguir como página; `layoutOf` olha a aba antes do item |

## Divisão do código

| Arquivo | Responsabilidade |
| --- | --- |
| `hooks/use-harness-status.ts` | Ler o estado do Harness, com "Conferir de novo" que mantém o resultado anterior |
| `domain/harness-areas.ts` | As áreas e a lista lateral (com e sem projeto), o resumo do Harness lido |
| `components/harness-workspace.tsx` | Escolher a área e montar o painel; o atalho para o Configurar no cabeçalho |
| `components/catalog-library.tsx` | A biblioteca (busca, filtro por tipo, grupos, detalhe no drawer), extraída do `catalog-page.tsx` |
| `components/harness-workspace.module.scss` | O painel que rola sozinho e o canvas da biblioteca |

`catalog-page.tsx` e `harness-page.tsx` ficaram com poucas linhas cada: escolhem a área inicial e montam o workspace.

## Testes

- `harness-areas.test.ts` (5 casos): o resumo só diz o que foi lido; atenção soma modificado e ausente; grupos com e sem projeto.
- `project-page.test.tsx`: a lista lateral diz o que o Harness lido pede, cada área abre o seu painel e vira a atual, só a área
  escolhida lê o que é dela, o atalho Configurar leva à jornada, e a tela passa no axe. Os testes de revisões escolhem a área antes.
- `catalog-page.test.tsx` (23 casos): a biblioteca abre escolhida; política e MCP abrem pela lista lateral; se a política ou o
  inventário falham, só a área deles mostra o motivo; sem projeto, o MCP não existe e nada é pedido além do catálogo.
- `navigation.test.ts`: Regras e assistentes e a biblioteca são área de trabalho; Configurar segue como página.

## Pendências

1. **Revisão com leitor de tela** da lista e dos painéis, que o axe não substitui.
2. **Motor real:** só foi visto com fixtures de contrato.
3. **Endereço por área:** trocar de área não muda a URL; se for útil voltar ao mesmo painel pelo histórico, a área passa a ser parte
   da rota.
4. Próximos módulos no mesmo padrão: Arquitetura e Gestão.
