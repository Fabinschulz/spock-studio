# Lições da rodada de tarefas reais (2026-12-11)

> Registro do que travou, quebrou ou ficou confuso quando três tarefas de um projeto Angular real (Jira + GitHub) foram
> conduzidas só pela interface do Spock: vincular o Jira, preparar o ambiente, abrir o agente no terminal e conferir a
> entrega. Cada desafio diz a causa, o estado e a melhoria. As melhorias seguem as duas vias de uso que o dono definiu
> (seção 3). Nada aqui cita o projeto, o time ou os tickets: as chaves são genéricas (ABC-123).

## 1. O que foi tentado

1. Adicionar o projeto, vincular o Jira Cloud, sincronizar e listar as tarefas atribuídas à pessoa.
2. Abrir um pedido por tarefa ("Atuar na tarefa ABC-123: título"), preparar o ambiente isolado a partir do servidor e abrir
   o Claude Code no terminal embutido, na pasta da tarefa.
3. Deixar o agente implementar, rodar os gates do projeto, abrir o PR (sem merge) e conferir a entrega.

O ambiente e o pedido saíram do Spock. A implementação saiu do agente. Os juízes do Spock (`spock_review_changes`,
`spock_delivery_check`) **não rodaram** (desafio D-10).

## 2. Desafios encontrados

| # | O que aconteceu | Causa | Estado |
| --- | --- | --- | --- |
| D-1 | O primeiro pedido num projeto novo falhou com `CHECKPOINT_UNAVAILABLE`, mesmo sem pausa. | A pasta do projeto recém-criada é um link para fora da pasta de dados (virtualização de AppData); a validação do caminho rejeitou a memória de pausa e derrubou o pedido inteiro. | Corrigido no PR #641. |
| D-2 | O ambiente da tarefa partiu de uma `develop` velha, 213 commits atrás do `master`. | `develop` vem antes de `master` na política de base; ela existia, mas estava parada dentro do `master`. | Corrigido no PR #642 (a base mais recente que contém a escolhida). |
| D-3 | O painel do agente ficou em "Abrindo o agente no ambiente da tarefa…" e nada abriu. | `block_on` dentro do runtime assíncrono do Tauri derrubava o comando (`Cannot start a runtime from within a runtime`). | Corrigido no PR #643. |
| D-4 | O agente implementou uma tarefa sem a descrição, a solução definida nem os critérios de aceite. | O pedido leva só o título e manda buscar o resto por `spock_work_item_context`. No terminal respondeu um servidor MCP de usuário de **outro projeto** (`ITEM_NOT_FOUND`) e o agente seguiu. | Texto obrigatório no PR #644. Falta embutir a descrição (M-4). |
| D-5 | Os anexos das tarefas (imagens) não foram lidos por nada: nem pelo conector, nem pelo agente. | O conector do Jira lê campos, mas não baixa anexo; o navegador do app cai no login. | Aberto (M-4). |
| D-6 | O Claude Code pediu, a cada abertura: tema, login, confiança na pasta ("No, exit" vem marcado) e permissões. O terminal parou em cada um. | O terminal do Spock isola as variáveis de ambiente e não conhece o estado de login da ferramenta do agente. | Aberto (M-1, M-2). |
| D-7 | O terminal e o agente abriram em inglês, com o Windows em português. | Nada passa o idioma do sistema ao shell nem ao pedido. | Aberto (M-3). |
| D-8 | O comando `claude "…"` não apareceu no terminal depois do "Abrir agora" quando o PowerShell demorou a iniciar. | O texto só é digitado quando a saída "silencia"; o PowerShell sem perfil rápido não emite nada. | Aberto (M-5). |
| D-9 | O PR do agente saiu com `Co-Authored-By` e a linha "Generated with Claude Code", contra a regra do time. | O pedido não leva a política de autoria do projeto; o agente segue o padrão da ferramenta. | Aberto (M-6). |
| D-10 | Os juízes do Spock não rodaram na tarefa; "Conferir a entrega" abriu a Revisão de código do projeto, não a pasta da tarefa. | O MCP do terminal respondeu por outro projeto (`p-…` diferente) e rejeitou o do projeto aberto; a tela de revisão olha o projeto aberto, não o ambiente. | Aberto (M-2, M-7). |
| D-11 | O branch saiu `spock/feat/…` para um defeito (Bug no Jira) e o nome foi cortado em 60 caracteres no meio da palavra. | O tipo vem das palavras do título; o tipo do item do Jira não entra; o corte não respeita palavra. | Corrigido em 2026-12-14 (M-8): o tipo do item e o corte em palavra inteira. |
| D-12 | A tela de planejamento mostrou o cartão "Configurar o ambiente de engenharia" de novo depois que o harness estava só numa branch. | O harness aplicado ficou fora do `master`; o ambiente da tarefa parte do `master` e não o herda. | Aberto (M-2). |
| D-13 | Duas tarefas relacionadas pediam a mesma mudança; o agente fez as duas num PR só. | O pedido não leva os itens ligados (`issuelinks`) nem avisa da sobreposição. | Aberto (M-9). |
| D-14 | Reabrir uma execução depois de reiniciar o app mostrou "Não foi possível ler esta execução" (os dados estavam no disco). | Releitura do journal depois do reinício falha. | Aberto (M-10). |
| D-15 | O cartão disse "Retomado" para um ambiente recém-criado. | Texto do estado quando o preparo é repetido para gravar o caminho no pedido. | Aberto (M-10). |
| D-16 | Reiniciar o app encerrou o agente do terminal e o trabalho em andamento. | O terminal é filho do app. | Aberto (M-11). |
| D-17 | O agente rodou `npm ci` dentro da pasta da tarefa (minutos) e deixou um `.env` copiado do exemplo. | O ambiente da tarefa nasce sem dependências nem configuração local. | Aberto (M-12). |

