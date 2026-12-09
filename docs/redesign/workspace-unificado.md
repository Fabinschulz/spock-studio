# Spock Studio — Workspace unificado

> **Estado:** oito incrementos entregues no aplicativo real. O primeiro trouxe o shell, a navegação, o Início, a entrada de pedidos, o painel de atividade, a busca com comandos e os primeiros passos; o segundo, a pergunta sobre o código como quarto caminho da entrada e o aviso do que cada caminho precisa; o terceiro, a aba do projeto no painel de atividade; o quarto, a largura ajustável desse painel; o quinto, os títulos das telas iguais aos nomes do menu; o sexto, o `Checkbox` da biblioteca no lugar do componente local e o resumo da jornada Configurar que não cobre mais o conteúdo; o sétimo, os filtros de Execuções numa linha; o oitavo, tarefas, execuções recentes e ferramentas de IA na busca. As 24 telas que já existiam continuam abrindo, agora dentro do novo shell. O que falta e as decisões pendentes estão na seção 10, e a avaliação pelos critérios do pedido, na seção 11.
>
> O tema, os tokens e a linguagem visual vêm do redesign Workbench anterior e não mudaram; a fonte de verdade deles é o código (`desktop/ui/src/shared/styles/_tokens.scss`). Os produtos de referência estudados não são nomeados aqui; deles saíram princípios, não telas.

## 1. Diagnóstico da interface anterior

Método: leitura do código (`desktop/ui/src`), execução do aplicativo real (Tauri + motor) e capturas de cada tela em 1440×900.

| # | Achado | Evidência |
| --- | --- | --- |
| 1 | O Início era uma lista fixa de cinco cartões, igual para quem nunca abriu um projeto e para quem trabalha nele todo dia. | `journeys.ts` era uma constante; a tela não lia o estado. |
| 2 | Não havia onde escrever o que se quer fazer. Para pedir algo era preciso saber que existe "Pedidos" (Engenharia) ou "Assistente" (Gestão). | Nenhum campo de texto no Início nem na busca; a busca só achava nome de tela e de projeto. |
| 3 | O menu mudava inteiro conforme um seletor no topo (Engenharia ou Gestão), e as telas comuns herdavam o último ambiente. | Em Execuções o topo marcava "Gestão" enquanto a trilha dizia "Plataforma". |
| 4 | A atividade só existia em telas próprias. Duas validações que falharam não apareciam em lugar nenhum fora de Execuções. | Nenhum resumo no Início; o único sinal era um número no item do menu. |
| 5 | Configurações era um link de 12 px na barra de status. | `StatusBar.tsx`. |
| 6 | O projeto aparecia três vezes no Início (topo, bloco "Projeto", "Projetos recentes"). | `home-page.tsx`. |
| 7 | "Harness" no menu, sem dizer para que serve. Os demais nomes já eram claros. | `navigation.tsx`. |
| 8 | Não havia orientação de primeiro uso: quatro coisas a configurar (projeto, padrões, modelo, ferramentas) em três lugares diferentes, sem ordem nem progresso. | — |

O que já estava bom e foi mantido: tokens e tema escuro, a paleta de comandos (Ctrl K), o painel inferior (terminal e saída), a barra de status, a trilha, as abas de página, os estados vazios com orientação e a cobertura de acessibilidade nos testes.

## 2. As quatro regiões

```
┌──────┬───────────────┬───────────────────────────────────┬──────────────┐
│  A   │  A (painel    │ topo: projeto · buscar ou pedir   │      C       │
│barra │   da área)    ├───────────────────────────────────┤  atividade   │
│ de   │               │  B  área de trabalho              │ tarefas|feed │
│áreas │               ├───────────────────────────────────┤              │
│      │               │ painel inferior (terminal, saída) │              │
├──────┴───────────────┴───────────────────────────────────┴──────────────┤
│ barra de status: motor · terminal · saída · atalhos · versão            │
└─────────────────────────────────────────────────────────────────────────┘
```

### A — Navegação: barra de áreas e painel da área

O seletor de ambiente do topo e o menu que mudava com ele viraram uma coisa só. A barra mostra as áreas, sempre as mesmas, só com **ícone** à vista (o nome continua acessível e aparece como dica); o painel ao lado lista as telas da área aberta.

| Área | Telas (abas entre parênteses) |
| --- | --- |
| Início | a própria tela, sem painel |
| Trabalho | Resumo do projeto · Regras e assistentes (Estado e revisões, Configurar, Biblioteca, Banco) · Pedidos · Conhecimento · Segurança · Revisão de código · Infraestrutura. Fora do menu: Arquitetura, Da ideia ao projeto |
| Conexões | Visão geral · Serviços · Nuvem · Modelos de IA · Agentes de IA |
| Revisar | Para revisar · Execuções. Fora do menu: a execução aberta |
| Mais | Portfólio · Andamento · Assistente · Relatório · Uso de modelos · Histórico do projeto (Linha do tempo, Auditoria) |
| Configurações | Diagnóstico · Sobre (Modelos de IA ficam só em Conexões; `/configuracoes/ia` redireciona) |

