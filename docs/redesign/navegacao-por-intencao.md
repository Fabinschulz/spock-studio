# Spock Studio: navegação por intenção

Segunda rodada sobre o [workspace unificado](workspace-unificado.md). Aquele documento definiu as quatro regiões
(barra de áreas, painel da área, área de trabalho e painel de atividade); este registra o que mudou na barra, no
painel, no Início e em quatro telas, e por quê. Nada aqui altera contrato com o motor: é só a interface.

## 1. Diagnóstico

Medido no app real, a 1440 px, com um projeto aberto.

| Achado | Efeito |
| --- | --- |
| A barra de áreas tinha só ícones; o nome aparecia em dica | A pessoa precisava passar o mouse para saber onde estava |
| Telas do projeto, do trabalho e da gestão misturadas em "Configurar", "Revisão" e "Mais" | Telas relacionadas longe umas das outras, e um grupo "Mais" sem assunto |
| O painel da área não dizia de qual projeto era o contexto | Dúvida sobre onde o pedido seria aplicado |
| As páginas ficavam centralizadas, com o conteúdo deslocando de uma tela para outra | O título mudava de lugar ao navegar |
| O Início tinha seis blocos e passava de 1.400 px de rolagem | O pedido, que é a ação principal, ficava abaixo da dobra |
| Resumo do projeto mostrava números sem dizer o que fazer com eles | A próxima ação era descoberta pela pessoa |
| Infraestrutura: seções coladas, chip que passava do cartão, "1 conexão cloud ligadas" | Aparência de tela quebrada |

## 2. Nova navegação

As áreas são orientadas a dados em `app/layouts/app-shell/navigation.tsx`; a barra, o painel, a trilha, a paleta
de comandos e a ajuda leem dele, então uma tela nova entra em um lugar só.

| Área | Para que serve | Telas |
| --- | --- | --- |
| Início | Dizer o que fazer agora | Pedido, ações rápidas, projetos recentes |
| Projeto | Tudo que descreve o projeto aberto | Resumo, Regras e assistentes, Conhecimento, Segurança, Revisão de código, Infraestrutura, Histórico |
| Trabalho | O que está em andamento | Pedidos, Para revisar, Execuções, Rotinas |
| Gestão | Visão de portfólio e consumo | Portfólio, Andamento, Assistente, Relatório, Uso |
| Conexões | Contas, serviços, nuvem e modelos | Visão geral, Serviços, Nuvem, Modelos de IA, Agentes de IA |
| Configurações | Preferências do aplicativo | Fica ao pé da barra, fora do trabalho |

Decisões de desenho:

- **O nome fica visível sob o ícone.** A barra passou a 5,5 rem para caber "Configurações" sem cortar. A descrição
  da área continua na dica, que descreve sem renomear.
- **As áreas que dependem de projeto avisam.** Com nenhum projeto aberto, o painel de Projeto diz "Abra um projeto
  para liberar as outras telas". Com projeto, o cabeçalho do painel mostra o nome dele.
- **O selo de pendências foi para Trabalho.** É onde a pessoa age sobre o que está pendente.
- **Não existe menu para o que não existe.** Quando uma área não tem tela, ela não aparece. O grupo "Mais" foi
  removido por não ter assunto.
- **Conteúdo alinhado à esquerda.** `--page-width` é 60 rem e a página não centraliza: o título fica no mesmo lugar
  em toda tela.

## 3. Início

O Início responde a uma pergunta: "o que você deseja realizar hoje?". A tela cabe em cerca de 850 px.

- Saudação com o projeto aberto e o progresso dos primeiros passos, em fichas curtas.
- O campo de pedido é o centro. Ele usa o Universal Boot que já existia (`features/boot` e `RequestComposer`):
  nenhum mecanismo paralelo foi criado.
- Ações rápidas e capacidades em cartões compactos (`ActionCard` com `compact`), com a descrição na dica e no
  `aria-describedby`, sem repetir no nome acessível.
- A explicação de como o Início funciona fica recolhida.

## 4. Telas

| Tela | O que mudou |
| --- | --- |
| Resumo do projeto | Uma sugestão de próximo passo no topo (preparar o projeto; depois, o primeiro pedido), regra em `domain/next-step.ts` com teste. Inventário recolhido. Atalhos viram uma linha de links. Rolagem de 1.408 para 1.154 px |
| Pedido de engenharia | Espaçamento próprio entre o objetivo e o aviso. Aviso de modelo ausente em uma frase. Opções de impacto e aprovação recolhidas. A opção de usar o modelo continua visível, junto do texto do que sai do computador, por ser a única que envolve consentimento |
| Infraestrutura | Seções com espaçamento. Ciclo em quatro colunas. Plural correto no cabeçalho |
| Conhecimento | Título e conteúdo de cada bloco andam juntos (antes o espaço da seção afastava o título do parágrafo). Regras, o que ficou de fora e os arquivos que entram ficam em um detalhe recolhido; fontes externas e decisões, que levam a outras telas, ficam à vista. De 996 px para uma tela |
| Revisão de código | As opções (modelo de IA, dependências, verificações do projeto) e os formulários de branch e de commit ficam recolhidos; tudo que envia dado para fora segue desmarcado por padrão e o botão principal revisa só as alterações locais. De 1.065 px para uma tela |

