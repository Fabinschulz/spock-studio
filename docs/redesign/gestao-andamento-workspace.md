# Redesign · Andamento (Gestão) em área de trabalho

Quinto módulo no padrão do [Banco de dados](banco-de-dados-workspace.md), do [Conhecimento](conhecimento-workspace.md), de
[Regras e assistentes](regras-assistentes-workspace.md) e da [Arquitetura](arquitetura-workspace.md), em 2026-12-06. O Andamento
(`/gestao`) era uma página com a faixa "O que pede atenção" e cinco abas. Agora é uma `Workspace`: as áreas numa lista ao lado e o
painel da escolhida no centro.

**Escopo:** só o Andamento, que é a tela da Gestão com várias áreas. Portfólio (uma tabela), Assistente e Relatório (um formulário e
um texto) e Uso de modelos têm uma coisa só a mostrar e seguem como página; dividi-las em áreas seria enfeite. As decisões da
[gestao.md](gestao.md) (DG1 a DG6) continuam valendo, e a validação com ferramenta vinculada de verdade (seção 6) continua pendente.

**O que não mudou:** nenhuma função. Cada seção mantém texto, estados e testes; o período comum de semanas (DG3) segue valendo para
o Andamento e o Relatório; o que ainda não é calculado aparece dito como ausente, nunca como zero.

**O que mudou fora da tela:** o item "Andamento" do menu ganhou `layout: 'workspace'`. O Relatório está sob o mesmo prefixo
(`/gestao/relatorio`) e segue como página, porque vale o item de prefixo mais específico.

**Como foi visto:** num harness temporário com as fixtures de contrato (com ferramenta e sem ferramenta) e nos testes. Sem imagem de
referência e sem capturas no repositório.

## Diagnóstico

| Problema | Onde | Efeito |
| --- | --- | --- |
| A faixa de atenção ocupava o alto e empurrava as abas para baixo | `management-page.tsx` | Em janela baixa sobrava pouco para o conteúdo da aba |
| Nada dizia, à vista, quantos riscos ou fontes havia | abas | Era preciso abrir cada aba; só Riscos trazia o número no rótulo |
| O período estava num cabeçalho de página, longe do painel | `PeriodField` | Passa para as ações do cabeçalho da área de trabalho |

## Arquitetura

```
Andamento  svc-pedidos                              [Período: Últimas 8 semanas]
┌ Áreas ──────────────────┬──────────────────────────────────────────────┐
│ ANDAMENTO               │ O que pede atenção                            │
│ ▸ Visão geral           │ 3 riscos ativos, 1 de gravidade alta.         │
│   2 pontos de atenção   │ Atividades · Previsão de entrega              │
│   Entregas              │ …painel da área escolhida, rola sozinho…      │
│   Riscos                │                                               │
│   3 riscos ativos       │                                               │
│ REGISTRO E DADOS        │                                               │
│   Decisões              │                                               │
│   Fontes                │                                               │
│   1 fonte vinculada     │                                               │
└─────────────────────────┴──────────────────────────────────────────────┘
```

| Área | Painel |
| --- | --- |
| Visão geral | Faixa "O que pede atenção", atividades e previsão de entrega |
| Entregas | Fluxo e marcos |
| Riscos | Riscos detectados e histórico |
| Decisões | Registro de decisões (só se acrescenta, não se edita) |
| Fontes | Fontes de dados, execuções ligadas a itens e o que ainda não é calculado |

As fontes (integrações, indicadores, previsão e riscos) são lidas **uma vez** ao abrir a tela, como antes, e trocar de área não lê de
novo. Trocar o período lê de novo e mantém a área escolhida. Cada painel carrega só o que as seções dele pedem (marcos, histórico de
riscos, execuções ligadas e decisões).

### Sem ferramenta vinculada

Só restam **Visão geral** (que diz a falta e o que aparece depois de vincular, com uma ação) e **Decisões** (que se registram à
mão). As outras áreas saem da lista, porque não teriam o que mostrar; se a área escolhida deixa de existir, volta para a visão geral.

### Lista lateral

Só descreve o que a leitura trouxe, e só depois dela:

| Item | Texto |
| --- | --- |
| Visão geral | "Sem dados sincronizados", "Nada pede atenção" ou "N pontos de atenção" |
| Riscos | "Sem dados sincronizados", "Sem riscos ativos" ou "N riscos ativos" |
| Fontes | "N fontes vinculadas" |
| Entregas, Decisões | só o nome: não há um número que não precise de mais contexto |

## Design system

| Peça | Papel |
| --- | --- |
| `Workspace`, `WorkspaceList`, `WorkspacePanel` | Reaproveitados sem mudança |
| `PageSection` | Cada seção mantém o título e as ações |
| `layout: 'workspace'` | O item "Andamento" do menu ganhou o layout |

Saiu o `.tab` do `management.module.scss`, que só empilhava as seções de cada aba e agora é do `WorkspacePanel`.

## Divisão do código

| Arquivo | Responsabilidade |
| --- | --- |
| `hooks/use-management-reading.ts` | Ler as fontes, os indicadores, a previsão e os riscos de uma vez |
| `domain/management-areas.ts` | As áreas, a lista lateral, o que está disponível sem fonte e os textos de resumo (puros) |
| `components/management-workspace.tsx` | Escolher a área e montar o painel |
| `management-page.tsx` | Só o quadro do projeto (`ProjectPageFrame`) |

## Testes

- `management-areas.test.ts`: cada resumo só diz o que foi lido; a ausência de dado é dita e não vira zero; sem fonte só ficam duas
  áreas; a área escolhida volta para a visão geral quando some.
- `management-page.test.tsx`: as cinco áreas com o resumo de cada uma, a leitura única (trocar de área não lê de novo, trocar o período
  mantém a área e lê outra vez), o caso sem ferramenta, e as seções de cada área com axe.
- `navigation.test.ts`: o Andamento é área de trabalho e o Relatório segue página.

## Pendências

1. **Revisão com leitor de tela** da lista e dos painéis, que o axe não substitui.
2. **Ferramenta vinculada:** com o motor real (2026-12-06) foram vistos o caso sem ferramenta e as Decisões. O caso com ferramenta só
   foi visto com fixtures: a validação com a ferramenta do dono (DG5, seção 6 de [gestao.md](gestao.md)) continua sendo a etapa própria.
3. Portfólio, Assistente, Relatório e Uso de modelos seguem páginas; é decisão, não esquecimento.