- A área atual vem da rota (`areaOf`), não de uma preferência guardada: não existe mais "ambiente lembrado".
- O painel recolhe e expande (botão no pé da barra, Ctrl B), e a escolha vale para a próxima abertura.
- Abaixo de 864 px o painel começa recolhido e, aberto, fica por cima do conteúdo; Esc ou trocar de tela o fecha. A barra de áreas é só ícones em qualquer largura.
- Trabalho, Conexões e Revisar ficam a um clique; Gestão e o histórico longo do projeto ficam em Mais. Sem projeto aberto, Mais abre no Portfólio.
- **Conexões abre na Visão geral** (`features/connections-hub`): serviços, nuvem e modelos de IA num só catálogo, com busca, filtros por estado e por tipo (cada chip conta o que a escolha deixaria), grupos por urgência (precisam de atenção, conectadas, disponíveis) e um painel de detalhe ao lado, que vira bloco acima da lista quando a largura não comporta. O estado de cada conexão vem das três leituras que já existiam; uma conexão que responde mas não é conferida há sete dias aparece como "Conferir de novo", sem estar com erro. "Conferir agora" e "Conferir todas" só leem do provedor. Uma falha traz o que houve e o que fazer, com o código e a mensagem do motor recolhidos, e um relatório copiável que não inclui credencial nem caminho de projeto. Credencial, vínculo com projeto e remoção continuam nas telas de cada tipo; nenhum método novo no motor. Modelos de IA não se repetem em Configurações.

### B — Área de trabalho

Nada mudou dentro das telas, além do Início (seção 3) e do nome de uma delas (seção 5). Cada tela continua com trilha, título, abas quando há, e os seus controles.

### C — Painel de atividade

Aberto pelo botão "Atividade" do topo ou por Ctrl + ponto; começa fechado e lembra a escolha.

- **Tarefas**: o que espera aprovação ou intervenção primeiro, depois o que está andando. Uma execução interrompida por queda não conta como tarefa.
- **Feed**: as últimas execuções de todos os projetos, sem repetir as tarefas.
- **Projeto**: os doze acontecimentos mais recentes do projeto aberto, vindos da linha do tempo: execuções, decisões, riscos, sincronizações e mudanças de perfil. Sem projeto aberto, a aba diz para abrir um. A linha do tempo só é lida quando a aba é pedida, e a lista completa, com filtros, continua em Histórico.
- Cada linha abre o detalhe da execução na própria tela, e o detalhe só lê. A lista completa, com filtros, continua em Execuções.
- O aviso de quantas execuções esperam aprovação ou estão andando aparece na área Atividade da barra, no botão do topo e no item Execuções, com a frase inteira no nome acessível.
- A largura se ajusta pela divisória da borda esquerda, arrastando ou pelo teclado (setas, Home e End), entre 288 px e a metade da janela, e vale para a próxima abertura. É a mesma divisória (`Splitter`) do painel inferior.
- Abaixo de 1088 px o painel fica por cima do conteúdo, encostado à direita.

Os dados vêm de `run.list` e de `timeline.read`, que já existiam; nenhum contrato novo. A aba do projeto é um encaixe (`projectFeed`) que o shell entrega ao painel: a fatia de execuções não depende da fatia da linha do tempo.

### D — Entrada de pedidos

Existe em dois lugares com as mesmas regras (`features/ask`):

- No **Início**, um campo de texto com quatro tipos de atividade: Pedido de engenharia, Pergunta sobre o código, Pergunta sobre o andamento e Nova ideia.
- Em **qualquer tela**, a busca do topo (Ctrl K): uma frase com três ou mais palavras passa a oferecer os mesmos quatro caminhos, com o mais provável já marcado.

A entrada **só encaminha**. O texto segue no estado da navegação até a tela que trata aquele tipo de pedido, que abre com ele preenchido; nada é iniciado sem o clique nessa tela, e as opções dela (análise de impacto, uso do modelo, aprovação) continuam lá. O texto não entra na URL nem fica guardado.

| Tipo de atividade | Tela que trata | O que ela faz |
| --- | --- | --- |
| Pedido de engenharia | Pedidos | Analisa o pedido no projeto e mostra o impacto antes de mexer em arquivo |
| Pergunta sobre o código | Agentes de IA | Uma ferramenta de IA instalada no computador lê o projeto e responde, só para leitura |
| Pergunta sobre o andamento | Assistente | Responde sobre prazos, riscos e previsão, separando fato de interpretação |
| Nova ideia | Da ideia ao projeto | Monta especificação, arquitetura e backlog, uma etapa por vez |

O tipo sugerido vem de regras simples e explicáveis (`suggestAskKind`): "ideia" ou "novo projeto" sugerem Da ideia ao projeto; o vocabulário de gestão ("risco", "prazo", "andamento", "entrega") sugere o Assistente; uma pergunta sem esse vocabulário, ou um "explique" e um "como funciona", é sobre o código; o resto é pedido de engenharia. Nenhum modelo de IA decide: o aplicativo funciona sem chave configurada, e a pessoa vê a sugestão e pode trocá-la. Depois que ela escolhe um tipo, a escolha dela fica.

Como às vezes quem escreve procurava um lugar, a entrada também mostra até três telas relacionadas ao texto (`suggestCommands`): "configure as integrações" oferece Serviços.