| Preparação para IA (jornada Configurar) | Cabeçalho igual ao das outras abas de Regras e assistentes: título visível "Preparar o projeto para a IA", uma frase de contexto e o painel de contexto como ação. Antes o título era só para leitor de tela e as abas mudavam de posição ao trocar de aba |
| Biblioteca de capacidades | Cartões em grade (de 7.031 para 4.084 px) |
| Agentes › Usar na IDE | O catálogo de ferramentas da IDE, que ocupava a tela ao lado de "Copiar pedido", abre em um painel lateral |
| Arquitetura | O plano de modernização mantém uma frase; as três conferências do Spock ficam no painel lateral |
| Execuções | Onze tipos e nove estados em chips ocupavam quatro fileiras; viram duas listas (Tipo e Estado). O escopo por projeto segue em chips, por ter só duas opções |
| Rotinas | Os seis modelos em grade, com o botão no pé do cartão, antes do formulário (de 1.531 para 1.214 px) |
| Relatório | A nota de onde vêm os números fica em um bloco recolhido, no lugar de um parágrafo no fim da tela |

| Conexões › Modelos de IA, Visão geral e Agentes na IDE | Os cartões selecionáveis (provedor, conexão, IDE) tinham nome acessível só com o título, mas mostram também selo e descrição (axe `label-content-name-mismatch`). O nome passa a vir do texto visível, no `CatalogCard`, e a propriedade `selectLabel` saiu |
| Configurações | Diagnóstico, Notificações, Idioma e Atualizações usavam o mesmo ícone de informação; cada item ganhou o seu |
| Início | A prévia "Ao continuar" deixou de ser um cartão com borda e virou uma linha, abaixo do campo |
| Início (campo) | Com texto, a prévia "Ao continuar" já diz o que acontece, então a descrição do tipo sai da frase de apoio do campo; sem texto, ela continua lá |
| Previsão de entrega e Relatório | A ressalva "se o ritmo das últimas semanas se mantiver" aparece uma vez, na linha de base, e não nos três cenários; a nota sobre o texto copiado saiu, porque o botão já diz "Copiar como Markdown" |
| Pedidos recentes (Início) | Espaço entre título, data e estado no texto visível: sem ele o axe lia tudo colado e reprovava o nome acessível mesmo com a data no `aria-label` |
| Chips de filtro com contagem | O `FilterChip` do ui-kit nomeava "Rótulo (N)" e mostrava "Rótulo" e "N" sem espaço. O wrapper `FilterChip` em `atoms` passa a mostrar e nomear "Rótulo N" (axe `label-content-name-mismatch` zerado em Biblioteca de capacidades e Conexões) |
| Menu da área | O primeiro item de uma área leva o mesmo id dela, e a tradução dos rótulos o mostrava como o nome da área ("Resumo do projeto" saía como "Projeto"). Áreas e itens passaram a ter funções de tradução separadas |

Segurança já cabia em uma tela e não mudou. Notificações, Idioma, Atualizações, Sobre, Nuvem e Serviços já cabiam em uma tela, com o detalhe recolhido. Para revisar, Portfólio, Andamento, Assistente e Uso de modelos já tinham uma
decisão por vez e o detalhe recolhido: não mudaram.

Texto de apoio longo vai para o painel lateral (`DetailsDrawer`), não para o meio da tela: o botão diz o que há dentro, e
a decisão da tela continua à vista.

Divulgação progressiva, em todas: o que é decisão fica à vista, o que é detalhe fica atrás de um controle que diz o
que há dentro.

## 5. Componentes

Nenhum componente novo de biblioteca. Mudanças em compartilhados:

- `DetailsDrawer` (novo, em `molecules`): botão que abre um painel lateral para texto de apoio longo.
- `JourneyFrame`: usa o `PageHeader`.
- `ActionCard`: propriedade `compact`.
- `Page` e `JourneyFrame`: sem centralização.
- `NavEntry`: dica com o resumo do item.

Específico de feature: `OverviewNextStepBanner` e `overviewNextStep` em `features/project`.

## 6. O que não mudou

Contrato com o motor, rotas, consentimento e aprovação. Nada passou a executar sem a confirmação da pessoa, e o
pedido continua gravando só o que ela aprovar. O acento teal dos cartões é a assinatura visual do Spock e foi mantido.

