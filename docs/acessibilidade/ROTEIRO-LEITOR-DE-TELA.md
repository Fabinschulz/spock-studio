# Roteiro de conferência com leitor de tela

Para o dono conferir o Spock Studio com o **Narrador do Windows** e/ou o **NVDA**. A [auditoria automática](AUDITORIA.md)
já mediu a estrutura (nomes, landmarks, foco, contraste, zoom); aqui só entra o que exige ouvir. Leva cerca de 40 minutos
por leitor. Nenhum passo usa modelo, chave ou projeto real.

## Preparo

1. Instale o aplicativo ou rode-o do código, e abra um **projeto de teste** (uma pasta qualquer com um `package.json`). Confira
   no cabeçalho que o nome é o do projeto de teste antes de começar.
2. Ligue o leitor, de olhos na tela só para conferir o que ele diz:
   - **Narrador:** `Win + Ctrl + Enter`. A tecla do Narrador é `Caps Lock`. Modo de varredura (setas leem a página): `Caps + Espaço`.
   - **NVDA:** `Ctrl + Alt + N`. Alterna modo de foco e de navegação: `NVDA + Espaço`.
3. Atalhos de navegação por estrutura (em modo de varredura no Narrador, ou de navegação no NVDA): `H` próximo título,
   `D` próximo landmark, `F` próximo campo, `B` próximo botão, `K` próximo link; com `Shift` o leitor volta.
4. Use o teclado para tudo. `Tab` e `Shift + Tab` percorrem os controles; `Esc` fecha diálogos.

## Verificações que valem em toda tela

Repita em cada tela da lista a seguir. Marque falha se algum item não for verdadeiro.

| Código | O que deve acontecer |
| --- | --- |
| G1 | Ao entrar na tela (pelo menu ou por link), o foco vai ao conteúdo e o leitor anuncia o título da tela, não o início da página. Se anunciar só a região ("principal") sem o título, anote: é o que o redesign de Configurar já descreveu como T9 |
| G2 | `H` percorre os títulos em ordem lógica, com um título principal e subtítulos que descrevem as seções |
| G3 | `D` encontra navegação principal, navegação da área, conteúdo principal e rodapé, cada um com um nome que faça sentido |
| G4 | Cada botão, link e campo é anunciado com nome e tipo ("botão", "link", "caixa de edição") e, se houver, estado (selecionado, desativado) |
| G5 | Cada campo é anunciado com o rótulo e, quando existir, a dica ("Como ela aparece para quem for vincular projetos") |
| G6 | Ícone sem texto é anunciado pelo nome da ação, ou fica em silêncio quando é só enfeite. Nada é lido como "gráfico" ou como o nome de um arquivo |
| G7 | O que muda sem navegar (progresso, resultado, erro) é falado sem a pessoa procurar |
| G8 | `Tab` mostra um contorno visível no foco, e a ordem de `Tab` é a ordem em que se lê |

## Passo a passo por tela

### 1. Janela e navegação (Início)

1. Abra o aplicativo. Deve anunciar o nome "Spock Studio" e onde está o foco.
2. `Tab` uma vez: **"Ir para o conteúdo"**. `Enter`: o foco vai ao conteúdo e o leitor lê o título da página.
3. Percorra a navegação principal com `Tab` (Início, Engenharia, Gestão, Atividade, Conexões, Configurações): cada item deve
   dizer o nome e qual é o atual ("página atual" ou "selecionado").
4. Troque de área: o leitor deve anunciar o novo título, sem silêncio.

### 2. Início

1. No campo "O que você deseja fazer?": deve ser anunciado com o rótulo e a dica ("Enter continua; Shift+Enter quebra a linha").
2. `Tab` até "Tipo de atividade": deve ser um grupo com quatro opções de rádio; setas trocam a opção e o leitor diz qual está marcada.
3. Cartões de sugestão e "Primeiros passos": cada um deve ser lido com título e descrição; "0 de 4 concluídos" deve fazer sentido.

### 3. Paleta de comandos (`Ctrl + K`) e atalhos (`Ctrl + /`)

1. `Ctrl + K`: deve anunciar um diálogo "Buscar ou pedir…" e o foco fica no campo de busca.
2. Digite uma palavra: o leitor deve dizer quantos resultados há e ler o resultado selecionado ao usar as setas.
3. `Esc`: fecha o diálogo e o foco volta ao botão da busca. Repita com `Ctrl + /` (atalhos).

### 4. Engenharia: Visão geral, Configurar, Pedidos, Revisão de código

