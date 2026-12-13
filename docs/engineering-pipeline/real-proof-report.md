# Prova real do ciclo de engenharia (EP-14)

Relatório da primeira rodada do ciclo tarefa→PR com Jira e GitHub reais, num projeto real, no app desktop de verdade.
Feito em 2026-12-13. O projeto e o ticket são anonimizados: o ticket aqui é **ABC-123** (um bug de frontend já entregue, com o
código de correção já mesclado no projeto real), e o repositório é "o projeto real" (Angular, com Jira Cloud e GitHub).
A versão com nomes reais e capturas de tela fica fora do repositório.

## 1. Como a prova foi montada

- App: Tauri em modo de desenvolvimento, motor .NET publicado da própria worktree, dados reais do usuário (Jira já conectado),
  conduzido pela mesma interface que a pessoa usa (WebView2 com depuração remota, chamando `engine_request` como a tela chama).
- Ticket: um item já entregue. Por isso o PR de prova **não** foi aberto contra o `master` do projeto: usou-se uma branch-base
  temporária apontando para o commit anterior ao merge, e um PR em rascunho contra ela, que não será mesclado e será fechado.
- A mudança do PR de prova **não foi escrita pelo agente**: são os dois commits da entrega original, reaplicados sobre a base
  temporária. O PR prova a mecânica de PR do Spock, não a autoria pelo agente.
- Regras: nenhuma credencial digitada; nenhum merge, aprovação, pedido de alteração ou comentário no Jira; cada escrita no GitHub
  só pela confirmação da pessoa (EP-12), por ela mesma, na janela do app.
- Modelo de IA: **nenhum configurado** nesta máquina. Tokens e custo de modelo: 0 (nenhuma chamada). A leitura de imagem (EP-10) e o
  juiz por modelo não foram exercitados.

## 2. Resultado por etapa

Legenda: **real** = feito de verdade contra Jira, GitHub, git e disco reais; **dublê** = só provado antes com simulação;
**não feito** = não exercitado, com o motivo.

| Etapa | Estado | Tempo | O que se viu |
| --- | --- | --- | --- |
| Pré-checagem (EP-8) | real | 3,4 s; depois 1,9 s | 13 capacidades. Antes de vincular o GitHub: 5 ok, 7 faltando, 1 não verificada. Os 7 eram verdadeiros (sem GitHub, sem modelo, MCP e hook ausentes). Depois de vincular: só MCP e hook bloqueiam, e as capacidades de Git passaram a `ok`, coerentes com a preparação do PR. **Falso negativo:** `jira.read_item` dava `ok` com o nível IDE da integração em `summary`, e o agente não conseguia ler o ticket |
| Ticket completo (EP-1) | real | 1,4 s, 2,3 s, 1,9 s (3 tickets) | Comentários, vínculos e anexos iguais ao Jira. Anexos PNG (8 901 e 64 258 bytes) baixados com tamanho e hash corretos. Descrição de 5 027 caracteres inteira; 7 critérios de aceite inferidos, iguais aos do Jira. Tabelas do Jira chegam achatadas (uma célula por linha) |
| Anexos (EP-10) | não feito | — | Sem modelo com visão: `vision_unavailable`; nada foi enviado. Texto e PDF não exercitados (os anexos reais eram imagens) |
| Planejamento (EP-2, EP-3) | real (motor) | 0,17 s | 3 tickets: 1 relacionado a outro por vínculo declarado e por menção no texto, 2 bloqueados por falta de critérios (verdadeiro). Estimativa `not_estimated` nos três (DD-EP-4). A seleção múltipla na tela não foi exercitada por clique |
| Ambiente e contexto (EP-4, EP-7) | real | — | Worktree e branch isoladas criadas na base certa; pedido ao agente de 6 576 caracteres, com o ticket, o harness e o id da tarefa; entrega de contexto com 11 fontes e papel implementador |
| Sincronização do ciclo (EP-15) | real | 1,5 a 2,2 s | 16 passos lidos; 3 a 6 fontes observadas, o resto pendente com motivo |
| Agente de verdade | **não feito** | — | O agente foi aberto pela pessoa, mas nada chegou ao Spock: 0 passos declarados e nenhuma mudança. A aplicação não mostra o que o agente faz no terminal |
| Qualidade (EP-6) | real, parcial | 1,1 s | Revisão determinística de branch: 6 arquivos, 0 achados, `approved_with_warnings`, 9 juízes determinísticos. Sem modelo, sem conformidade com o Harness, sem execução de testes (os comandos do projeto exigem autorização e rodariam na pasta do projeto) |
| Evals e juiz por modelo | não feito | — | Evals: falta o registro da mudança, que só o agente faz. Juiz por modelo: sem modelo |
| Leitura de PR (EP-5, EP-12) | real | 4,0 s | PR de prova lido no GitHub real: rascunho, base temporária, 6 arquivos, +256/−10, 2 commits, ticket reconhecido |
| Criar e comentar PR (EP-12) | real | prepare 2,4 s | `prepare` com 7 pré-condições `ok`; confirmação feita **pela pessoa** no console do app; PR em rascunho criado contra a base temporária. Depois, um comentário de prova (4 pré-condições `ok`), também confirmado pela pessoa; o Spock releu o PR com 1 comentário. Aprovar, pedir alterações e mesclar: não feitos |
| QA (EP-9) | real, só preparo | 1,4 s | Handoff sobre a worktree: front-end alterado detectado, chave do ticket derivada da branch, 7 cenários, 19 variáveis (só os nomes). `canStart=false`; telas, jornadas e mapa de rotas vazios (índice indisponível) |
| Rejeição e aprendizado (EP-11) | não feito | — | O dono não pediu |
| Tela do ciclo (EP-13) | real | — | Lista e detalhe vistos no app real, com "visto pelo Spock", próxima ação e o 1 comentário/0 anexos do retrato do ticket |