## 7. Validação

- Suíte da interface inteira: 177 arquivos e 1.625 testes passam, e o ESLint não acusa nada.
- Conferência no app real pela porta de depuração, a 1440 px, antes e depois de cada tela.
- `scripts/a11y-cdp/audit.mjs` (axe com contraste real, ordem de foco e estouro horizontal) sem violação em Início,
  Resumo do projeto, Pedido de engenharia, Regras e assistentes, Conhecimento, Segurança e Revisão de código. Na Infraestrutura achou `label-content-name-mismatch` nas três abas, que
  já existia: o nome acessível trazia só o rótulo e a aba mostrava rótulo e dica. Corrigido, e a rodada seguinte
  ficou limpa.
- Largura: onze telas (Início, as do Projeto, Pedido, Execuções, Portfólio e Modelos de IA) medidas a 900 e a 800 px
  no app real, sem estouro horizontal nem texto cortado em botão, título ou link. A 800 px o painel da área recolhe e
  o conteúdo ocupa a largura toda. O defeito achado foi na barra do topo: o campo de busca encolhia até o ícone e o
  atalho Ctrl K ficava por cima do botão Ajuda. Corrigido com largura mínima no campo e o atalho escondido abaixo de
  50 rem; sem sobreposição a 900, 800 e 720 px.
- Auditoria final (axe, foco, estouro horizontal) em 22 telas dos cinco fluxos, no app real: sem violação, exceto os
  chips de filtro com contagem (Pendências). A rodada achou um caso novo: a linha de "Pedidos recentes" do Início tinha
  nome acessível sem a data que aparece na tela; o nome agora repete o texto visível.
- `tsc` limpo, e o erro de tipo de `settings/updates-page.tsx` que deixava o CI vermelho foi corrigido.

## 8. Fluxos de ponta a ponta

Percorridos no app real, a 1440 px, com um projeto aberto e sem provedor de IA configurado.

| Fluxo | Caminho | Resultado |
| --- | --- | --- |
| A. Declarar o objetivo | Início, escrever o pedido, Continuar | O pedido é entendido e o bloqueio aparece no próprio Início: "Falta configurar um provedor de IA", com o botão "Abrir Modelos de IA". O pedido entra em "Pedidos recentes" |
| B. Entender o projeto | Projeto › Resumo do projeto | Próximo passo no topo, inventário recolhido, atalhos em uma linha |
| C. Pedir uma mudança | Trabalho › Pedidos, objetivo, Iniciar pedido ou Revisar contexto | Objetivo, modelo (com o consentimento visível) e ações em uma tela. A revisão de contexto depende do runtime de IA, que esta sessão de desenvolvimento não tinha: a tela mostrou a falha no componente de erro padrão |
| D. Preparar o projeto para a IA | Projeto › Regras e assistentes (Configurar e Estado e revisões) | Mesmo cabeçalho e abas nas duas; o passo a passo começa em "Analisar projeto" |
| E. Acompanhar o trabalho | Trabalho › Execuções, Para revisar, Rotinas | Histórico com busca, projeto, Tipo e Estado em uma fileira; cada tela cabe em um viewport |

Nenhum botão novo ficou sem comportamento e nada passou a executar sem a aprovação da pessoa.

## 9. Resultado frente aos critérios de aceite

- A Home diz o que fazer (pedido no centro) e cabe em cerca de 850 px; telas de apoio que passavam de uma tela
  (Conhecimento, Revisão de código, Rotinas, Biblioteca de capacidades) foram reduzidas com divulgação progressiva e
  grade.
- Navegação global e contextual vêm de uma única tabela (`navigation.tsx`); os rótulos de área e de item têm funções
  separadas.
- Cabeçalho, espaçamento e alinhamento seguem `Page`, `PageHeader` e `PageTabs`; texto longo vai para `DetailsDrawer`.
- Medições antes e depois estão na seção 4. Capturas de tela ficam fora do repositório.

## 10. Pendências

- O `FilterChip` do `@mariliz/ui-kit` segue com o nome "Rótulo (N)" no pacote; o app o contorna com o wrapper de
  `shared/components/ui/atoms/filter-chip`. Quando o pacote corrigir, o wrapper pode sair.
- Andamento e Relatório (Gestão) foram vistos no app real com dados sintéticos (`scripts/seed-gestao-sintetica.ps1`),
  sem violação de acessibilidade. O Relatório tem cerca de 3.000 px porque é um documento que se copia inteiro; o
  texto repetido (a ressalva do ritmo em cada cenário da previsão e a nota sobre o Markdown) foi enxuto, mas o
  tamanho vem do conteúdo, não de texto de apoio.
- Revisão de contexto e início de pedido com modelo real não foram exercitados nesta rodada.
