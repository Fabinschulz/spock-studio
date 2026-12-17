# Auditoria de acessibilidade

Feita em 2026-11-29 no aplicativo desktop real (Tauri + WebView2), dirigido por CDP com um projeto sintético aberto, sem
modelo e sem chave. Referência: WCAG 2.2 AA. **Isto não é uma validação com leitor de tela.** Mede o que dá para medir sem
um: a árvore de acessibilidade, o foco, o contraste, o zoom e as preferências do sistema. O que um leitor de tela real
anuncia fica para o dono, pelo [roteiro](ROTEIRO-LEITOR-DE-TELA.md).

Os scripts estão em [scripts/a11y-cdp](../../scripts/a11y-cdp/README.md) e podem ser rodados de novo.

## Cobertura

26 rotas: Início; Engenharia (visão geral, padrões do projeto, conhecimento, arquitetura, catálogo, configurar, pedidos,
agentes, segurança, revisão de código, da ideia ao projeto, infraestrutura); Gestão (acompanhamento, portfólio, assistente,
relatório); Atividade (execuções, linha do tempo, auditoria); Conexões (serviços, nuvem, modelos de IA); Configurações
(modelos de IA, diagnóstico, sobre). Mais os painéis Terminal e Saída, a paleta de comandos e os atalhos. A lista exata
das rotas está em [routes.mjs](../../scripts/a11y-cdp/routes.mjs).

## O que passou

| Critério | Resultado |
| --- | --- |
| Regras do axe-core (WCAG 2.0/2.1/2.2 A e AA, boas práticas), no navegador real, com contraste calculado | Nenhuma violação nas 26 telas, exceto a regra `region` (ver A11Y-12) |
| Contraste de texto AA (1.4.3) | Nenhuma violação nas 7 telas medidas no navegador; os pares de cor dos tokens têm teste próprio (`tokens.contrast.test.ts`). O contraste reforçado AAA (7:1) não é exigido e falha em textos secundários |
| Idioma, título, `h1` | `lang="pt-BR"`; exatamente um `h1` por tela e nenhum salto de nível (1.3.1, 2.4.6) |
| Landmarks | `banner`, `main`, `contentinfo`, navegação principal e navegação da área com nomes distintos (2.4.1, 1.3.1) |
| Nome acessível | Nenhum botão, link, campo ou ícone sem nome na árvore de acessibilidade (4.1.2); nenhum `tabindex` positivo; nenhuma imagem sem `alt` |
| Rótulo de campo | Todo campo tem rótulo associado (1.3.1, 3.3.2) |
| Foco visível (2.4.7, 2.4.11) | Medido por diferença de pixels entre a captura focada e a desfocada (≥ 3:1) em 141 paradas de Tab distintas de 25 telas: antes das correções, mais de 50 controles sem sinal; depois, nenhum, e nenhum ficou fora da janela |
| Ordem de foco | Segue a ordem visual: pular para o conteúdo, marca, áreas, projeto, busca, Atividade, conteúdo (2.4.3) |
| Diálogos e menus | Paleta de comandos e atalhos: `role=dialog`, `aria-modal`, nome, foco entra, Tab não escapa, Esc fecha e devolve o foco ao gatilho. Seletor de projeto, listas do MUI e `Registrar uma decisão` também devolvem o foco |
| Regiões vivas | Barra de status (`role=status`) e, em Configurar, `Analisando o projeto…` seguido do resultado, ambos em região viva (4.1.3) |
| Movimento | `_reset.scss` zera animações e transições com `prefers-reduced-motion`; nenhuma animação rodando nas 7 telas amostradas, com ou sem a preferência |
| Zoom 200% (janela de 1280 px, 640 px de largura útil) | Sem estouro horizontal em nenhuma das 26 telas (1.4.4, 1.4.10) |
| Alto contraste (`forced-colors`) | Telas legíveis e navegáveis; ver A11Y-05 |

## Cobertura por teste da Home (2026-12-17)

As telas que dependem de dados, que a medição no aplicativo não alcançou, ganharam teste automático em
`desktop/ui/src/features/home/home-page.a11y.test.tsx` (axe-core e teclado, em jsdom, com os dados fingidos de
`test-support/home-harness.tsx`). Rodam a cada `vitest`, então uma regressão aparece antes do PR.

| Situação | O que o teste prova |
| --- | --- |
| Home vazia (o convite) | Sem violação do axe; a ordem de Tab começa em `Abrir projeto` e segue para o campo do pedido |
| Home com projeto aberto | Ordem de Tab inteira e fixa: projeto, `Nova conversa`, `Conversas`, atalhos, campo, `Anexar arquivos`, `Tipo de atividade`, `Modelo conectado` |
| Menu de ações do campo | Sem violação; o foco entra no menu, as setas navegam, Esc fecha e devolve o foco ao gatilho |
| Gaveta de conversas | `role=dialog` com nome, o foco entra, sem violação, Esc fecha e devolve o foco a `Conversas` |
| Popover do estado do projeto | `role=dialog` com nome, `aria-expanded` no gatilho, sem violação, Esc devolve o foco |
| Ciclo acompanhado na Home | Região com nome `Ciclo de {tarefa}`, sem violação, todos os botões com nome, `Fechar` fecha |
| Resultado do preparo (Boot) | Sem violação; cada região viva é anunciada uma só vez; todo controle tem nome |
| Estado sem depender de cor (1.4.1) | O botão do projeto traz o estado em texto no nome; as células da faixa de postura têm `rótulo: valor` |