### Os 16 passos, depois da rodada

| # | Passo | Produzido de verdade? |
| --- | --- | --- |
| 1 | Entrada da tarefa | Sim, observado (retrato do ticket) |
| 2 | Contexto do projeto | Sim, observado (entrega de contexto) |
| 3 | Viabilidade | Não: só o agente declara; sem agente |
| 4 | Conhecimento aprovado | Não: a entrega de contexto não trouxe conhecimento aprovado; índice indisponível |
| 5 | Impacto | Não: sem arquivo-alvo na evidência |
| 6 | Risco | Não: a tarefa foi aberta sem classificação do pedido (padrão `other`/`medium`) |
| 7 | Plano técnico | Não: sem produtor |
| 8 | Validação do plano | Não: não havia plano aprovado de várias tarefas |
| 9 | Ambiente da tarefa | Observado, mas do ambiente de outra rodada (a tarefa fica presa à branch do primeiro pedido) |
| 10 | Implementação | Não: a branch presa já está no `master`, sem diferença contra a base |
| 11 | Testes | Não: gates sem autorização |
| 12 | Revisão de código | Artefato observado; passo continua pendente |
| 13 | Juízes | Artefato observado; passo continua pendente |
| 14 | Evals | Não: `TASK_EVAL_NOT_RUN` |
| 15 | Consolidação das evidências | Artefato observado; passo continua pendente |
| 16 | Preparo do pull request | Não vinculado à tarefa (branch diferente), embora o PR exista no GitHub |

Resultado final do cartão: **2 de 16 passos concluídos** (passos 1 e 2). Revisão, juízes e consolidação foram registrados como
artefato, mas ficam pendentes porque a ordem do ciclo exige a **Viabilidade** antes, e ela só o agente declara. Sem agente,
o ciclo não passa do passo 2, por desenho.

## 3. Defeitos encontrados