A entrada do Início avisa quando o caminho escolhido depende de algo que falta (`askNotice`), e só então: a pergunta sobre o andamento sem modelo de IA conectado mostra o aviso com o link para Conexões › Modelos de IA; a pergunta sobre o código sem ferramenta de IA instalada diz que nenhuma foi encontrada. O pedido de engenharia e a nova ideia não avisam nada, porque funcionam sem os dois. O aviso sai do que o motor responde (`model.status`, `aitool.list`); sem resposta, não aparece.

Seletores de modelo e de agente dentro da entrada foram avaliados e ficaram de fora: o contrato de início de pedido não recebe modelo por pedido (o modelo por finalidade se define em Conexões), e a escolha da ferramenta de IA continua na tela de agentes, que mostra quais estão instaladas.

### Anexar arquivo ou informação extra: avaliado, não feito

O pedido original sugere que a entrada aceite "arquivos ou informações adicionais" (§4.4). A avaliação olhou o que cada destino recebe.

| Destino | O que recebe | Aceita arquivo? |
| --- | --- | --- |
| Pedido de engenharia (`workflow.start`) | `projectId` e `input` com `goal`, `impact`, `requiresApproval` e `useModel`; o esquema é estrito e espelha `contracts/schemas/ai/workflow.start.params.schema.json` | Não |
| Pergunta sobre o código (`agent.run`) | `projectId`, a ferramenta e o texto (até 8.000 caracteres) | Não: a ferramenta de IA lê o projeto sozinha |
| Pergunta sobre o andamento (`management.ask` e `management.portfolioask`) | a pergunta e o projeto, ou a lista de projetos | Não |
| Nova ideia (`idea.draft`) | o projeto, a etapa e o que já foi aprovado nas etapas anteriores; a ideia tem até 4.000 caracteres | Não |

**Decisão: não anexar.** Três razões:

1. Nenhum destino tem onde receber um arquivo. Anexar seria um botão sem efeito, ou um contrato novo no motor.
2. O motor decide o que vai ao modelo: monta o contexto a partir do índice do projeto, com a lista do que entra e do que fica de fora que a pessoa vê em Conhecimento, e `context.review` mostra exatamente o que sairia. Um anexo livre passaria por fora desse controle: a prévia e o aviso "sem marcar, nada sai do seu computador" teriam de passar a cobrir o anexo, e isso é mudança de contrato e de segurança no motor.
3. A necessidade já tem caminho: a informação adicional é o próprio texto do pedido, que segue preenchido para a tela de destino; e os arquivos do projeto já entram pelo índice, com a lista do que entra e do que fica de fora em Conhecimento.

**O que faria valer a pena:** escolher, para um pedido, quais arquivos do projeto priorizar, só entre os que o índice já autoriza (a lista de `engineering.knowledge`), com um campo novo no contrato do motor e a prévia de contexto mostrando a escolha. É trabalho de motor e de segurança, não de interface; está no `ROADMAP.md` para a decisão do dono.

## 3. Início

De cima para baixo:

1. **Pergunta** ("Olá! O que você deseja realizar hoje?") e a garantia de que nada muda sem aprovação.
2. **Próximo passo**, acima da entrada, enquanto o guia estiver à vista: um cartão com o primeiro passo que o motor não confirmou, um botão só e, quando for o caso, a marca "opcional". A lista completa só abre com "Ver todos os primeiros passos". Ocultar some o cartão.
3. **Entrada de pedidos**.
4. **O que você quer realizar**: quatro cartões em destaque, um para cada tipo de atividade. Clicar preenche a entrada com um pedido de exemplo e marca o tipo, leva o foco para ela com o cursor no fim, e para aí: nada é enviado, e a pessoa edita e decide. A ideia termina em espaço, para continuar a frase.
5. **Preparar o Spock Studio**: atalhos curtos Preparar minha IA, Conectar ferramentas e Ver o que revisar.
6. **Sugestões** conforme o estado: sem projeto, "Conectar meu primeiro projeto" (ou "Abrir um projeto", se já houve algum) e "Consultar meus projetos"; com projeto, "Analisar o projeto", "Configurar meu ambiente", "Acompanhar minhas entregas", "Da ideia ao projeto" e "Consultar meus projetos".
7. **Primeiros passos** (lista completa), só sob pedido ou quando o guia foi pedido pelo Ajuda: abrir um projeto, preparar o projeto para a IA, conectar um modelo de IA (opcional), conectar ferramentas (opcional). Cada passo só aparece como feito quando o motor confirma. Pode ser ocultado e trazido de volta.
8. **Atividade recente**: até três tarefas e três execuções, só quando há o que mostrar.
9. **Projetos recentes**.

**A abertura.** A janela do aplicativo abre com o fundo do tema escuro (`backgroundColor` em `tauri.conf.json`, igual ao `--color-background`) e o HTML traz uma tela de abertura com a marca, que o React substitui na primeira renderização. Assim não há flash branco nem janela vazia enquanto o pacote carrega. Uma alternativa avaliada e descartada foi criar a janela escondida e só mostrá-la depois de pronta: se o pacote falhasse ao carregar, a janela nunca apareceria, e a pessoa ficaria sem nenhum sinal. Um teste (`window-background.test.ts`) mantém as três cores iguais.