## 3. As duas vias que o Spock deve atender

O dono definiu que o Spock opera por **duas vias**, sem exigir que a pessoa entenda de ferramentas de agente:

**Via 1. Chave de API do modelo.** A pessoa informa a chave do provedor (OpenAI, Anthropic, Gemini) na tela de Modelos de IA,
e o Spock opera por conta própria: planeja, implementa em ambiente isolado, roda os gates e abre o PR. Não depende de IDE
nem de login em ferramenta de terceiros. A chave fica no cofre do sistema e nunca em arquivo de projeto.

**Via 2. MCP do Spock no projeto + a IDE ou CLI de agente que a pessoa já tem** (Claude Code, Cursor, Codex etc.). O Spock
cria o MCP do projeto, abre o agente disponível no ambiente da tarefa e confere a entrega. **Se a ferramenta do agente não
estiver logada na máquina, o Spock pede o login na etapa de Conexões**, uma vez, e só abre o agente depois.

As lacunas atuais, olhando as duas vias:

| Via | O que já funciona | O que faltou nesta rodada |
| --- | --- | --- |
| 1. Chave | Tela de Modelos de IA, juízes por modelo na tela, cofre. | Esta rodada rodou **sem modelo** ("Sem modelo", "Concluído com limitações"). A implementação não foi feita pelo Spock. Falta o caminho "tarefa até o PR" só com a chave. |
| 2. MCP + IDE | Configurar MCP automático, abrir o agente no ambiente, brief com regras de entrega. | Login e tema da ferramenta pedidos no terminal (D-6); MCP de outro projeto respondendo (D-4, D-10); `.mcp.json` fora do `master` (D-12); idioma (D-7). |

## 4. Melhorias propostas

Prioridade: P1 bloqueia a entrega confiável, P2 reduz atrito, P3 acabamento. Cada uma tem o critério de aceite.