| # | Defeito | Classe | Estado |
| --- | --- | --- | --- |
| 1 | A tabela de papéis (`MethodRoles`) declarava `quality.publication.*` em dois papéis; o construtor estático lançava e **todo pedido ao motor** falhava com `INTERNAL_ERROR`. O app abria com "motor pronto" e nada funcionava | Spock, pequeno | Corrigido e mesclado (#691), com teste |
| 2 | Tarefa sem plano aprovado mostrava "'sourceId' é obrigatório" em vez de dizer que falta o plano | Spock, pequeno | Corrigido e mesclado (#692), com teste |
| 3 | A pré-checagem não olha o nível IDE da integração: `jira.read_item` fica `ok` com `summary`, mas o agente não lê o ticket | Spock, médio (precisa de decisão de desenho) | Corrigido e mesclado (#707): a checagem passa a olhar o nível IDE do vínculo (Jira); abaixo de «Números, dados e descrição» o item vira `missing` e a ação sugerida é subir o nível em Serviços (o Spock não muda o nível sozinho). Regra em [preflight-integrations.md](preflight-integrations.md) §3b |
| 4 | O botão "Criar pull request" da Execução só manda a branch da tarefa e não deixa escolher a base | Spock, médio | Corrigido e mesclado (#708): o diálogo ganhou o campo da branch-base (padrão: a base do ambiente da tarefa), que entra no hash do token; o motor já aceitava `base`, e o PR achou e fechou a lacuna do nome começando com `-`. Regra em [pull-request-intelligence.md](pull-request-intelligence.md) §5.6b |
| 5 | A tarefa do ciclo fica presa à branch do **primeiro** pedido; mudar o título do pedido cria outro ambiente, mas a tarefa continua ligada ao antigo | Spock, médio | Corrigido e mesclado (#711): a sincronização passa a religar a tarefa ao ambiente mais recente **da mesma tarefa de origem** (nunca de outra), com evento `binding` e `environment_rebound` na trilha; recusa se o passo de workspace já foi concluído ou tem dependentes. Regra em [harness-orchestration-architecture.md](harness-orchestration-architecture.md) |
| 6 | Cartão "Preparação do projeto" diz "Ambiente: ainda não preparado" enquanto o cartão do agente, abaixo, diz "Ambiente pronto" | Spock, pequeno (tela) | Corrigido e mesclado (#712): os dois cartões leem o mesmo estado do ambiente da tarefa (`taskenv.status`) |
| 7 | `repo.prepare` com `baseSource: local` ignora um `master` local apenas atrasado e parte do remoto | Por desenho, mas surpreende | Registrado |
| 8 | Tabelas do Jira chegam achatadas; a sincronização é manual (dados de dias atrás) | Spock, pequeno | Registrado |
| 9 | A conexão GitHub por token guardada não alcançava o repositório da organização; a conexão pelo `gh` alcançou | Ambiente | Contornado com a conexão `gh` (autorizada pela pessoa) |
| 10 | Índice de conhecimento indisponível no app aberto pela sessão de teste (provável virtualização de AppData) | Ambiente | Registrado |
| 11 | Sem modelo configurado: leitura de imagem, juiz por modelo e conformidade não exercitados | Ambiente | Registrado |

## 4. Maturidade antes e depois

| Capacidade | Antes | Depois | Evidência |
| --- | --- | --- | --- |
| Motor sobe e responde | Provado com testes; **quebrado no `master`** | Provado no app real (corrigido) | #691: reproduzido com o executável publicado, 15/15 testes de papéis |
| Pré-checagem (EP-8) | Só dublê | **Provada no real**, com 1 falso negativo | 13 capacidades contra Jira e GitHub reais |
| Ticket completo (EP-1) | Só dublê | **Provado no real** | Comentários, vínculos, anexos e critérios iguais ao Jira; anexos baixados com hash |
| Interpretação de anexos (EP-10) | Só dublê | Sem mudança | Sem modelo com visão |
| Planejamento (EP-3) | Só dublê | **Motor provado no real**; tela não | 3 tickets, sem estimativa inventada |
| Ambiente e contexto (EP-4, EP-7) | Só dublê | **Provado no real** | Worktree, branch, pedido de 6,5 mil caracteres, 11 fontes |
| Ligação do ciclo (EP-15) | Só dublê | **Provada no real, parcial** | 2/16 passos; defeito 5; ordem exige a Viabilidade |
| Qualidade e juízes determinísticos (EP-6) | Disco e git reais | **Provada no real**, sem testes e sem modelo | Revisão de 6 arquivos, 9 juízes |
| Leitura de PR (EP-5) | Só dublê | **Provada no GitHub real** | PR de prova lido |
| Criar e comentar PR (EP-12) | Só GitHub falso | **Provada no GitHub real** (criar em rascunho e comentar) | Confirmação pela pessoa; aprovar, pedir alterações, atualizar e mesclar seguem só em dublê |
| QA (EP-9) | Disco e git reais | **Preparo provado na worktree real** | Execução do QA não feita |
| Tela do ciclo (EP-13) | Só Vitest | **Vista no app real** | Lista e detalhe |
| Agente real (INT-00, H0-7) | Nunca | **Continua nunca**: nada do agente chegou ao Spock | 0 passos declarados |
| Rejeição e aprendizado (EP-11) | Só dublê | Sem mudança | Não pedido |

## 5. O que continua sem prova

- Um agente real conduzindo o ciclo: viabilidade, plano técnico, implementação, testes e registro da mudança.
- Testes do projeto rodando como gate autorizado, evals sobre a mudança e juiz por modelo.
- Leitura de imagem de anexo, OCR, texto e PDF de anexos reais.
- Aprovar, pedir alterações, atualizar e mesclar no GitHub real; PR em Linux e macOS.
- Rejeição, iteração e aprendizado (EP-11) com tarefa real.
- Uma tarefa nova de ponta a ponta (esta rodada usou um ticket já entregue).
- Estudo de usabilidade da tela do ciclo com pessoas.

## 6. O que a rodada ensina sobre o produto

1. Sem o agente declarar a Viabilidade, nada depois avança, mesmo com artefatos observados prontos. A ordem é correta, mas a tela
   precisa dizer isso mais cedo, e a falta de produtor para viabilidade e plano técnico é o maior limite do ciclo.
2. O app precisa mostrar o que o agente está fazendo, ou ao menos se ele está vivo: hoje, quem conduz a prova não vê o terminal
   e o ciclo não distingue "agente parado" de "agente nunca aberto".
3. Um defeito de inicialização no `master` (#691) passou pelos testes de unidade e só apareceu ao abrir o app de verdade. Um teste
   que monta a tabela de papéis (já adicionado) cobre esta causa; um teste de fumaça com o motor real cobriria outras.
