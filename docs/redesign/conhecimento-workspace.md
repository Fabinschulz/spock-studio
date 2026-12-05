# Redesign · Conhecimento em área de trabalho

Segundo módulo no padrão do [Banco de dados](banco-de-dados-workspace.md), em 2026-12-05. A tela `/projeto/conhecimento` era uma
página longa com quatro seções empilhadas (índice, conhecimento aprovado, biblioteca, entregas). Agora é uma `Workspace`: as
áreas numa lista ao lado e o painel da área escolhida no centro.

**O que não mudou:** nenhuma função. As três seções de curadoria (`KnowledgeRegistrySection`, `SharedLibrarySection`,
`ContextDeliveriesSection`) entram como painéis sem alteração, com os testes que já tinham. Só o índice foi dividido.

**Como foi visto:** num harness temporário com as fixtures de contrato (sem motor real) e nos testes. Não houve imagem de
referência. As capturas estão em `evidencias/depois-conhecimento-*.jpg`.

## Diagnóstico

| Problema | Onde | Efeito |
| --- | --- | --- |
| Quatro seções, uma abaixo da outra, numa só rolagem | `knowledge-page.tsx` | Para chegar à biblioteca ou às entregas era preciso rolar o índice inteiro |
| `KnowledgeSection` com 528 linhas: carga de dados, cinco blocos de interface e todos os textos de estado | `knowledge-section.tsx` | Difícil de mudar um bloco sem tocar nos outros |
| Fontes externas, decisões e mapa dentro de um bloco recolhível e de cartões | mesma | O que o dono mais confere (o que sai para o provedor de IA) ficava no meio da página |
| Nada dizia, à vista, quantos arquivos, fontes e decisões havia | mesma | Era preciso abrir cada bloco |

## Arquitetura

```
Conhecimento  Loja
┌ Áreas ──────────────┬──────────────────────────────────────────────┐
│ ÍNDICE DO PROJETO   │ Arquivos e índice            [Ler de novo][Atualizar agora]
│ ▸ Arquivos e índice │ …painel da área escolhida, rola sozinho…     │
│   Mapa do projeto   │                                              │
│   Fontes externas   │                                              │
│   Decisões regist.  │                                              │
│ CURADORIA           │                                              │
│   Conhecimento apr. │                                              │
│   Biblioteca comp.  │                                              │
│ AUDITORIA           │                                              │
│   Contexto entregue │                                              │
└─────────────────────┴──────────────────────────────────────────────┘
```

| Área | Painel | Dados |
| --- | --- | --- |
| Arquivos e índice | `FilesPanel` | índice lido uma vez no workspace |
| Mapa do projeto | `MapPanel` | idem (leitura do mapa à parte: se falhar, só esta área diz) |
| Fontes externas | `ExternalPanel` | idem |
| Decisões registradas | `DecisionsPanel` | idem |
| Conhecimento aprovado | `KnowledgeRegistrySection` | lê o que é dele |
| Biblioteca compartilhada | `SharedLibrarySection` | idem |
| Contexto entregue | `ContextDeliveriesSection` | idem |

O índice é lido **uma vez**, em `useKnowledgeIndex`, e dividido entre as quatro áreas dele. O "Ler de novo", o "Atualizar agora",
o resultado da ação e o andamento da atualização em segundo plano vivem em `IndexPanel`, comum às quatro, então a atualização
continua sendo acompanhada ao trocar de área. Nas áreas de curadoria o botão de atualizar o índice não aparece: não é delas.

### Lista lateral

A lista só mostra um número quando o motor o leu: "3 arquivos · 1 no índice", "2 vinculadas", "0 decisões". As áreas que leem os
próprios dados (aprovado, biblioteca, entregas) aparecem só com o nome; o item não finge uma contagem para não disparar três
leituras a mais ao abrir a tela.

## Design system

| Peça | Papel |
| --- | --- |
| `WorkspaceList` (novo, `shared`) | Lista lateral em grupos com título; item de uma ação, `aria-current` no atual, detalhe opcional. Serve aos próximos módulos |
| `Workspace` | Reaproveitado como veio, sem mudança |
| `PageSection` | Reaproveitado: cada painel tem o título, a descrição e as ações da área |
| `layout: 'workspace'` | O item "Conhecimento" da navegação ganhou o layout |

## Divisão do código

| Arquivo | Responsabilidade |
| --- | --- |
| `hooks/use-knowledge-index.ts` | Ler o índice e o mapa, atualizar, acompanhar o andamento |
| `domain/knowledge-text.ts` | Os textos de estado do índice (puros) |
| `domain/knowledge-areas.ts` | As áreas e a lista lateral, com as contagens lidas |
| `components/knowledge-index-panels.tsx` | Os quatro painéis do índice e seus blocos |
| `components/knowledge-workspace.tsx` | Escolher a área e montar o painel |

`knowledge-section.tsx` (528 linhas) deixou de existir; nenhum arquivo novo passa de 300.

## Testes

- `knowledge-workspace.test.tsx` (6 casos): grupos e áreas, contagens que o motor leu, cada item abre o seu painel e vira o atual,
  índice lido uma vez, "Atualizar agora" só nas áreas do índice, acessibilidade (axe).
- `WorkspaceList.test.tsx` (4 casos).
- `project-page.test.tsx`: os testes de conhecimento agora escolhem a área antes de ler o painel; o do mapa passou a dizer que, se a
  leitura do mapa falha, só a área dele mostra o erro e as outras seguem.
- `knowledge-registry.test.tsx` e `shared-library.test.tsx`: sem mudança.

## Pendências

1. **Contagem nas áreas de curadoria** (aprovado, biblioteca, entregas): exigiria ler os três recursos ao abrir a tela. Vale se o uso
   mostrar que as pessoas abrem a lista só para saber se há algo esperando aprovação ("Aguardando você").
2. **Revisão com leitor de tela** da lista e dos painéis, que o axe não substitui.
3. **Motor real:** só foi visto com fixtures.
4. Próximos módulos no mesmo padrão: Regras e assistentes, Arquitetura, Gestão.