| # | Melhoria | Resolve | Prio | Critério de aceite |
| --- | --- | --- | --- | --- |
| M-1 | **Login na etapa de Conexões (via 2).** Detectar, por ferramenta de agente instalada (Claude Code, Cursor, Codex), se há sessão válida sem abrir o agente (comando de status da própria CLI, só leitura). Mostrar "logado / não logado" no cartão da ferramenta e um botão "Entrar", que abre o login no terminal do Spock. O fluxo da tarefa só oferece "Abrir agente" para ferramenta logada. | D-6 | P1 | Com a CLI deslogada, "Abrir agente" fica desabilitado e aponta para Conexões; depois do login, habilita sem reiniciar. O Spock nunca digita senha nem token. |
| M-2 | **MCP do projeto certo no ambiente da tarefa.** Ao criar o ambiente, gravar a configuração de MCP **local e fora do git** (não depender de o harness estar no `master`) apontando para o motor com o **projeto da tarefa**. No início, o pedido manda chamar `spock_context_bootstrap` e conferir que o projeto devolvido é o da pasta; se não for, o agente para. Avisar quando existir servidor MCP de usuário com nome de outro projeto. | D-4, D-10, D-12 | P1 | Numa máquina com um servidor MCP de outro projeto no perfil do usuário, `spock_work_item_context` da tarefa responde com o item certo; sem o servidor certo, o agente não edita. |
| M-3 | **Idioma do sistema.** Ler o idioma do sistema (no Windows, a localidade do usuário) e passá-lo ao shell do terminal embutido, ao pedido ("responda e documente em <idioma>") e às mensagens do Spock. A interface interna da CLI do agente é do fornecedor e pode seguir em inglês; verificar se ela aceita configurar o idioma e usar quando aceitar. | D-7 | P2 | Em Windows pt-BR, o shell, o pedido e o texto do cartão saem em português; o agente responde em português sem a pessoa pedir. |
| M-4 | **A tarefa inteira dentro do pedido.** O motor devolve o item (título, descrição, critérios, solução definida, comentários, itens ligados, tipo, prioridade) e baixa os **anexos** com a conexão do Jira já vinculada, gravando-os na pasta do ambiente (fora do repositório). O pedido embute o texto e lista os anexos por caminho. O conector respeita o nível da política do vínculo. | D-4, D-5 | P1 | O arquivo do pedido contém a descrição completa e cita cada anexo; sem acesso a um anexo, o cartão diz qual e o pedido manda parar. |
| M-5 | **Digitar o comando com confirmação.** Esperar o prompt do shell (ou um tempo máximo) antes de digitar e confirmar que o comando entrou; se não entrar, mostrar o comando pronto para copiar. | D-8 | P2 | Com o PowerShell lento, o comando aparece ou o botão "Copiar comando" surge em até 20 s. |
| M-6 | **Política de autoria no pedido.** O pedido diz o que o projeto exige para commit e PR (sem coautoria, idioma da mensagem, padrão do commit), lendo o harness e a configuração do Spock, e o juiz de entrega verifica o trailer de coautoria e as linhas de atribuição no corpo do PR. | D-9 | P2 | Um PR com `Co-Authored-By` ou "Generated with" quando a política proíbe reprova na conferência. |
| M-7 | **Conferir a entrega da tarefa, não do projeto.** "Conferir a entrega" abre o juiz sobre o ambiente da tarefa (diff contra a base, PR da branch) e mostra o resultado no mesmo cartão, sem trocar de tela. | D-10 | P1 | Depois do PR, o cartão mostra o veredito de `spock_review_changes` e `spock_delivery_check` com a evidência. |
| M-8 (feito) | **Branch pelo tipo do item.** Usar o tipo do item do Jira (Bug = `fix`) antes das palavras do título e cortar o slug em palavra inteira. | D-11 | P3 | Item do tipo defeito gera `spock/fix/…`; nenhum slug termina no meio de palavra. |
| M-9 | **Itens ligados.** O pedido lista os itens ligados e avisa quando outro já cobre o mesmo ponto; oferece dividir o escopo antes de abrir o ambiente. | D-13 | P3 | Dois itens que se relacionam e mexem nos mesmos arquivos geram o aviso antes do segundo ambiente. |
| M-10 | **Releitura e texto do estado.** Reabrir uma execução depois de reiniciar lê o journal do disco; "Retomado" só aparece quando o ambiente já existia. | D-14, D-15 | P2 | Reiniciar o app e abrir uma execução antiga mostra o resultado; ambiente novo diz "Criado". |
| M-11 | **Agente que sobrevive ao app, ou aviso claro.** Avisar antes de fechar ou reiniciar com agente em andamento; guardar o estado para retomar. | D-16 | P3 | Fechar o app com agente rodando pede confirmação e diz o que se perde. |
| M-12 | **Ambiente pronto para trabalhar.** Oferecer, no preparo, instalar as dependências do projeto (a partir do cache, sem copiar segredos) e avisar da necessidade de variáveis de ambiente, sem copiar `.env` real. | D-17 | P3 | Depois de "Criar ambiente", o primeiro comando de teste do agente roda sem esperar instalação longa. |
| M-13 | **Via 1 de ponta a ponta.** Com a chave configurada, "Implementar" pode ser feito pelo próprio Spock (sem terminal de agente): plano, edição em ambiente isolado, gates, PR. Sem chave, o cartão oferece a via 2. | Via 1 | P1 | Com uma chave válida, uma tarefa simples chega a um PR sem abrir terminal nem IDE. |

## 5. Decisões para o dono

1. **Ordem das melhorias:** proposta M-2, M-4 e M-1 primeiro (sem elas a via 2 entrega sem o ticket ou pelo servidor errado), depois M-7 e M-13.
2. **Anexos do Jira (M-4):** o Spock pode baixá-los com o token do vínculo, que já tem permissão de leitura? Hoje o escopo do token é só de leitura de itens.
3. **Login (M-1):** o Spock pode abrir o login da CLI no terminal embutido e acompanhar o resultado só por status, sem ver credencial?
4. **Idioma (M-3):** o idioma segue o do sistema operacional por padrão, com opção em Configurações?

## 6. O que não foi visto ao vivo

A via 1 (nenhuma chave de modelo foi usada), o macOS e o Linux, e os juízes do Spock sobre uma tarefa real.