1. Em Configurar, ative **Analisar projeto**. O leitor deve falar "Analisando o projeto…" e depois o resultado ("Começa do
   zero: nenhuma configuração de IA encontrada") sem a pessoa pedir.
2. A trilha de etapas (1 a 5) deve dizer a etapa atual e as pendentes, não só números.
3. Em Pedidos, o campo "Objetivo" deve ser lido como obrigatório.
4. Em Revisão de código, "Critérios de aceite (um por linha)" deve ser lido por inteiro, mesmo que o rótulo seja longo.

### 5. Da ideia ao projeto, Arquitetura, Infraestrutura (modo "pela sessão")

1. O campo com o pedido para o agente é somente leitura: o leitor deve dizer "somente leitura" e ler o texto.
2. O botão **Copiar** deve confirmar a cópia em voz ("Copiado" ou equivalente). Se ficar em silêncio, é falha.
3. Os estágios (1, 2, 3…) de Infraestrutura devem dizer o estado de cada um.

### 6. Gestão: Acompanhamento, Assistente

1. Em Acompanhamento, o seletor "Período" deve dizer o valor atual; abra com `Alt + Seta para baixo`, escolha e confira o anúncio.
2. **Registrar uma decisão**: ao ativar, o foco vai para o painel que abre. `Esc` fecha e o foco volta ao botão.
3. Assistente: o campo de pergunta e os botões de pergunta sugerida devem ter nome completo.

### 7. Atividade: Execuções, Linha do tempo, Auditoria

1. Os filtros (projeto, tipo, estado) devem dizer o rótulo e o valor.
2. A lista vazia deve dizer que está vazia, em vez de silêncio.
3. Os botões da linha do tempo ("Execuções (0)", "Decisões (0)"…) devem dizer se estão expandidos ou recolhidos.

### 8. Conexões: Serviços, Nuvem

1. Ative **Conectar GitHub**. O foco deve ir para "Nome da conexão" e o leitor dizer o nome do formulário ("Nova conexão com
   GitHub"). Antes da correção o foco caía no início da página.
2. Os campos "Token de acesso pessoal" e a dica devem ser lidos; o token não deve ser lido em voz alta (campo de senha).
3. **Cancelar**: o foco volta ao botão **Conectar GitHub**. Repita em Nuvem com **Adicionar conexão Amazon Web Services**.

### 9. Configurações: Modelos de IA, Diagnóstico, Sobre

1. Em Modelos de IA, "Chave de API" é campo de senha: o leitor não deve ler o valor digitado.
2. Em Diagnóstico, **Verificar de novo** e **Copiar informações** devem confirmar o resultado em voz.
3. Em Sobre, a lista de avisos de terceiros deve ser lida como lista, com a quantidade.

### 10. Terminal

1. Abra o painel **Terminal** (botão na barra inferior). O foco deve ir ao terminal e o leitor dizer "Terminal".
2. Digite `echo ola` e `Enter`: o leitor deve **falar a saída** ("ola"). Esta é a verificação que a auditoria automática não
   conseguiu fazer.
3. Rode algo com bastante saída (`dir` numa pasta grande): o leitor não deve travar nem repetir tudo sem parar. Se ficar
   insuportável, anote: `screenReaderMode` é ligado sempre no xterm.
4. `Esc` não deve prender o foco no terminal; `Tab` sai dele para o próximo controle.

### 11. Zoom e alto contraste (sem leitor)

1. Zoom: `Ctrl + +` no aplicativo até 200% e depois 400%. Nada deve ficar cortado nem exigir rolar para os lados. Casos
   conhecidos em aberto: rótulos longos de campo (Infraestrutura, Modelos de IA) e Diagnóstico a 400%.
2. Alto contraste: `Alt esquerdo + Shift esquerdo + Print Screen`. Todo botão deve ter borda visível, em particular **Analisar
   projeto**, **Próximo** e **Conectar**; o foco deve continuar visível; nenhum texto pode sumir.
3. Em **Configurações › Acessibilidade › Efeitos visuais**, desligue "Efeitos de animação": nada deve piscar ou girar sem parar.

## Resultado

Preencha uma linha por tela e por leitor. "Falhou" pede a observação: o que foi dito (ou não), em que passo e a versão do
leitor. Com isso, abra um achado novo na [auditoria](AUDITORIA.md).

| Tela | Leitor | Passou / Falhou | Observação |
| --- | --- | --- | --- |
| 1. Janela e navegação | Narrador | | |
| 1. Janela e navegação | NVDA | | |
| 2. Início | Narrador | | |
| 2. Início | NVDA | | |
| 3. Paleta de comandos e atalhos | Narrador | | |
| 3. Paleta de comandos e atalhos | NVDA | | |
| 4. Engenharia (Configurar, Pedidos, Revisão) | Narrador | | |
| 4. Engenharia (Configurar, Pedidos, Revisão) | NVDA | | |
| 5. Da ideia, Arquitetura, Infraestrutura | Narrador | | |
| 5. Da ideia, Arquitetura, Infraestrutura | NVDA | | |
| 6. Gestão | Narrador | | |
| 6. Gestão | NVDA | | |
| 7. Atividade | Narrador | | |
| 7. Atividade | NVDA | | |
| 8. Conexões (Serviços, Nuvem) | Narrador | | |
| 8. Conexões (Serviços, Nuvem) | NVDA | | |
| 9. Configurações | Narrador | | |
| 9. Configurações | NVDA | | |
| 10. Terminal | Narrador | | |
| 10. Terminal | NVDA | | |
| 11. Zoom e alto contraste | (sem leitor) | | |

Data da conferência: ____ / ____ / ______  Versão do Spock Studio: ________  Versão do Narrador/NVDA: ________