Não há indicadores nem painel de métricas no Início.

## 4. Busca e comandos

A paleta (Ctrl K) agora agrupa o que oferece:

- **Ações**: abrir pasta de projeto, mostrar a atividade, abrir o terminal, recolher o menu, ver os atalhos.
- **Telas**: todas, de todas as áreas, com uma frase dizendo para que servem. Acham-se pelo nome apresentado e pelo técnico ("harness" acha Padrões do projeto; "integrações" acha Serviços).
- **Projetos**: os recentes, pelo nome ou pelo caminho.
- **Atividade**: até cinco tarefas (o que espera aprovação ou intervenção, ou está andando) e as cinco execuções mais recentes, com o estado como dica. Escolher uma abre a execução pelo endereço dela, sem texto na URL. A lista vem de `run.list`, lido só quando a paleta abre; sem resposta do motor, o grupo não aparece e o resto da paleta segue igual. Execuções mais antigas se acham em Execuções, com filtros.
- **Agentes**: as ferramentas de IA instaladas neste computador (`aitool.list`, lido junto com a lista de execuções quando a paleta abre), com a versão como dica. Cada uma leva a Agentes de IA, onde a pessoa a escolhe; quem procura pelo nome ou pelo executável ("claude") a acha. As que não estão instaladas ficam de fora. Sem resposta do motor, o grupo não aparece.
- **Pedir ao Spock Studio**: os quatro caminhos, quando o texto é uma frase.

Quem escreve o nome de algo recebe esse algo primeiro; quem escreve uma frase recebe os caminhos de pedido primeiro e as telas relacionadas depois.

### Documentos e agentes: o que foi avaliado

O pedido original lista documentos e agentes entre o que a busca deve achar. A avaliação olhou de onde o aplicativo já lê cada lista e para onde cada linha levaria.

| O quê | Fonte que existe | Decisão |
| --- | --- | --- |
| Ferramentas de IA (Claude Code e outras) | `aitool.list`, a mesma lista da tela de agentes e do Início | **Entra.** Barata, e a linha leva a uma tela que existe. |
| Assistentes do Harness (os agentes do catálogo) | `engineering.catalog`, com uma ficha por componente | **Não entra linha a linha.** O Catálogo não abre uma entrada: todas as linhas cairiam na mesma lista. A tela passa a ser achada por "assistentes" e "capacidades". |
| Arquivos do projeto indexados | `engineering.knowledge`, só caminho e tamanho | **Não entra.** Não existe visualizador de documento, a lista pode ter milhares de caminhos, e lê-la a cada Ctrl K seria pesado e sem destino. Conhecimento, Da ideia ao projeto e a pasta de decisões ficam acháveis por "documentos". |
| Comandos que iniciam trabalho ("Executar análise") | — | **Não existem**, de propósito: seguem o princípio da entrada de pedidos, que só encaminha para a tela onde a pessoa decide e aprova. |

Se um dia houver um visualizador de documento ou um catálogo que abra uma entrada, as duas linhas que ficaram de fora passam a ter destino e podem entrar.

Não há identidade de usuário no aplicativo, então não há comando escondido por permissão. O contexto que existe é o projeto: um pedido sem projeto aberto pede a pasta antes de seguir.

## 5. Nomes: o apresentado, o técnico e a descrição

Cada item de `navigation.tsx` separa três coisas: `label` (o que a pessoa lê), `technical` (o nome técnico, que só a busca usa) e `description` (o que se faz ali, mostrado na busca). O glossário (`Term`, `glossary.ts`) continua explicando os termos técnicos onde eles aparecem no texto.

| Apresentado | Técnico | Onde o técnico continua visível |
| --- | --- | --- |
| Padrões do projeto | Harness | descrição da tela, seções internas, glossário |
| Conhecimento | RAG, índice | glossário |
| Infraestrutura | IaC | textos da tela |
| Serviços | Integrações | descrição da tela e busca |
| Nuvem | Conexões cloud | descrição da tela e busca |
| Modelos de IA | Minha IA, provedores | só em Conexões › Modelos de IA; a busca ainda a acha por "Minha IA"; `/configuracoes/ia` redireciona |
| Catálogo | Catálogo do Harness | descrição da tela |

O título de cada tela é o nome que o menu dá a ela. A tela dos modelos de IA abre só por Conexões (Configurações aponta para lá). Quando uma tela manda a pessoa a outra, o link diz o caminho que a trilha mostra (por exemplo "Conexões › Serviços"), em vez de um nome que não aparece em lugar nenhum do menu.

Ficam como estão, de propósito: os textos que vêm do motor (como "Validação do Harness" na linha do tempo), que mudariam o motor, e os textos que explicam onde guardar a chave, que agora dizem "Conexões › Modelos de IA".

Nenhum nome interno, contrato ou método do motor mudou.

### Resumo da jornada Configurar

O resumo ao lado da jornada decidia se começava aberto pela largura da janela (1180 px ou mais), enquanto o layout decide se ele cabe ao lado pela largura da área de conteúdo (62rem). Com o menu da área e o painel de atividade ocupando espaço, ele nascia aberto por cima da página e cobria o botão "Analisar projeto". Agora os dois olham a área de conteúdo: aberto ao lado quando cabe, fechado quando cobriria o conteúdo, e de novo aberto quando o espaço volta. A escolha da pessoa vale enquanto o espaço não muda de faixa.