Achados que esses testes encontraram e que foram corrigidos junto:

| ID | Onde | Problema | Correção |
| --- | --- | --- | --- |
| A11Y-14 | Cartão de resultado do preparo | O cartão inteiro era `aria-live`: qualquer mudança relia o cartão todo, e o cabeçalho era dito duas vezes | `aria-live` só no cabeçalho |
| A11Y-15 | Dica do campo do pedido | O texto fixo ("Enter envia; Shift+Enter quebra a linha.") ficava dentro da região viva e era repetido a cada mudança do motivo | Só o motivo e os anexos ficam na região viva; o texto fixo fica fora |
| A11Y-16 | Detalhes técnicos do ciclo | O botão dizia só `Mostrar`/`Ocultar`, sem dizer o quê | `aria-label` `Mostrar detalhes técnicos` / `Ocultar detalhes técnicos` |
| A11Y-17 | Lista de tarefas do preparo | `1 tarefas` | Singular quando há uma |

Na mesma entrega, `<button>` e `<details>` nativos da Home passaram a usar `Button` e `Disclosure` do kit (o foco visível
e o tamanho de alvo vêm do tema, não de CSS repetido), e os dois popovers do MUI passaram por um só
`AnchoredPopover` em `shared/components/ui`.

O que esses testes **não** medem, por limite do jsdom:

- **Contraste.** O jsdom não calcula estilos de verdade, então a regra `color-contrast` do axe fica desligada (assim como
  `region`). O contraste continua sendo o dos tokens, que têm teste próprio, e o da medição no aplicativo acima.
- **Foco visível desenhado.** O jsdom não resolve `:focus-visible`; por isso a dica de `Enviar` só tem o `title` provado
  em teste. A dica de `Enviar` abrindo pelo teclado não foi conferida em navegador; o anel, sim (próximo item).
- **O que o leitor de tela fala**, e a ordem em que fala, continua sendo do [roteiro](ROTEIRO-LEITOR-DE-TELA.md).

Conferido também num navegador real (Chromium, página temporária com dados fingidos, já apagada): o anel de foco no botão do
projeto, o popover do projeto abrindo com o foco dentro e devolvendo o foco com Esc, e a gaveta de conversas abrindo com o
foco dentro e devolvendo o foco a `Conversas` com Esc (com clique real). Não foi conferido no aplicativo instalado.

## Achados

Gravidade: **alta** impede ou degrada o uso para quem depende do recurso; **média** atrapalha; **baixa** é polimento.

### Corrigidos (um PR cada, com teste)

