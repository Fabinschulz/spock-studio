# ADR-0014: Biblioteca de gráficos da Search Intelligence

**Status:** proposta. Aguarda a decisão do dono (DD-SI-2 em
[METRICAS.md](../../search-intelligence/METRICAS.md)). Nada foi instalado.

## Contexto

A área Search Intelligence precisa de poucos gráficos, todos convencionais
([METRICAS.md §4](../../search-intelligence/METRICAS.md)): barras horizontais simples e empilhadas (até 10 linhas), uma
curva de até 100 pontos e duas séries por dia sobre no máximo 300 execuções. Não há volume grande, tempo real nem
visualização exótica. O funil da recuperação é uma sequência de etapas com contagem e sai em HTML e CSS.

A interface usa React 19, `@mui/material` 9, Emotion e o `@mariliz/ui-kit`. Não há biblioteca de gráficos instalada. O único
gráfico de hoje, as barras da vista Evolução do mapa (`brain-evolution.tsx`), é SVG escrito à mão, com `role="img"`, resumo
no `aria-label` e uma tabela com os mesmos números.

Requisitos que pesam na escolha: acessibilidade (teclado, leitor de tela, alternativa em tabela), o tema do Design System nos
modos claro e escuro, a auditoria de licenças do repositório e uma dependência só para o mesmo problema.

## Opções avaliadas

Versão, licença, dependências e compatibilidade declarada foram lidas do registro do npm em 2026-12-07. O que está marcado
com (a conferir) vem da documentação de cada projeto e precisa ser visto funcionando na fase 5, antes de fechar a decisão.

| | MUI X Charts | Recharts | Apache ECharts | Chart.js | Visx |
| --- | --- | --- | --- | --- | --- |
| Pacote e versão | `@mui/x-charts` 9.19.0 | `recharts` 3.11.3 | `echarts` 6.1.0 | `chart.js` 4.6.3 com `react-chartjs-2` 6.0.0 | `@visx/xychart` 4.0.0 |
| Licença | MIT (versão comunitária) | MIT | Apache-2.0 | MIT | MIT |
| React 19 | Sim (17, 18 ou 19) | Sim (16.8 a 19) | Não depende do React; o invólucro `echarts-for-react` aceita 16 ou mais | Sim (16.8 a 19) | Sim (18 ou 19) |
| Material UI 9 | **Par declarado** (`@mui/material` 7.3 ou 9, Emotion 11): usa o tema que a tela já tem | Nenhuma: cores e tipografia passadas à mão | Nenhuma: tema próprio em objeto | Nenhuma | Nenhuma: é um conjunto de primitivas |
| Renderização | SVG | SVG | Canvas por padrão; SVG opcional | Canvas | SVG |
| Teclado e leitor de tela | Navegação por teclado e rótulos nos elementos (a conferir) | Camada de acessibilidade com setas e dica (a conferir) | Descrição gerada e padrões de preenchimento pelo módulo `aria`; sem foco por ponto no canvas (a conferir) | O canvas é opaco para o leitor de tela: tudo depende do conteúdo alternativo que a tela escrever | Nada pronto: o que houver, a tela escreve |
| Dependências diretas novas | 6, da própria MUI (`x-charts-vendor`, `x-internals`, `x-internal-gestures`, `@base-ui/utils`, `bezier-easing`, `use-sync-external-store`); o resto já está no projeto | 10, entre elas `@reduxjs/toolkit`, `react-redux`, `immer` e `reselect` | 2 (`zrender`, `tslib`), mais o invólucro | 1, mais o invólucro | 16, mais `@react-spring/web` como par |
| Tamanho descompactado no registro | 6,1 MB | 9,0 MB | 60,3 MB | 6,6 MB | 0,4 MB, fora os 13 pacotes `@visx/*` |
| Última publicação | 2026-12-03 | 2026-11-29 | 2026-05-19 | 2026-12-06 | 2026-06-11 |
| Personalização | Slots e `sx`, no padrão da MUI | Componentes compostos | Objeto de opções muito extenso | Objeto de opções e plugins | Total, à custa de escrever tudo |
| Volume grande de dados | Suficiente para o caso | Suficiente para o caso | O melhor do grupo | Bom | Depende do que se escrever |

O tamanho descompactado não é o peso no pacote do aplicativo. O acréscimo real ao bundle tem de ser medido no `vite build`
com só os gráficos usados, e entra como critério de aceite abaixo.

## Decisão proposta

**`@mui/x-charts`, versão comunitária (MIT), como a única biblioteca de gráficos do aplicativo.**

1. É a que entra sem um segundo sistema de tema: a tela já usa `@mui/material` 9 e Emotion, que são os pares que ela pede.
   Cores, tipografia e modo claro ou escuro vêm do tema do `@mariliz/ui-kit`.
2. SVG: herda o CSS e pode ser conferido nos testes com o axe.
3. As dependências novas são da mesma família e da mesma licença do que já passou pela auditoria.
4. Cobre o que a área precisa (barras horizontais, barras empilhadas, linha) sem recursos pagos: nenhum gráfico previsto usa
   o que só existe nas versões Pro e Premium.

**O que não muda com a biblioteca:** todo gráfico tem tabela com os mesmos números e resumo em texto. A biblioteca ajuda no
teclado e na dica; a alternativa acessível é da tela, não dela.

**O funil da recuperação não usa a biblioteca.** É uma lista ordenada de etapas com contagem.

### Por que não as outras

- **Recharts:** atende, mas traz Redux Toolkit, React Redux e Immer como dependências de execução e pede um mapeamento manual
  do tema. Seria a escolha se o projeto não usasse a MUI.
- **ECharts:** o mais capaz, e desnecessário aqui. Canvas por padrão, o maior do grupo, licença Apache-2.0 (pede aviso de
  licença na distribuição) e tema próprio. Volta à mesa se aparecer volume grande ou um tipo de gráfico que a MUI não tem.
- **Chart.js:** só canvas. A acessibilidade inteira ficaria por conta da tela.
- **Visx:** primitivas de baixo nível. Daria o controle que o SVG escrito à mão já dá, com 16 pacotes a mais.
- **SVG escrito à mão, como em `brain-evolution.tsx`:** é a alternativa de dependência zero e fica como **plano B**. Serve bem
  para barras; para a linha com eixo, escala, dica e teclado seria reescrever o que a biblioteca entrega.

## Critérios de aceite (fase 5)

A decisão só fecha quando, com a biblioteca instalada numa branch:

1. A auditoria de licenças passa com as dependências novas, sem exceção nova.
2. O acréscimo ao bundle, medido no `vite build` antes e depois, está registrado aqui.
3. A navegação por teclado e o que o leitor de tela anuncia foram vistos funcionando nos três tipos de gráfico, e o que
   faltar está coberto pela tabela.
4. Os gráficos respeitam a redução de movimento e os dois temas, com contraste conferido.
5. O `brain-evolution.tsx` continua como está: migrá-lo é outra decisão.

Se o item 1 ou o 3 falhar, vale o plano B.

## Consequências

- Uma dependência de execução nova na interface, com as transitivas da MUI.
- A versão acompanha a do `@mui/material`: sobe junto, na mesma atualização.
- Recursos das versões pagas ficam proibidos por revisão: o pacote comunitário é o único instalado.