### Filtros de Execuções

Os três filtros (projeto, tipo e estado) ocupavam três linhas inteiras numa seção só deles, e a lista começava na metade da tela. A causa estava no `SelectField` da biblioteca, que se esticava sempre e ignorava o tamanho pequeno; corrigido na 0.9.0. Agora os filtros ficam numa linha, logo acima da lista que filtram, dentro da seção Histórico: a 1440 px, a primeira execução aparece em y = 279 em vez de por volta de y = 493.

### Investigar uma falha

O caminho da falha até a correção ficava espalhado entre Execuções, Auditoria e Diagnóstico, e cada uma dizia só a mensagem crua. Agora, sem método novo no motor:

- **Execuções**: uma busca de texto (tipo, estado, motivo, sem acento) sobre as execuções já carregadas, com o aviso de que as mais antigas só entram depois de "Carregar mais". Os filtros de tipo e de estado continuam perguntando ao motor.
- **Detalhe de uma execução com falha**: o passo que falhou vem primeiro, depois o motivo, o link "Tentar de novo em" para a tela que começa aquele tipo de execução e o botão "Copiar relatório". O diário nunca guarda o texto do pedido, então "tentar de novo" leva à tela e quem decide executar é a pessoa; o relatório não traz nome nem caminho do projeto, pedido ou credencial.
- **Auditoria**: "Copiar as N entradas" leva a trilha mostrada, em texto, para quem audita.
- **Diagnóstico**: o registro recente se filtra por origem (motor ou aplicativo) e por uma palavra, com a contagem de cada origem.

### Saúde das conexões na barra de status

Quando uma ou mais conexões estão em "Precisam de atenção" na Visão geral de Conexões, a barra de status mostra "N conexões precisam de atenção", em tom de aviso e com ícone, e o item leva a essa tela. Sem nenhuma, ou enquanto não se sabe (fora do aplicativo, motor que ainda não está pronto, leitura que falhou), o item não aparece: a barra não repete "tudo bem". A conta é a da própria Visão geral (`buildEntries` e `bucketOf`), exposta pelo hook `useConnectionsAttention` de `features/connections-hub`; uma fonte que o motor não respondeu não entra nela. A leitura acontece uma vez quando o motor fica pronto e de novo quando a janela volta ao foco, no máximo a cada 5 minutos, sem consulta em intervalo fixo e sem método novo no motor.

## 6. Simples e avançado

