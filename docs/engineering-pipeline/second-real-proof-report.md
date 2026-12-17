# Segunda prova real do ciclo de engenharia

Relatório da segunda rodada do ciclo tarefa→PR com Jira e GitHub reais, no app desktop de verdade, em 2026-12-17.
O projeto e a tarefa são anonimizados: a tarefa aqui é **XYZ-45** (uma funcionalidade média, "guardar a data de compra do pedido e
registrar a latência"), e o repositório é "o projeto real" (.NET, com Jira Cloud e GitHub). A versão com nomes reais fica fora do
repositório.

Esta rodada repete a primeira ([real-proof-report.md](real-proof-report.md)) depois de o Spock passar a derivar a Viabilidade e o
Plano técnico por regra. A diferença que importa: **o ciclo foi a 11 de 16 passos pelo app real**, e as verificações do projeto
rodaram de verdade pelo Spock e acharam uma falha real na mudança.

## 1. Como a prova foi montada

- App: Tauri em modo de desenvolvimento, motor .NET da própria árvore de trabalho, conduzido pela interface (WebView2 com depuração
  remota, chamando `engine_request` como a tela chama) e pelo cliente MCP stdio do Spock.
- Tarefa: uma funcionalidade ainda não entregue (risco médio, tipo feature). Quem escreveu o código foi o Claude Code dentro da
  worktree que o Spock criou; o Spock não tem modelo e declara que não desenvolve.
- Escritas autorizadas pelo dono, cada uma confirmada no chat: branch e PR em rascunho no GitHub (criados pelo botão do app, sem
  merge), um comentário no card do Jira e a mudança do status para "em andamento" (feitos por outro conector, com o texto
  confirmado), e dois commits de correção de teste na branch do PR.
- Modelo de IA: **nenhum configurado**. A revisão por modelo, a leitura de critérios do item e os juízes por modelo não foram exercitados.

## 2. Resultado por passo

| # | Passo | Estado | Base |
| --- | --- | --- | --- |
| 1 | Entrada da tarefa | concluído | observado |
| 2 | Contexto do projeto | concluído | observado |
| 3 | Viabilidade | concluído | observado (regra escrita, #821) |
| 4 | Conhecimento aprovado | concluído | declarado |
| 5 | Impacto | concluído | observado |
| 6 | Risco | concluído | declarado pela pessoa |
| 7 | Plano técnico | concluído | observado (regra escrita; só fechou com sincronização dirigida) |
| 8 | Validação do plano | pendente, opcional | a tarefa não estava num plano aprovado de várias tarefas |
| 9 | Ambiente da tarefa | concluído | observado |
| 10 | Implementação | concluído | observado |
| 11 | Testes | concluído | declarado (só do projeto `Orders.Tests`, 2515) |
| 12 | Revisão de código | concluído | observado, depois do #840 |
| 13 | Juízes | concluído | observado (5 determinísticos, 4 não rodados) |
| 14 | Evals | **falhou** | observado: 3 passaram e 13 falharam (projeto sem Harness aplicado) |
| 15 | Consolidação das evidências | **bloqueada** | gates de cobertura dos critérios sem como medir sem modelo |
| 16 | Preparo do pull request | pendente | espera a consolidação e a sincronização da fonte GitHub |

## 3. O que as verificações do projeto mostraram

O agente tinha declarado "2515 testes aprovados", mas isso valia só para um dos projetos de teste. Quando o Spock rodou
`dotnet build` e `dotnet test` da solução inteira, o build passou e os testes falharam, em 3 testes de migrations: a migration nova
da tarefa (uma coluna nula no fim de uma tabela) não estava prevista em testes que comparam o layout da tabela e o tamanho do
histórico de migrations. Corrigido na própria branch do PR; o projeto de testes passou de 893 de 895 para 895 de 895 e uma nova
revisão com as verificações passou nos dois comandos.

Lição: um resultado declarado pelo agente não substitui a execução observada pelo Spock. Aqui a diferença foi um defeito real.

## 4. Defeitos e limites do produto encontrados

| # | Achado | Classe | Estado |
| --- | --- | --- | --- |
| 1 | Revisão por branch não contava para a tarefa: o ciclo comparava a branch da pasta original, e a lida ficava no `Head`. A revisão aprovada nunca fechava o passo Revisão de código | defeito | corrigido (#840) |
| 2 | O cartão de cima da Execução ignorava o ciclo e oferecia "Implementar com o agente" com a tarefa já em curso | defeito | corrigido (#833) |
| 3 | As verificações do projeto só rodam na pasta original e só sobre alterações locais; não rodam no worktree da tarefa. Para observar os testes foi preciso trocar a branch da pasta original (com autorização) e voltar | limite de desenho | aberto |
| 4 | A avaliação da entrega de uma revisão por pasta só fica "fresca" com a pasta original na branch da tarefa; fora dela vira "desatualizada" e bloqueia | limite de desenho | aberto |
| 5 | A tela de Revisão de código não expõe o campo `head` (só o motor aceita), e escolher o item de origem exige modelo de IA | lacuna de interface | aberto |
| 6 | Tarefa aberta pela tela nasce sem `request`: o risco fica `other`/`medium` sem base derivada e só a pessoa destrava pelo motor | defeito | aberto |
| 7 | `spock_review_changes` olha só a pasta original, e a revisão por commit não entra no ciclo | limite de desenho | aberto |
| 8 | O botão "Criar PR" não escolhe a base | lacuna de interface | aberto |
| 9 | O servidor MCP do Spock não conecta no Claude porque `spock` não está no PATH | ambiente | aberto |
| 10 | Sem modelo, a cobertura dos critérios de aceite (gates de requisitos) fica "precisa de entrada" e a consolidação não fecha sozinha | limite de desenho | aberto; só a pessoa decide |

## 5. A atualização automática do card do Jira

Recurso novo (#830): ao abrir uma tarefa **nova**, o Spock comenta no card e o move para "em andamento" se a chave do vínculo estiver
ligada (desligada por padrão). Provado só com Jira falso. **Não disparou nesta tarefa**, que já existia: o gatilho é só de tarefa
nova. O comentário e a mudança de status desta rodada foram feitos por outro conector, com o texto confirmado pelo dono. Não há
prova do recurso contra o Jira real.

## 6. O que falta provar

- Uma tarefa nova aberta com a chave ligada, para ver o comentário e o status mudarem pelo próprio Spock.
- O ciclo chegar a `done`: exige decidir os evals reprovados e a cobertura dos critérios, ou configurar um modelo.
- Aprovar, pedir alterações e mesclar o PR (EP-12), e a rejeição com aprendizado (EP-11).
- A leitura de anexos por visão (EP-10) e a revisão por modelo.
