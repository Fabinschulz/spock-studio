# ADR-0014: Biblioteca de gráficos da Search Intelligence

**Status:** aceita. O dono decidiu a DD-SI-2 em 2026-12-08: `@mui/x-charts`, versão comunitária. A biblioteca foi instalada
na fase 5 da Search Intelligence, e os critérios de aceite estão conferidos em "Resultado da fase 5".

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
com (a conferir) vinha da documentação de cada projeto. Para a biblioteca escolhida, o que foi visto funcionando está em
"Resultado da fase 5". As outras quatro não foram instaladas: a coluna delas continua sendo o que a documentação diz.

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

## Decisão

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

A decisão só fechava quando, com a biblioteca instalada numa branch:

1. A auditoria de licenças passa com as dependências novas, sem exceção nova.
2. O acréscimo ao bundle, medido no `vite build` antes e depois, está registrado aqui.
3. A navegação por teclado e o que o leitor de tela anuncia foram vistos funcionando nos três tipos de gráfico, e o que
   faltar está coberto pela tabela.
4. Os gráficos respeitam a redução de movimento e os dois temas, com contraste conferido.
5. O `brain-evolution.tsx` continua como está: migrá-lo é outra decisão.

Se o item 1 ou o 3 falhasse, valia o plano B. Não foi preciso.

## Resultado da fase 5 (2026-12-08)

Instalado: `@mui/x-charts` 9.19.0, só em `desktop/ui`. O lockfile ganhou 31 pacotes: o próprio, três da mesma família
(`x-charts-vendor`, `x-internals`, `x-internal-gestures`), `@mui/utils` e `@mui/types` 9.6.0, `bezier-easing`, os módulos do
d3 que o `x-charts-vendor` reexporta, `flatqueue`, `internmap` e os tipos correspondentes.

| Critério | Resultado |
| --- | --- |
| 1. Licenças | **Passa, sem exceção nova.** `generate_sbom.py --check` em dia com os lockfiles. Os componentes distribuídos foram de 597 para 628: os 31 novos são de risco baixo (18 MIT, 12 ISC e 1 `MIT AND ISC`). As revisões que bloqueiam continuam as 2 de antes (Npgsql e o SNI do SqlClient). Duas ressalvas, abaixo |
| 2. Bundle | Arquivos `.js` do `vite build`: de 3.084.938 para 3.433.772 bytes (348.834 a mais, 11,3%); com gzip, de 951.613 para 1.063.110 bytes (111.497 a mais, 11,7%). O pacote inicial não cresceu: a área Busca passou a ser carregada sob demanda, e os gráficos ficam num arquivo próprio de 393 kB (121 kB com gzip). Detalhe abaixo |
| 3. Teclado e leitor de tela | **Visto funcionando** no aplicativo de desenvolvimento (WebView2, Windows) nos três tipos: barras empilhadas, linha com duas séries e linha com uma. Tab leva o foco ao desenho, as setas andam pelos pontos e trocam de série, a dica abre pelo teclado e o texto anunciado traz categoria, série e valor ("04/12/2026; Sem resultado; 1"). A moldura ganha contorno enquanto o foco está no desenho. **Não foi ouvido num leitor de tela de verdade** (NVDA ou Narrador): o que se conferiu foi o texto que a biblioteca expõe para ele. O SVG fica com `aria-hidden`; o resumo da figura e a tabela cobrem o resto |
| 4. Movimento, temas e contraste | Com a redução de movimento pedida ao sistema, as barras já aparecem no tamanho final (medido: a largura somada no primeiro instante é igual à final; sem a preferência, ela cresce). O aplicativo só tem tema escuro: cada cor de série tem 3:1 ou mais contra a superfície (conferido em teste) e o axe não acusa nada com a janela larga nem em 900 x 700. Não há tema claro para conferir |
| 5. `brain-evolution.tsx` | Não foi tocado |

### Ressalvas de licença