Não há dois modos. O que existe é ordem: o caminho simples vem primeiro (pergunta, sugestões, primeiros passos) e as ferramentas de quem conhece o produto continuam a um atalho de distância (Ctrl K para qualquer tela, Ctrl J e Ctrl ` para o terminal, Ctrl B, Ctrl + ponto, o painel da área com todas as telas). Um seletor de "modo simples" foi avaliado e descartado nesta rodada: esconderia telas sem que nenhuma permissão o justificasse.

## 7. Componentes

A biblioteca `@mariliz/ui-kit` passou de 0.6.0 para **0.7.0**, depois para **0.8.0** e **0.9.0**. A 0.7.0 recebeu o que o Spock Studio mantinha por conta própria e usava em dezenas de telas:

| Componente | Uso |
| --- | --- |
| `Tooltip` | dica que descreve sem renomear |
| `Radio` | tipo de atividade, e os grupos de opção que já existiam |
| `StatusChip` | estado de execuções e de componentes, em 45 arquivos |
| `CountBadge` | avisos de contagem na barra, no topo e no painel |
| `TabBar` | abas do painel de atividade; ganhou `aria-label` e ficou legível no tema escuro |
| `LoadingBar` | progresso dos primeiros passos |
| `Checkbox` (0.8.0) | rótulo com ícone, nome e etiquetas e `labelProps`; a lista de ambientes de IA da jornada Configurar passou a usá-lo |
| `SelectField` (0.9.0) | `fullWidth={false}` e `size="small"` passaram a valer; os filtros de Execuções cabem numa linha e o período do Relatório tem a largura do que mostra |

Os átomos locais equivalentes foram removidos; as telas continuam importando de `@/shared/components`, que os repassa. Um teste (`ui-kit-atoms.test.tsx`) guarda o comportamento de que o aplicativo depende. Os tons de atenção e de informação do tema passaram a vir dos mesmos tokens das demais cores.

O `CheckboxOption` local saiu na 0.8.0: era o par do `Radio` com rótulo rico, e o `Checkbox` da biblioteca passou a aceitar o mesmo rótulo. A lista de ambientes de IA ganhou a aparência das outras caixas de marcar do aplicativo.

Componentes novos que ficaram no aplicativo, por serem dele: `ActivityBar`, `AreaPanel`, `ActivityPanel`, `ActivityList`, `RequestComposer`, `SetupChecklist`, `RecentActivity`.

## 8. Acessibilidade

- Áreas e telas são links com o estado atual anunciado (`aria-current`), marcado também por forma (fundo e filete), não só por cor.
- Toda área tem o nome à vista; quando a barra fica só com ícones, o nome segue como nome acessível e aparece como dica.
- Os painéis que abrem e fecham dizem o estado (`aria-expanded`) e o que controlam. Abrir o painel de atividade leva o foco para ele; fechá-lo devolve o foco ao botão. O painel que reabre sozinho ao iniciar não puxa o foco.
- A entrada de pedidos tem rótulo, descreve o que vai acontecer (`aria-describedby`) e anuncia a troca do tipo sugerido sem interromper.
- A paleta é um `combobox` com `listbox` agrupado; as setas seguem a ordem da tela.
- As animações de entrada dos painéis respeitam a preferência de movimento reduzido (regra global do `_reset.scss`).
- A 480 px de largura (o equivalente a 300% de zoom numa janela de 1440 px) não há rolagem horizontal.

## 9. Validação

Feita no aplicativo real (janela Tauri, motor .NET e um projeto de verdade), dirigida pelo Playwright ligado à janela pelo protocolo de depuração, com o axe-core injetado na página. As jornadas só leem: nenhuma inicia execução, grava arquivo ou muda conexão.

| Verificação | Resultado |
| --- | --- |
| Início: pergunta, entrada de pedidos, sugestões | passou |
| Teclado: ordem do foco (atalho, marca, áreas) e foco visível | passou |
| Frase no Início vira pedido de engenharia com o objetivo preenchido | passou |
| Pergunta no Início sugere o Assistente e oferece telas relacionadas | passou |
| Pergunta sobre o andamento sem modelo conectado mostra o aviso e o link para conectar | passou |
| Pergunta sobre o código segue para os agentes, preenchida, com o aviso de ferramenta ausente | passou |
| Ctrl K: "harness" leva a Padrões do projeto | passou |
| Ctrl K: frase oferece os caminhos e leva a pergunta ao Assistente, preenchida | passou |
| Ctrl K: o grupo Atividade vem depois das ações e antes das telas, lista as execuções reais com o estado, e Enter abre a execução pelo endereço dela, sem texto na URL | passou |
| axe (WCAG 2.2 AA, com contraste) com a paleta aberta a 1440 e a 900 px, sem rolagem horizontal a 900 px, Esc fecha, console sem erros | passou |
| Ctrl K: sem ferramenta de IA instalada, a paleta não mostra grupo Agentes vazio e "claude" não oferece o que não está instalado | passou |
| Ctrl K: "documentos" acha Conhecimento e Da ideia ao projeto e Enter abre Conhecimento; "assistentes" acha Catálogo e Agentes de IA e o clique abre o Catálogo | passou |
| axe com a paleta aberta e filtrada a 1440 e a 900 px, sem rolagem horizontal, Esc fecha, console sem erros | passou |
| Ctrl + ponto: tarefas, feed, acontecimentos do projeto aberto e detalhe de uma execução sem sair da tela | passou |
| Cada área leva à tela dela e lista as telas certas (5 áreas) | passou |
| As 24 telas existentes abrem no novo shell, sem tela de erro | passou |
| Ctrl B recolhe e expande o painel | passou |
| Painel de atividade: largura pelo teclado e pelo arraste, limites e largura lembrada | passou |
| O título de cada tela e aba é o nome do menu, e os links entre telas usam o caminho da trilha | passou |
| Configurar: o resumo da jornada fica ao lado quando cabe e fechado quando cobriria o conteúdo (com o painel de atividade aberto) | passou |
| Configurar: lista de ambientes de IA com o `Checkbox` da biblioteca, sem violação do axe nem erro no console | passou |
| Execuções: os três filtros numa linha a 1440 px (duas a 900 px), com 40 px de altura, e filtrar pelo teclado funciona | passou |
| 800×600: painel recolhido, abre por cima, fecha com Esc, sem rolagem horizontal | passou |
| 480×800: barra só de ícones com nome acessível, sem rolagem horizontal | passou |
| axe (WCAG 2.2 AA, com contraste) em 14 estados de tela | 0 violações |
| Console sem erros durante as jornadas | passou |

Total: 37 de 37 no roteiro, mais as duas verificações da jornada Configurar as onze da paleta com o grupo Atividade e as onze da paleta com agentes e documentos, rodadas à parte. Além disso, `pnpm check` (tipos, lint, formatação e 1025 testes em 108 arquivos) passa.

Uma armadilha do roteiro: o modal da biblioteca entra com um fade, e o axe medido no meio dele acusa contraste que não existe (22 elementos, com opacidade de 0,11 a 0,16); assentado, dá zero. O roteiro espera a opacidade chegar a 1 antes de medir.

A validação achou e corrigiu três defeitos que já existiam: dois ícones da biblioteca com atributos SVG que o React recusava (aviso no console a cada renderização), as abas da biblioteca ilegíveis no tema escuro e uma chave repetida na lista de ferramentas da Visão geral quando dois módulos declaram a mesma ferramenta.

**O que não foi verificado:**

- Leitor de tela de verdade (NVDA ou Narrador). O axe e os testes cobrem nomes, papéis e estados, não a experiência de ouvir a tela.
- Um computador sem nenhum projeto recente. O estado "primeiro projeto" está coberto pelos testes de componente, não foi visto no aplicativo real.
- Uma execução esperando aprovação de verdade. A aba Tarefas foi vista vazia no aplicativo; com tarefa, só nos testes.
- A entrada de pedidos com modelo conectado e com ferramenta de IA instalada: no computador da validação o motor respondeu que não havia nenhum dos dois, então o aplicativo real mostrou os avisos; a ausência deles está só nos testes.
- O envio de uma pergunta a uma ferramenta de IA: a jornada confere que o texto chega preenchido e para ali.
- macOS e Linux.
- As jornadas não estão no repositório nem no CI: rodaram a partir de um roteiro fora dele (seção 10).
- O grupo Atividade da paleta com uma tarefa esperando aprovação: no computador da validação só havia execuções concluídas ou que falharam, então a ordem "tarefa antes de recente" está só nos testes. No aplicativo real foram vistas as cinco execuções mais recentes.
- O grupo Agentes da paleta com uma ferramenta de IA instalada: neste computador nenhuma das quatro (Claude Code, Cursor Agent, Codex CLI e Gemini CLI) está instalada, e a tela de agentes diz o mesmo, então o grupo com linhas só foi exercitado nos testes. O que o aplicativo real mostrou foi a ausência correta do grupo.
- A avaliação escrita, pergunta por pergunta, pelos 13 critérios do §15 do pedido original: há evidências por jornada, mas nenhuma resposta registrada para cada critério.

## 10. O que ficou para depois

Incrementos:

1. **Jornada Configurar**: o diagnóstico e a proposta estão em [`configurar.md`](configurar.md). Os incrementos C1 a C7, a DC2 e a DC5 foram entregues (#199 a #210); as sobras (T6, P4, P5, P6, PL2 e RS3) estão numa sessão própria.
2. **Fluxos internos de Gestão e de Configurações**: nunca foram redesenhados (etapa 4, itens 10 e 11 do pedido original). Cada um teve uma sessão própria, que começou por diagnóstico e proposta em `docs/redesign/gestao.md` e `docs/redesign/configuracoes.md`. Configurações foi entregue em cinco incrementos (CF1 a CF5, #215 a #221, com a tela dos modelos de IA chamada Modelos de IA nos dois menus); o que sobrou está em [`configuracoes.md`](configuracoes.md) e em [`ROADMAP.md`](../ROADMAP.md). A Gestão foi entregue em sete incrementos (G-1 a G-7); falta validar com dados reais os estados que exigem uma ferramenta vinculada e sincronizada, com o token digitado pelo dono (seção 6 de [`gestao.md`](gestao.md)).
3. **Entrada de pedidos com arquivo ou informação extra** (§4.4 do pedido): avaliada. Os seletores de modelo e de agente ficaram de fora, e anexar arquivo também, pelas razões da seção 2D; a escolha de arquivos do projeto para um pedido depende de um campo novo no motor e vai ao dono.
4. **Avaliação pelos 13 critérios** (§15): feita na seção 11.
5. **Ajuste na `@mariliz/ui-kit` (código limpo):** em 2026-12-09 o app passou a usar skeleton na carga e tinta seletiva nos ícones de conteúdo (fora do menu). O vocabulário ainda está espalhado no Spock (`iconTone`, tiles por tipo, SCSS local). Falta subir para a lib: ícone com `Tone` e tile opcional, `EmptyState` com ícone, e o pareamento carga inicial (skeleton) vs ação em andamento (`LoadingState`). Com isso o app remove a duplicação e fica só consumindo a API. Também no [ROADMAP.md](../ROADMAP.md) (§4, Interface e ui-kit).

Decisões do dono:

| # | Decisão | Observação |
| --- | --- | --- |
| D1 | Tema claro | Avaliado e não feito. Os tokens semânticos permitem, mas é uma segunda paleta inteira a validar por contraste e uma decisão anterior fixou o tema escuro único. |
| D2 | Jornadas com Playwright no repositório e no CI | Exige uma dependência de desenvolvimento nova e minutos de CI. O roteiro existe e pode entrar. |
| D3 | Área "Projetos" e contexto de organização na barra | Hoje o projeto se troca pelo seletor do topo e o Portfólio cobre todos. O aplicativo não tem o conceito de organização nem de usuário. |
| D4 | Painel de atividade aberto por padrão no Início | Hoje começa fechado, e o Início mostra o resumo. |

## 11. Avaliação pelos critérios do pedido

O pedido original (§15) lista treze perguntas para avaliar a interface. Esta é a resposta de cada uma, com a evidência que existe e o que falta. As evidências vêm das validações no aplicativo real registradas na seção 9 e nos documentos de cada área ([`configurar.md`](configurar.md), [`configuracoes.md`](configuracoes.md), [`gestao.md`](gestao.md)). Nenhuma pessoa de fora usou o aplicativo: onde a pergunta é sobre uma pessoa, a resposta é por inspeção e diz isso.

| # | Pergunta | Resposta | Evidência e limite |
| --- | --- | --- | --- |
| 1 | Quem nunca usou entende por onde começar? | **Sim, por inspeção** | O Início abre com "Olá! O que você deseja realizar hoje?", uma entrada de pedidos, sugestões que mudam com o estado e "Primeiros passos" com progresso que o motor confirma (visto no aplicativo: "2 de 4 concluídos"). Limite: nenhuma pessoa nova usou; o estado "primeiro projeto" só foi visto nos testes de componente. |
| 2 | Conecta o primeiro projeto? | **Em parte** | "Conectar meu primeiro projeto" abre o seletor de pasta do sistema, que o roteiro não consegue dirigir. Abrir pelos recentes e a jornada Configurar (Projeto até Resultado, a 1440 e a 900 px, axe 0) foram validados num projeto descartável. O primeiro projeto de um computador limpo não foi visto. |
| 3 | Entende o que cada funcionalidade faz? | **Em boa parte** | Cada tela tem nome apresentado, nome técnico e descrição (seção 5); o título é o do menu; os termos técnicos têm explicação (`Term`). Parte dos textos que vêm do motor ficou como estava, de propósito (como "Validação do Harness" na linha do tempo), e alguns ainda são técnicos. Limite: sem pessoas. |
| 4 | Configura um provedor sem conceitos técnicos? | **Em parte** | Modelos de IA começa por um provedor só, diz onde conseguir a chave e recolhe os tetos (CF3), com o mesmo nome nos dois menus (CF2). Validado até o ponto sem chave. Salvar e testar uma chave de verdade nunca foi exercitado. |
| 5 | Solicita uma atividade em linguagem natural? | **Sim na entrada; ponta a ponta, não** | O Início e o Ctrl K aceitam uma frase, oferecem os quatro caminhos com o mais provável marcado e levam o texto, preenchido, à tela que o trata (validado no aplicativo). A entrada só encaminha, por decisão. Nenhum fluxo rodou com um modelo real: depende da chave do dono. |
| 6 | Acompanha o que os agentes executam? | **Em parte** | Painel de atividade com Tarefas, Feed e Projeto, detalhe da execução, aviso de contagem e o grupo Atividade na busca, validados com execuções concluídas e que falharam. Uma execução andando ou esperando aprovação de verdade nunca foi vista no aplicativo; só nos testes. |
| 7 | Entende os resultados? | **Em parte** | O Resultado do Configurar diz a causa e a saída (C6), a execução traz resumo e o próximo passo, e o Relatório copia em Markdown (G-7). Os números reais de Gestão (ferramenta vinculada, DG5) e as respostas escritas por modelo não foram vistos. |
| 8 | O desenvolvedor experiente acessa as ferramentas avançadas rápido? | **Sim** | Ctrl K leva a qualquer tela, inclusive pelo nome técnico; atalhos para menu, atividade e terminal; painel inferior com terminal e saída; nenhuma tela escondida (seção 6). Validado. Limite: sem medida de tempo nem de cliques. |
| 9 | O gestor encontra o que precisa? | **Em parte** | Gestão redesenhada em sete incrementos: Portfólio em tabela, faixa "O que pede atenção" e abas no Acompanhamento, Assistente com escopo, Relatório copiável. Os estados vazios e sem ferramenta foram validados a 1440 e a 900 px. As linhas com números e os pontos de atenção reais só nos testes (DG5). |
| 10 | Usável com teclado e leitor de tela? | **Teclado sim; leitor de tela não verificado** | Ordem do foco, foco visível, divisórias pelo teclado, paleta como `combobox`, Esc que fecha; axe sem violação em todos os estados validados nas três áreas e na paleta. NVDA ou Narrador nunca foi usado: o axe confere a marcação, não a experiência de ouvir. |
| 11 | Há consistência visual entre as áreas? | **Em boa parte** | Tokens e tema únicos; componentes da biblioteca no lugar dos locais (`Tooltip`, `Radio`, `StatusChip`, `CountBadge`, `Checkbox`, `SelectField`, `LoadingBar`); um padrão de aviso, de linha e de confirmação; o mesmo método de diagnóstico nas três áreas. Limite: não houve revisão visual lado a lado de todas as telas, e só existe o tema escuro (D1). |
| 12 | O ambiente transmite qualidade e confiança? | **Sem como medir daqui** | É percepção. Há indicadores objetivos: o Início diz que nada muda sem aprovação, os avisos só aparecem quando o caminho depende do que falta, erros trazem o próximo passo, e o console e o axe ficaram limpos nas jornadas. A resposta é das pessoas. |
| 13 | As funcionalidades continuam completas? | **Sim** | Nenhuma capacidade foi removida. As 24 telas que existiam seguem abrindo no novo shell, o roteiro de 37 jornadas passou, e os testes (mais de mil) cobrem os fluxos. Limite: as jornadas rodam de um roteiro fora do repositório e do CI (D2). |

**O que a avaliação mostra.** Nenhum critério falha. As lacunas são de dois tipos:

1. **Dependem de pessoas:** um teste de uso com poucas pessoas (um iniciante, um desenvolvedor, um gestor) e o leitor de tela. Cobrem os critérios 1, 3, 8, 10 e 12.
2. **Dependem de dados ou credenciais do dono:** uma ferramenta vinculada e sincronizada (DG5), uma chave de modelo e uma tarefa esperando aprovação. Cobrem os critérios 4, 5, 6, 7 e 9.

O critério 2 pede o primeiro projeto de um computador limpo, o que o roteiro atual não alcança. Nada disso pede mais código de interface: pede uma rodada com você e, se quiser medir a percepção, um teste com pessoas.
