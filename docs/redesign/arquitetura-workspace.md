# Redesign · Arquitetura em área de trabalho

Quarto módulo no padrão do [Banco de dados](banco-de-dados-workspace.md), do [Conhecimento](conhecimento-workspace.md) e de
[Regras e assistentes](regras-assistentes-workspace.md), em 2026-12-05. `/projeto/arquitetura` era uma página com três seções
empilhadas (avaliação do agente, plano de modernização e análise do Spock). Agora é uma `Workspace`: as áreas numa lista ao lado e o
painel da escolhida no centro.

**O que não mudou:** nenhuma função. A avaliação, o plano (com a aprovação passo a passo e os saltos de versão) e a análise mantêm
texto, estados e testes. Nada nesta tela muda o código: o agente avalia e propõe, a pessoa aprova.

**O que mudou fora da tela:** Arquitetura ganhou **item próprio no menu do Projeto** (antes só se chegava por links e pela busca).
Sem isso a tela não teria como pedir o layout de área de trabalho, que é decidido pelo item do menu. A entrada avulsa que a busca
tinha para ela (`OFF_MENU`) saiu, para não duplicar o comando.

**Como foi visto:** num harness temporário com as fixtures de contrato (sem motor real) e nos testes. Sem imagem de referência e sem
capturas no repositório.

## Diagnóstico

| Problema | Onde | Efeito |
| --- | --- | --- |
| Três seções, uma abaixo da outra, numa só rolagem | `architecture-page.tsx` | O plano, onde se decide, ficava depois da avaliação inteira |
| A página tinha de ler tudo antes de mostrar qualquer coisa (um erro na arquitetura escondia também o plano) | `ArchitectureContent` | As duas leituras são independentes e agora falham separadas |
| Nada dizia, à vista, se havia avaliação, violação ou passo esperando | todas | Era preciso rolar até cada seção |
| Sem item de menu | `navigation.tsx` | A tela só aparecia por link; não dava para escolher o layout |

## Arquitetura

```
Arquitetura  svc-pedidos
┌ Áreas ──────────────────┬──────────────────────────────────────────────┐
│ DIAGNÓSTICO             │ Avaliação do seu agente       [Ler de novo]   │
│ ▸ Avaliação do agente   │ …painel da área escolhida, rola sozinho…      │
│   Conferida · 1 diverg. │                                               │
│   Análise do Spock      │                                               │
│   1 violação de direção │                                               │
│ EVOLUÇÃO                │                                               │
│   Plano de modernização │                                               │
│   2 passos · 1 aguarda  │                                               │
└─────────────────────────┴──────────────────────────────────────────────┘
```

| Área | Painel | Dados |
| --- | --- | --- |
| Avaliação do agente | `AssessmentSection` | arquitetura, lida **uma vez** no workspace (`useArchitecture`) |
| Análise do Spock | `AnalysisSection` | idem |
| Plano de modernização | `ModernizationSection` | plano, lido uma vez (`useModernization`) |

As duas leituras (arquitetura e plano) acontecem ao abrir a tela, como antes, mas agora a lista lateral usa o resultado para dizer o
que há em cada área, e trocar de área não lê de novo. Se uma leitura falha, só as áreas que dependem dela mostram o motivo.

### Lista lateral

Só mostra o que a leitura trouxe, e só depois dela:

| Item | Texto |
| --- | --- |
| Avaliação do agente | "Ainda não gravada", "N verificações falhando" ou "Conferida · N divergências" |
| Análise do Spock | "N violações de direção" ou "Sem violações de direção" (tamanho e testes não contam) |
| Plano de modernização | "Ainda não gravado", "Não passou nas verificações" ou "N passos · M aguardam você" (pendente ou que mudou depois da decisão) |

## Design system

| Peça | Papel |
| --- | --- |
| `Workspace`, `WorkspaceList` | Reaproveitados sem mudança |
| `WorkspacePanel` (novo, `shared`) | O painel que ocupa o que sobra da altura e rola sozinho. Estava repetido em Conhecimento e Regras e assistentes, que agora o usam; saíram dois `.module.scss` |
| `PageSection` | Cada painel tem o título, a descrição e as ações da área |
| `layout: 'workspace'` | O item "Arquitetura" do menu ganhou o layout |

## Divisão do código

| Arquivo | Responsabilidade |
| --- | --- |
| `hooks/use-architecture.ts` | Ler a arquitetura e o plano, com "Ler de novo" que mantém o resultado anterior |
| `domain/architecture-areas.ts` | As áreas, a lista lateral e os textos de resumo (puros) |
| `components/architecture-workspace.tsx` | Escolher a área e montar o painel |
| `components/architecture-assessment-section.tsx` | Avaliação do agente e o pedido para colar no agente |
| `components/architecture-analysis-section.tsx` | Análise do Spock: violações de direção, tamanho e testes |
| `modernization-section.tsx` | O plano de modernização, agora recebendo a leitura em vez de fazê-la |

`architecture-page.tsx` caiu de 234 linhas para 12.

## Testes

- `architecture-areas.test.ts` (7 casos): cada resumo só diz o que foi lido; violação conta só `warning`; "aguarda você" soma pendente e
  mudado depois da decisão.
- `architecture-page.test.tsx` (11 casos): abre na avaliação; a análise é outra área; a lista diz o que cada leitura trouxe; as leituras
  são feitas uma vez e trocar de área não repete; o plano e os saltos de versão escolhem a área antes; axe nas áreas.
- `navigation.test.ts`, `app-shell.test.tsx`: Arquitetura é área de trabalho e entra na lista do Projeto.

## Pendências

1. **Revisão com leitor de tela** da lista e dos painéis, que o axe não substitui.
2. **Motor real:** visto em 2026-12-06, com o próprio repositório como projeto: as três áreas abrem com os dados dele. A primeira
   leitura levou cerca de 15 s, coberta pela barra de carregamento. Ainda não se viu uma avaliação gravada pelo agente nem um plano.
3. **Avaliação e plano em abas dentro de uma área** é uma possibilidade se a tela do plano crescer; hoje cabe como painel.