- **`@mui/x-charts-vendor` não traz arquivo de licença.** Declara `MIT AND ISC`, e o repositório `mui/mui-x` não tem
  `LICENSE` na raiz nem na pasta dele; no inventário a conferência aparece como "sem arquivo". O texto usado nos avisos é o
  `LICENSE` do pacote `x-charts`, do mesmo titular e da mesma tag (`v9.19.0`), buscado pelo mecanismo de textos de upstream
  (`docs/compliance/notices/upstream/mui-x-LICENSE`). A parte ISC é o d3, que o pacote só reexporta e que entra no
  inventário com o texto próprio. É um julgamento de quem instalou, não uma declaração do titular: fica registrado aqui
  para quem revisar a auditoria.
- **`d3-geo` declara ISC e o arquivo de licença traz também um aviso MIT** (um trecho de outro autor). No inventário a
  conferência aparece como "diverge". As duas são permissivas e o arquivo inteiro vai nos avisos.

### Bundle

A primeira medida, com os gráficos importados direto pela tela, pôs a biblioteca inteira no pacote inicial: ele foi de
1.044 kB para 1.578 kB (de 297 kB para 462 kB com gzip) e ainda absorveu três pedaços que eram carregados à parte
(`configure-project`, `engineering-request` e `settings`). O código da tela Conhecimento já ficava no pacote inicial, e a
biblioteca foi junto.

Por isso a área Busca virou um pedaço carregado sob demanda (`knowledge-workspace.tsx`): ele só é lido quando a pessoa abre
a área, com um aviso de carregamento no lugar. Com isso o pacote inicial ficou em 999 kB (284 kB com gzip), menor que antes, porque o
código da própria área saiu dele.

### O que a instalação mostrou

- **O anúncio para leitor de tela não vem traduzido.** O `ptBR` da biblioteca traduz a barra de ferramentas e deixa de fora
  os textos de acessibilidade. O que a navegação por teclado anuncia sai dos rótulos e formatadores de cada gráfico, que já
  são em português; o único texto fixo usado, "sem valor", é passado pela tela.
- **A categoria só é anunciada se o eixo tiver formatador.** Sem ele, a barra focada anuncia a série e o valor sem dizer de
  qual resultado. Os eixos de categoria da tela têm formatador por isso.
- **Eixo com título precisa de altura explícita, e eixo de valor longo, de largura.** Com o tamanho padrão, o título ocupa o
  espaço e os números das marcas somem, ou o rótulo é cortado ("2.000…"), sem aviso.
- **O nome das classes CSS não é o que a documentação antiga mostra.** Na 9.19 o segmento da barra é
  `MuiBarChart-element`. O estilo da tela usa a constante que a biblioteca exporta (`barClasses.element`), não o texto da
  classe: escrito à mão, o seletor não casava e o fio entre os segmentos não aparecia. Só o aplicativo real mostrou.
- **O funil e os resultados por canal ficaram em HTML e CSS.** O funil já era assim na proposta. Os resultados por canal são
  até cinco contagens inteiras: viraram uma tabela com a barra desenhada em cada linha, que é o gráfico e a alternativa em
  tabela ao mesmo tempo. A biblioteca desenha a composição da nota (barras empilhadas), a curva de notas e as duas séries
  por dia (linhas).
- **As cores são da tela, não da biblioteca.** Seis matizes e um cinza, conferidos contra a superfície escura (faixa de
  luminosidade, separação para daltonismo entre vizinhas e contraste de 3:1) e fixos por canal: o canal lexical tem a mesma
  cor em todo gráfico da inspeção. O verde-água ficou de fora por ser a cor da marca e do foco. Um teste confere o
  contraste contra o token da superfície.
- **No jsdom a biblioteca não desenha.** Os testes de componente conferem o rótulo da figura, a tabela e o axe; o desenho,
  o teclado e a dica foram vistos no navegador e no aplicativo.

## Consequências

- Uma dependência de execução nova na interface, com as transitivas da MUI.
- A versão acompanha a do `@mui/material`: sobe junto, na mesma atualização.
- Recursos das versões pagas ficam proibidos por revisão: o pacote comunitário é o único instalado.
- Tela que passar a usar gráficos carrega a parte que desenha sob demanda, como a área Busca. Importada direto, a biblioteca
  volta para o pacote inicial.