| ID | Tela e elemento | Critério | Gravidade | Correção | PR |
| --- | --- | --- | --- | --- | --- |
| A11Y-01 | Todas: todo botão, ícone-botão e rádio do MUI (busca do topo, Atividade, Analisar projeto, Copiar, Atualizar…) não mostrava foco. O MUI zera o `outline` e deixa uma ondulação cinza de 1,5:1 | 2.4.7, 2.4.11, 1.4.11 | Alta | `MuiButtonBase` ganha o anel de `:focus-visible` | [#254](https://github.com/Fabinschulz/spock-studio/pull/254) |
| A11Y-02 | Da ideia ao projeto, Infraestrutura, Arquitetura, Modernização: o campo do prompt para o agente (somente leitura) recebia o foco **fora da tela** (topo a 685 px numa área útil de 624 px, rolagem em 0): o Chromium não rola até campo somente leitura. A primeira medição apontou falta de anel de foco, e estava errada: com o campo à vista o MUI já destaca a borda | 2.4.7, 2.4.11 | Alta | `useRevealReadOnlyFocus`: `focusin` + `scrollIntoView` no `AppShell` | [#255](https://github.com/Fabinschulz/spock-studio/pull/255) |
| A11Y-03 | Painel Terminal: o xterm só expunha o campo de entrada; nenhuma linha da saída existia para o leitor | 1.1.1, 4.1.2 | Alta | `screenReaderMode: true` | [#256](https://github.com/Fabinschulz/spock-studio/pull/256) |
| A11Y-04 | Serviços (`Conectar GitHub`, `Conectar Jira Cloud`) e Nuvem (`Adicionar conexão …`): o botão some ao abrir o formulário e o foco cai no `<body>` | 2.4.3 | Média | O formulário foca o primeiro campo; fechar devolve o foco ao botão (`useReturnFocus`) | [#257](https://github.com/Fabinschulz/spock-studio/pull/257) |
| A11Y-05 | Alto contraste: o botão preenchido (Analisar projeto, Próximo, Conectar) virava texto solto | 1.4.11 | Média | Borda `ButtonText` em `forced-colors` | [#259](https://github.com/Fabinschulz/spock-studio/pull/259) |
| A11Y-06 | Barra de status (Terminal, Saída, Atalhos: 22 px de altura) e links de ação dos Primeiros passos (20 px) | 2.5.8 | Baixa | `min-height: 1.5rem` | [#260](https://github.com/Fabinschulz/spock-studio/pull/260) |

### Abertos

| ID | Tela e elemento | Critério | Gravidade | Como corrigir |
| --- | --- | --- | --- | --- |
| A11Y-07 | A 320 px de largura (400% de zoom), o rótulo flutuante dos campos é cortado com reticências: Infraestrutura (`O que o sistema precisa`, `Certificado ACM (ARN)`, `E-mail dos alarmes`, `Bucket de state`), Modelos de IA (`Chave de API (OpenAI)`, os dois tetos de tokens), Revisão de código (`Critérios de aceite (um por linha)`), Início (`O que você deseja fazer?`). O texto some e não há `title` | 1.4.4, 1.4.10 | Média | O rótulo do MUI não quebra linha. Encurtar os rótulos e passar o resto para o `helperText`, ou usar rótulo fixo acima do campo |
| A11Y-08 | A 320 px, o conteúdo de Diagnóstico tem 30 px de rolagem horizontal; Gestão, 10 px; Infraestrutura, 5 px | 1.4.10 | Média | Achar o elemento que não encolhe (`min-width: 0` ou `overflow-wrap`) com `reflow.mjs` |
| A11Y-09 | Pedidos: um `<form>` sem nome acessível, vindo do wrapper de formulário do `@mariliz/ui-kit` | 4.1.2 | Baixa | Passar `aria-label` ao wrapper ou ajustar na ui-kit |
| A11Y-10 | Links com menos de 24 px de altura: trilha de navegação (`Engenharia`, `Gestão`, `Atividade`, `Conexões`…, 21 px), `Padrões do projeto`, `Conexões › Modelos de IA`, `Abrir pedido de engenharia` (16 a 21 px) e os termos (`Term`) de glossário | 2.5.8 | Baixa | Os que estão dentro de uma frase têm a exceção da norma. A trilha de navegação precisa de `min-height` de 24 px ou de espaçamento que cumpra a exceção |
| A11Y-11 | Link de pular para o conteúdo: aparece no foco mas só com borda, sem o anel da interface | 2.4.7 | Baixa | Aceitável porque o próprio botão surge no foco; avaliar com o dono |
| A11Y-12 | Axe `region`: a marca no topo da barra lateral fica fora de qualquer landmark | 1.3.1 (boa prática) | Baixa | Pôr a marca dentro do `nav` principal ou do `banner` |
| A11Y-13 | O separador que redimensiona o painel inferior (`Altura do painel inferior`) tem 6 px de altura quando o painel está aberto | 2.5.8 | Baixa | O separador tem teclado equivalente, mas a norma não o isenta: alargar a área de toque sem mudar o traço visível |

## O que esta auditoria não cobre

- **O que um leitor de tela anuncia.** Árvore de acessibilidade boa não garante anúncio bom: ordem de leitura, verbosidade
  e se a mudança numa região viva é falada dependem do leitor. Tudo isso é do [roteiro](ROTEIRO-LEITOR-DE-TELA.md).
- **Alto contraste real do Windows.** `forced-colors` foi emulado pelo CDP; as cores do sistema do Windows (temas
  Aquático, Deserto, Crepúsculo, Alto contraste preto) mudam o que se vê.
- **Telas que dependem de modelo ou de dados**: resultado de execução, Relatório com dados, respostas do assistente,
  erro de um modelo e progresso longo. As regiões vivas desses fluxos não foram provocadas.
- **A saída real do Terminal.** O shell do painel encerrou com código 1 ao abrir neste computador (aconteceu também sem as
  correções) e não deu para digitar um comando. O painel foi conferido só pela existência da árvore de acessibilidade e da
  região viva do xterm.
- **Zoom do WebView2 de verdade** (Ctrl +). O zoom foi emulado com a largura da janela.
- **Contraste dos textos sobre fundo translúcido ou degradê**: o axe os marca como "incompleto" (não consegue calcular).
  Os tokens têm teste, mas a camada de vidro dos diálogos pede olho humano.
- **Cor como único sinal (1.4.1), objetivo e texto claros (3.x) e o teste de uso com pessoas.**

## Falhas fora do escopo que apareceram

- Dois testes da UI falham no `master` (`idea-page.test.tsx` e `contracts.test.ts`, esperando
  `['consistent', 'backend']`): efeito do PR #252 sobre as fixtures. Não tem relação com acessibilidade.
- Depois de várias aberturas do painel e recarregamentos da página, o Terminal passou a dizer "Já há 4 terminais
  abertos". Não foi investigado se uma sessão de shell fica presa ao recarregar.
