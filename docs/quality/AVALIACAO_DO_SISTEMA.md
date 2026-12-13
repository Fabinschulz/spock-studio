# Avaliação de qualidade do sistema em execução (Fase 0: diagnóstico e arquitetura proposta)

> **Estado: desenho aprovado pelo dono em 2026-12-08, com as recomendações das decisões QD-4 a QD-12 (seção 9). Fase T1 em
> implementação (seção 8.1); T2 em diante, não iniciadas.** Escrito em 2026-12-07 como o entregável da Fase 0 do pedido
> "Quality Intelligence: plataforma de análise, planejamento, execução e validação de qualidade": a auditoria do que o Spock já
> tem, a matriz de reaproveitamento, a arquitetura, as fases e as decisões. A decisão de arquitetura está na
> [ADR-0015](../architecture/adr/0015-avaliacao-de-qualidade-do-sistema.md).
> O que já existe de qualidade (revisão de alterações) está em [README.md](README.md) e na
> [ADR-0011](../architecture/adr/0011-engineering-quality-intelligence.md).

## 1. O enquadramento muda antes de qualquer código

O pedido fala em criar a "Quality Intelligence" e uma área "Qualidade". As duas coisas já existem com esse nome, com outro
conteúdo:

- **O que existe** é a Engineering Quality Intelligence (ADR-0011, ondas Q0 a Q7): revisa **o que mudou no git**. Lê o diff,
  aplica as regras `QR-*`, roda juízes, pode consultar um modelo, roda build, testes e lint do projeto com autorização,
  consulta vulnerabilidades e registra a decisão da pessoa. Não abre a aplicação.
- **O que o pedido descreve** é outra pergunta: **o sistema, rodando, faz o que deveria?** Conhecer o projeto, planejar
  cenários, abrir a aplicação num navegador, preparar dados, executar, julgar e relatar. Nada disso existe no motor.
- **Na interface não há área "Qualidade".** Há um item, "Revisão de código" (`#/qualidade`), dentro da área Projeto
  (`desktop/ui/src/app/layouts/app-shell/navigation.tsx`).

A proposta, por isso, é **um segundo pilar no mesmo domínio**, e não um domínio novo nem uma segunda implementação:

| Pilar | Pergunta | Lê | Estado |
| --- | --- | --- | --- |
| Revisão de código | O que mudou tem defeito? | O diff | Entregue em parte (Q1 a Q4) |
| Avaliação do sistema | O sistema rodando faz o que deveria? | A aplicação aberta | Este documento |

Os dois compartilham o vocabulário de gravidade e de confiança, a redação de segredos, a regra "o motor decide, o modelo
propõe" e a área da interface. Não compartilham contrato, armazenamento nem serviço, porque mudam por motivos diferentes.

## 2. Matriz de capacidades

Conferido no código do `master` em 2026-12-07 (commit `8978bb13`). "Existe" descreve o que o código faz hoje, não o que os
documentos prometem.

| Capacidade | Já existe | Pode ser reutilizada | Precisa evoluir | Precisa ser criada |
| --- | --- | --- | --- | --- |
| Universal Boot e Capability Registry | Sim. Catálogo estático em `Boot/CapabilityCatalog.cs`, com seis fichas `quality.*`; teto de autonomia no nível 1 (`PermissionEvaluator.Ceiling`) | O registro, o reconhecedor e o despacho, sem mudança | Nada no mecanismo | Fichas novas (abrem a tela, porque a execução pede aprovação) |
| Project Brain (registro de conhecimento) | Sim. Tipo `business-rule`, estados candidato e válido, âncora em arquivo com hash, aprovação só por pessoa (`Registry/KnowledgeRegistryService.cs`) | O fluxo de proposta e aprovação para as regras de negócio que a análise encontrar | Uma origem nova (`quality-assessment`) | Nada no armazenamento |
| Context Engine | Sim. Pacote por intenção, com orçamento e prioridade estrita (`Context/ContextEngine*.cs`) | As intenções `development` e `investigation` com foco | Só se a medição mostrar que falta uma intenção de qualidade | Nada no início |
| Busca (FTS5, BM25, RRF) | Sim, lexical (`intelligence/knowledge/index.py`, `retrieval.py`). Vetor decidido como "não construir" em 2026-12-06 | Como está | Nada | Nada |
| Índice de símbolos e estrutura | Parcial. Símbolos de C#, TS/JS e Python; grafo `imports`, `uses`, `tests`; ids de requisito como símbolo (`chunking.py`, `structure.py`) | Tudo o que há | **Extratores de rotas, páginas, endpoints e entidades**, que não existem, alimentando o mesmo índice | Nada fora do índice |
| Detecção de stack e de comandos | Sim, para build, teste, lint e typecheck (`Discovery/`, `Quality/QualityGates.cs`) | A detecção e o catálogo | **Comando de subir a aplicação e a porta**, que não são detectados | Nada |
| Análise de arquitetura | Sim, determinística, mais a avaliação pela sessão (`Analysis/`) | Módulos, camadas e features como mapa inicial | Nada | Nada |
| Leitor Git | Sim, só leitura (`Quality/Git/`) | Branch, commit e alterações locais na identificação da avaliação | Nada | Nada |
| Harness e estado do Harness | Sim, mas é outra coisa: projeta arquivos de IA no repositório (plan, apply, validate, revert). **Não é um runtime de agentes** | O diário de execução e as evals `EV-*` como padrão. Uma skill nova de planejamento de testes para a IDE | Nada | Nada. Um "Quality Harness" sobre o Harness não faz sentido (seção 6) |
| Agentes e runtimes | Três formas: agentes em Markdown para a IDE; `AgentRunService` (uma CLI, só leitura); dois grafos LangGraph fixos. **Não há orquestração multiagente genérica** | As peças do grafo de engenharia (`agents/runner.py`, orçamento por nó, emissor de eventos, checkpoint em SQLite, pausa para aprovação) e o padrão prepare/check da sessão | Nada | Um terceiro grafo fixo, de avaliação, e o par prepare/check do plano de testes |
| Skills e regras | Sim (`Assets/`, `Quality/Rules/`) | Modelo de regra e de modo (informativo, aviso, bloqueante) | Nada | Uma skill de planejamento |
| Workflows e aprovação | Sim. Aprovação presa ao hash das ações (`Workflows/ApprovalBinding.cs`), aprovação por passo (`Analysis/ModernizationService.cs`), "sempre permitir" só para registro de decisão (`Permissions/PermissionPolicy.cs`) | Aprovação do plano presa ao hash do plano; decisão por cenário no molde da modernização | Tipos de ação novos (executar no navegador, escrever dado de teste), que nunca entram no "sempre permitir" | Nada |
| Gatilhos e rotinas | Sim, mas uma rotina só roda capacidade direta de leitura (`Routines/RoutineService.cs`) | Nada na primeira versão | Regressão agendada, que depende da BP-15 | Nada |
| Execução de comandos | Sim. Sem shell, com prazo, ambiente sem variável com cara de segredo (`Infrastructure/SystemProcessRunner.cs`, `ChildEnvironment.cs`) | Para iniciar o processo do navegador e, depois, a aplicação | Nada | Nada |
| Isolamento e sandbox | **Não existe.** O motor diz isso ao usuário ("processo filho do Spock, sem sandbox") | Nada | Nada | Só o que o navegador dá: perfil temporário por cenário. O relatório diz o que não é isolado |
| MCP (servidor) | Sim, SDK oficial, ferramentas `spock_*` e o padrão prepare/check | O padrão | Nada | Duas ferramentas novas |
| MCP (cliente) | **Não existe** (decisão C-3 aberta) | Não é necessário para esta frente | Nada | Nada |
| Hub de Conexões | Sim: GitHub, Jira, nuvem e modelos. **Bancos não aparecem no Hub** | Critérios de aceite de item sincronizado (`Quality/ItemCriteria.cs`) como fonte de requisito | Nada no início | Nada |
| Banco de dados | Sim, **só leitura**: `database.*`, cofre, quatro drivers, leitor de tabelas, colunas, PK e FK. A guarda é uma expressão regular (`Databases/DatabaseSqlGuard.cs`). O "MCP de banco" é um servidor externo repassado à IDE, que o Spock não vê nem audita | Cadastro, cofre, drivers e leitor de schema | Schema (UNIQUE, CHECK, padrão, identidade, outros schemas); marcação de ambiente; credencial de escrita separada | Executor de operações tipadas, inventário do que foi criado e limpeza (fase T6) |
| Cliente HTTP para APIs | Só clientes de destino fixo | Nada | Nada | Executor governado (fase T7) |
| Guarda de rede (SSRF, IP interno, metadados de nuvem) | **Não existe** em nenhuma linguagem do repositório | Nada | Nada | Guarda de escopo de rede, compartilhada por navegador e API |
| Modelos e provedores | Sim, no modo Chave (`Models/ModelGateway.cs`, `ModelBroker.cs`), com finalidades, orçamento e redação. O modo Sessão existe pelo MCP. Não há modo CLI | Finalidades `plan` e `judge`; o proxy por execução | Nada | Nada |
| Evals e juízes | Sim. Juízes determinísticos por critério, juiz por modelo conferido, datasets e histórico (`Quality/ReviewJudges.cs`, `intelligence/evaluations/`) | O padrão critério por critério e a regra de veredito | Nada | Juiz de cenário e um conjunto de avaliação próprio (fase T7) |
| Persistência, checkpoints e recuperação | Sim, em arquivos atômicos na pasta de dados; diário antes e depois de cada operação; eventos com sequência; recuperação na subida (`Execution/`, `Workflows/WorkflowRecovery.cs`) | Tudo, com um tipo de execução novo | Marca de passo não idempotente no diário | Armazenamento da avaliação |
| Auditoria | Sim (`audit.ndjson`, `Audit/AuditActions.cs`). **Sem autor**, até a DD-2 | Como está | Ações novas | Nada |
| Redação de segredos | Sim, por padrão de texto (`Core/Policy/SecretScanner.cs`) | Como está | **Redação por valor** (os segredos da sessão), que não existe | Nada |
| Cofre de segredos | Sim (DPAPI, Keychain, Secret Service) | **Não usar** para a credencial de teste | Nada | Segredo só em memória, por avaliação |
| Automação de navegador | **Não existe.** `scripts/a11y-cdp` é ferramenta de desenvolvimento; o Playwright só é detectado nos projetos do usuário | Nada | Nada | Porta no motor e adaptador (seção 5) |
| Evidências e retenção | **Não existe** pasta de evidências; há podas pontuais (100 revisões, 200 registros do Boot) | O padrão de poda | Nada | Armazenamento de evidências com retenção |
| Relatório em Markdown | Renderizadores pontuais (`Workflows/DecisionRecordRenderer.cs`, `Analysis/ArchitectureAnalysisDocuments.cs`) | O padrão | Nada | Renderizador do relatório |
| Interface | `WizardSteps`, `followRun`, tela de Execução com etapas e evidências, `Workspace`, campos de segredo que se limpam após o envio | Tudo | Promover Qualidade a área; a revisão é síncrona e não serve de modelo de acompanhamento | Feature nova |
| Perfis de usuário | **Não existem** (DD-2 aberta) | O glossário `Term` | Nada | Um nível de detalhe na tela, não um perfil |
| Cobertura e risco | Parcial: aresta teste e arquivo por nome; commits por arquivo e por mês | Como sinal | Nada | Mapa de cobertura e critérios de risco (fase T7) |

## 3. O que fica compartilhado e o que é só da avaliação

**Compartilhado (não se copia):** índice e busca; registro de conhecimento; análise de arquitetura; leitor Git; executor de
processos; diário, eventos e recuperação de execução; aprovação presa a hash; auditoria; redação de segredos; gravidade
(`critical` a `informational`) e confiança (`confirmed`, `heuristic`, `hypothesis`) da revisão; cadastro de bancos.

**Só da avaliação:** ambiente de teste e sua política; plano e cenários; execução no navegador; evidências; juiz de cenário;
relatório; inventário de dados de teste; segredo em memória.

**Novo e compartilhável desde o primeiro dia:** a guarda de escopo de rede (navegador agora, API depois) e a redação por
valor (qualquer fluxo que receba um segredo da pessoa).

## 4. Arquitetura proposta

### 4.1 Onde mora

- **Motor:** `Mariliz.Application/Quality/Assessment/`, dentro do módulo de qualidade que a ADR-0011 criou, com contrato próprio
  (`quality.assessment.v1`) e sem tocar em `quality.review.v1`. Métodos `quality.assessment.*`, que não colidem com
  `quality.review.*`.
- **Portas novas, só onde há infraestrutura a isolar:** automação de navegador, armazenamento da avaliação, armazenamento de
  evidências e, na fase T6, execução de dados de teste. O domínio não conhece Playwright, driver de banco nem modelo.
- **Adaptador de navegador:** fora do executável do motor (seção 5).
- **Inteligência (Python):** um terceiro grafo fixo, `quality.assessment`, com as peças do grafo de engenharia.
- **Interface:** `features/quality-assessment/`, ao lado de `features/quality/`.

### 4.2 Conceitos do domínio

Só os que a primeira versão precisa. `TestExecution` não vira entidade: é a execução que o `RunTracker` já acompanha.

| Conceito | O que é |
| --- | --- |
| Avaliação | Projeto, ambiente, commit e branch lidos do git, estado e etapas. É a raiz do que se guarda |
| Ambiente de teste | Tipo (local, desenvolvimento, homologação, outro autorizado), endereço, origens permitidas e política. Produção não é um tipo |
| Plano | Versão, hash e cenários. A aprovação vale para o hash |
| Cenário | Funcionalidade, prioridade, risco, perfil, pré-condições, passos, o que se espera e se altera dados |
| Passo | Uma ação de um vocabulário fechado (4.4) |
| Resultado | Estado do cenário e de cada passo, com as evidências |
| Evidência | Tipo, arquivo, hash, passo, data |
| Achado | Defeito confirmado, suspeita ou melhoria, com a gravidade e a confiança que a revisão já usa |

### 4.3 O ciclo

1. **Criar.** Projeto e ambiente. O motor lê o git, valida o endereço pela guarda de rede e diz se a aplicação responde.
2. **Credenciais.** A pessoa digita; ficam só na memória do motor (seção 5.2).
3. **Conhecer.** Duas fontes, ambas sem modelo: o que o código diz (índice, extratores novos, arquitetura) e, com
   autorização, o que a aplicação mostra (uma varredura de leitura que só segue links e guarda o retrato de acessibilidade
   de cada tela). O resultado é um mapa com a origem de cada afirmação.
4. **Planejar.** Um modelo propõe o plano: pela sessão da IDE (prepare/check) ou pelo provedor configurado (o grafo). O motor
   **confere o plano sem modelo**: todo cenário tem ao menos uma expectativa verificável, todo passo está no vocabulário, toda
   âncora citada existe, toda origem está permitida, todo cenário que altera dados está marcado.
5. **Revisar e aprovar.** A pessoa remove, acrescenta, reordena e aprova. A aprovação fica presa ao hash do plano.
6. **Executar.** Um cenário por vez, cada um num perfil de navegador novo. O diário registra cada passo antes e depois.
7. **Julgar.** Regra do motor, cenário por cenário (4.5).
8. **Relatar.** `QUALITY-REPORT-AAAA-MM-DD.md`, na pasta de dados. Copiar para o repositório é uma ação da pessoa.
9. **Encerrar.** As credenciais são descartadas e a auditoria registra o fim.

A ordem é a mesma sempre, mas as etapas de dados (T6) e de API (T7) só aparecem quando algum cenário aprovado precisa delas.

### 4.4 Quem dirige o navegador: o motor, com um plano fechado

Esta é a decisão central (QD-5). **O modelo não fica no laço de execução.** Ele propõe um plano; o motor o executa.

- **Vocabulário fechado de passos:** abrir caminho, clicar, preencher, selecionar, marcar, teclar; esperar que algo esteja
  visível, que um texto apareça, que o endereço seja um, que uma requisição responda com um código, que o console não tenha
  erro.
- **Localizador:** papel e nome acessível, rótulo ou identificador de teste. Seletor CSS e posição não são aceitos na primeira
  versão.
- **Ambiguidade bloqueia.** Zero ou mais de um elemento para o localizador encerra o cenário como bloqueado, com o retrato de
  acessibilidade da tela como evidência. O motor não escolhe um dos dois.
- **Segredo por referência.** O passo diz "preencher Senha com a credencial da avaliação"; o valor é resolvido pelo motor na
  hora. O modelo nunca vê o valor.
- **Escrita declarada.** Num cenário que não está marcado como "altera dados", toda requisição que não seja de leitura é
  barrada antes de sair, e o cenário falha por "alteração não declarada".

Por que assim: é o que a ADR-0011 já decidiu ("o motor decide, o modelo propõe"); a execução fica reproduzível e auditável; a
credencial não chega a um modelo; o conteúdo das páginas não vira instrução para ninguém durante a execução; e o teto de
autonomia de hoje (nível 1) é respeitado, porque a pessoa aprova o plano e o motor executa só o aprovado.

O custo, dito com clareza: um plano escrito a partir do código erra nomes de botões e de campos. Por isso a etapa 3 lê a
aplicação aberta antes de planejar, e por isso "bloqueado" é um resultado de primeira classe. O modo em que um modelo olha a
tela e decide o próximo passo é o teste exploratório (fase T7), com escopo de leitura, e só depois de medir este.

### 4.5 O juiz de cenário

Independente por construção: nem o modelo que planejou nem um "executor" que se declara bem-sucedido participam.

| Estado | Critério |
| --- | --- |
| Aprovado | Todos os passos rodaram, todas as expectativas foram atendidas e a evidência de cada uma existe no disco com o hash registrado |
| Reprovado | Uma expectativa não foi atendida, ou houve alteração não declarada |
| Bloqueado | Um passo não pôde ser executado: localizador ambíguo ou ausente, pré-condição não atendida, origem barrada |
| Inconclusivo | A execução foi interrompida, ou a evidência de uma expectativa atendida não está no disco |
| Não executado | Removido pela pessoa, ou a avaliação terminou antes |

"A página abriu" não aprova nada: cenário sem expectativa verificável é recusado na conferência do plano. Um modelo pode
comentar o resultado, como hipótese, e nunca transforma reprovado em aprovado. O resultado geral não é uma nota: é a
contagem por estado, mais os achados.

### 4.6 O conhecimento de qualidade, sem um segundo cérebro

- **O que é do projeto vai para onde já mora.** Rotas, páginas, endpoints e entidades entram no índice pelos extratores novos.
  Regra de negócio encontrada vira **candidato** no registro de conhecimento e só vale depois de aprovada por uma pessoa.
- **O que é de qualidade fica na avaliação e aponta, não copia.** Jornadas, cenários, cobertura e histórico citam o arquivo, o
  símbolo e o id da entrada de conhecimento.
- **Cada afirmação do plano tem uma origem:** código (com arquivo e trecho), documento, observado na aplicação (com a tela),
  inferência (com a âncora que a sustenta) ou hipótese (sem âncora). As três primeiras são fato; as duas últimas aparecem como
  tal na revisão do plano e no relatório. "Hipótese" e "observado" são novas e são locais ao plano: o registro de conhecimento
  não muda de vocabulário.

## 5. Segurança e governança

### 5.1 O que foi medido sobre o navegador

Experimento de 2026-12-07, num projeto descartável fora do repositório, com `Microsoft.Playwright` 1.65.2 (.NET 10, Windows),
contra uma página local de login. Uma execução, uma máquina.

| Pergunta | Resultado |
| --- | --- |
| Precisa baixar um navegador? | Não. Abriu o Edge instalado (canal `msedge`), sem download |
| Quanto pesa? | 109 MB na saída do build para uma plataforma: 96 MB do Node embutido e 14 MB do pacote do driver. A biblioteca .NET tem 1 MB |
| A senha fica no trace? | **Sim**, quando o trace está ligado durante o login. Não, quando é ligado depois |
| A máscara de captura funciona? | Sim: o campo de senha saiu coberto. O e-mail ao lado saiu legível |
| Localizador ambíguo? | Erro explícito ("resolved to 2 elements"), sem clicar |
| Dá para barrar origem fora da lista? | Sim. Barrou a origem de teste e também um script que o antivírus da máquina injeta em toda página |
| Dá para barrar escrita não declarada? | Sim. O envio do formulário foi abortado e não chegou ao servidor |

Licenças vistas nos arquivos do pacote: MIT (biblioteca .NET), Apache-2.0 (driver) e a licença do Node. Ainda **sem análise de
conformidade** em `docs/compliance`.

Não medido: Linux e macOS, Firefox e WebKit, uma aplicação de página única real, login por provedor externo, tempo de
partida, e o tamanho num motor publicado como executável único.

**Consequências para o desenho:**

- 109 MB por plataforma não cabem no instalador (o Python inteiro tem teto de 40 MB e as dependências, de 30 MB). O adaptador
  fica **fora do executável do motor**, como componente opcional, obtido sob demanda com consentimento, no molde das
  ferramentas de infraestrutura (`Iac/IacDistributionPolicy.cs`). Como obter (QD-6) pede uma segunda medição.
- **Trace, vídeo e captura ficam desligados durante os passos de autenticação.** Não é configuração: o executor não tem como
  ligá-los nesses passos. O trace fica desligado por padrão no resto e é opção por avaliação.
- **Captura sempre com máscara** nos campos de senha e nos que a pessoa marcar.

### 5.2 Credenciais

- Digitadas num campo que se limpa ao enviar (o padrão de `features/database/hooks/use-connection-form.ts`).
- Guardadas **só na memória do processo do motor**, por avaliação. Nunca no cofre, nunca em arquivo, nunca no projeto, nunca
  no registro de conhecimento, nunca num prompt.
- Apagadas ao concluir, cancelar, expirar (prazo por avaliação) e quando o motor encerra. Depois de uma queda, a avaliação
  volta pedindo a credencial de novo. Não há como recuperá-la.
- **Redação por valor:** o valor de cada segredo da avaliação é registrado num redator que passa por logs, console capturado,
  requisições e respostas, retratos de acessibilidade, eventos e relatório, antes de qualquer gravação. Soma-se à redação por
  padrão que já existe.
- Cookies e o estado de sessão do navegador ficam em memória e morrem com o perfil temporário.
- O caminho do segredo (interface, host, motor) é o mesmo que a senha de banco e a chave de modelo já percorrem.
  **Conferido na fase T1:** o host não registra os parâmetros de nenhum pedido (`engine/rpc.rs` não tem registro de
  diagnóstico), o motor não os escreve em lugar nenhum e o relator de erros recebe só a exceção, que nunca carrega o valor.
- **Só a senha é trocada pelo redator.** O usuário de teste também fica só na memória e o motor não o grava, mas ele costuma
  ser uma palavra comum ("admin"), e trocá-lo em toda evidência destruiria o texto ao redor. Uma senha com menos de quatro
  caracteres é recusada pelo mesmo motivo: não há como escondê-la sem apagar o resto.

**LGPD.** Não guardar a senha não é conformidade. O que este desenho trata: finalidade (só a avaliação autorizada),
minimização (máscara, redação, captura só no que o cenário pede), retenção (5.4) e eliminação (apagar a avaliação apaga as
evidências). O que ele não resolve: capturas de um ambiente de homologação podem conter dados pessoais reais; quem decide se
aquele ambiente pode ser fotografado é quem controla os dados. A tela diz isso antes de a pessoa autorizar, e
[transparencia-de-dados.md](../transparencia-de-dados.md) ganha uma seção.

### 5.3 Política por ambiente e guarda de rede

| | Local | Desenvolvimento e homologação | Produção |
| --- | --- | --- | --- |
| Destinos permitidos | A aplicação precisa estar no próprio computador; além dela, só as origens que a pessoa listou | Só as origens que a pessoa listou; o próprio computador é barrado | Não existe como opção |
| Endereço da rede interna | Barrado, salvo origem listada e rede interna autorizada pela pessoa | Barrado, salvo origem listada e rede interna autorizada pela pessoa | |
| Metadados de nuvem e endereços reservados | Sempre barrados, mesmo listados | Sempre barrados, mesmo listados | |
| Redirecionamento | Conferido a cada navegação | Conferido a cada navegação | |
| Cenário que altera dados | Com aprovação do plano | Com aprovação do plano e confirmação por cenário | |
| Subir a aplicação pelo Spock | Fase posterior, com autorização (QD-9) | Não se aplica | |

Negado por padrão: toda requisição do navegador para uma origem fora da lista é abortada, inclusive recursos de terceiros.
A pessoa pode liberar origens só para leitura (fontes, provedor de login).

**Limite conhecido:** a interceptação do navegador vê o endereço, não o IP que o navegador resolve. A fase T1 entregou a
metade do motor: cada nome é resolvido e conferido no motor, os endereços fora da internet pública ficam presos ao registro
da avaliação e uma mudança depois disso é barrada (`NETWORK_ADDRESS_CHANGED`), com teste de religação de DNS. A outra metade
é da fase T2: prender o navegador aos mesmos endereços (regra de resolução do próprio navegador ou proxy local). Enquanto
isso não existir, nenhum ambiente além do local deve ser liberado para navegação.

**Conteúdo não confiável.** Texto de página, de documento e do projeto é dado. Na execução nenhum modelo o lê. No
planejamento, o que vem da aplicação vai marcado como não confiável (o campo `untrusted` que o MCP já usa) e a conferência do
plano é do motor: um plano que peça origem fora da lista, passo fora do vocabulário ou segredo em texto é recusado, venha a
instrução de onde vier.

**Limites de execução:** prazo por passo, por cenário e por avaliação; número máximo de cenários e de passos; tamanho máximo
de evidência. Todos com padrão no código e mostrados na tela.

**Sem sandbox.** O navegador é um processo filho com perfil temporário. Não há isolamento de rede nem de sistema além da
guarda acima, e o relatório diz isso, como a revisão já diz das verificações do projeto.

### 5.4 Evidências, armazenamento e retenção

- `<pasta de dados>/projects/<id>/assessments/<avaliação>/`: a avaliação, o plano, os eventos, as evidências e o relatório.
  Nada no repositório do usuário sem ação da pessoa.
- Cada evidência tem hash e o vínculo a avaliação, cenário, passo, data, ambiente e commit.
- Retenção com padrão proposto de 20 avaliações por projeto e um teto de tamanho, configuráveis; a poda apaga a avaliação
  inteira. Apagar à mão está na tela.
- Vídeo fica fora da primeira versão: não tem máscara.

### 5.5 Dados de teste (fase T6)

O que o pedido chama de "reutilizar o MCP de banco" não é possível como está escrito: o servidor de banco das IDEs é um
programa externo que o Spock inicia e não enxerga. O que se reutiliza é o cadastro de conexões do motor.

- **Primeira escolha: criar o dado pela própria aplicação**, como passos de preparação do cenário. As regras de negócio valem,
  e nenhuma permissão nova de banco é necessária.
- **Escrita direta no banco**, quando a primeira não der: sem SQL livre. O plano de dados é uma lista de operações tipadas
  (inserir linha em tabela com valores), que o motor valida contra o schema lido e transforma em comandos parametrizados.
- Só em conexão que a pessoa marcou como de teste, com credencial de escrita separada da de leitura.
- **Inventário:** cada linha criada é registrada (tabela e chave). A limpeza apaga só o que está no inventário, na ordem
  inversa, e nunca outra linha.
- **Isolamento dito como é:** a aplicação usa outra conexão, então uma transação do Spock não isola nada. O que isola é banco,
  schema ou tenant de teste e identificadores exclusivos. Se nada disso existir, a tela diz antes de executar.
- Isso amplia a DD-10, que hoje vai até "consulta livre de leitura". É decisão do dono (QD-8).

## 6. Os "agentes" do pedido, mapeados para o que o Spock é

O Spock não tem um runtime multiagente e o Harness não é um orquestrador. Construir os dois para esta frente seria a
duplicação que o pedido proíbe. Cada papel do pedido vira uma responsabilidade única com contrato:

| Papel no pedido | Na proposta |
| --- | --- |
| Project Analyst | Etapa "conhecer": extratores e leitura da aplicação, sem modelo. Um modelo só resume, como proposta |
| Test Planner | Nó de planejamento do grafo (modo Chave) ou a sessão da IDE com prepare/check (modo Sessão) |
| Test Data Agent | Nó de plano de dados, fase T6. O motor valida e executa |
| Browser Testing Agent | **Não é um agente.** É o executor determinístico do motor |
| API Testing Agent | O mesmo executor, com passos de requisição, fase T7 |
| Quality Judge | Regra do motor (4.5). Modelo opcional, só como hipótese |
| Quality Orchestrator | O serviço de avaliação no motor, que pula as etapas que nenhum cenário pede |

## 7. Interface

- **Área "Qualidade"** no menu, com o que tiver dado de verdade em cada fase: Avaliações (nova, em andamento, anteriores) e
  Revisão de código (a tela de hoje, com o endereço atual preservado). Planos, Cobertura, Evidências e Relatórios do pedido
  entram como abas da avaliação e viram itens próprios só quando houver o que listar entre avaliações.
- **Nova avaliação** como fluxo em passos (`WizardSteps`, no molde de `features/configure-project/`): projeto, ambiente,
  endereço e credenciais, escopo, conhecer, revisar o plano, autorizar. Banco e dados só aparecem se um cenário pedir.
- **Acompanhamento** com `followRun` e o molde da tela de Execução: etapa, estado (pendente, em execução, concluída,
  bloqueada, falhou), tempo decorrido, cenário atual, evidências. Sem percentual: progresso só como "3 de 12 cenários".
- **Pausar, cancelar e retomar.** Pausa entre cenários. Retomar segue do próximo cenário não executado e pede a credencial de
  novo; um cenário que altera dados e foi interrompido fica inconclusivo e não é repetido sozinho.
- **Perfis:** não existem no Spock. A tela tem dois níveis de detalhe (resumo e técnico) sobre o mesmo relatório; a evidência
  técnica está sempre a um clique.
- **Painel:** só contagens que saem do armazenamento (avaliações, cenários por estado, achados por gravidade). Tendência,
  cobertura e risco só depois de terem definição escrita (fase T7).

## 8. Fases

Uma fase por PR ou por poucos PRs, cada uma com o seu aceite. A numeração segue as fases do pedido; a ordem de risco foi
ajustada: o navegador e a guarda de rede vêm antes do planejamento, porque são a maior incerteza técnica.

| Fase | Entrega | Aceite | Depende de |
| --- | --- | --- | --- |
| **T0** Diagnóstico | Este documento, a ADR-0015 e a medição do navegador | O dono responde a seção 9 | Nada |
| **T1** Fundação | Domínio, contrato `quality.assessment.v1`, armazenamento, tipo de execução, ambiente e política, **guarda de rede**, segredo em memória e redação por valor, fichas do Boot | Testes: origem fora da lista, IP interno, redirecionamento e religação de DNS barrados; segredo ausente de tudo o que é gravado; recuperação após queda | QD-4 |
| **T2** Navegador | Porta e adaptador; executor do vocabulário fechado; evidências com máscara; juiz de cenário | Um plano escrito à mão roda contra uma aplicação de exemplo do repositório, com cenário aprovado, reprovado e bloqueado, e a senha não aparece em nenhum arquivo | QD-5, QD-6 |
| **T3** Conhecer | Extratores de rotas, páginas e endpoints (primeiro React Router e ASP.NET); leitura da aplicação aberta; mapa com origem | Medido contra um projeto com gabarito: quantas rotas e telas reais foram achadas | T2 |
| **T4** Planejar | Plano pela sessão (prepare/check) e conferência determinística; revisão e aprovação na tela; área Qualidade | A pessoa revisa, edita e aprova; plano alterado depois da aprovação é recusado | QD-7, QD-10 |
| **T5** Relatar | Relatório Markdown, histórico, painel de contagens | **Os 15 primeiros critérios do pedido, num projeto real autorizado, sem etapa simulada** | QD-11 |
| **T6** Dados de teste | Marcação de ambiente, schema ampliado, plano de dados, inventário e limpeza | Os critérios 16 a 22 do pedido, num banco de teste real. **Entrega feita em 2026-12-08 (seção 8.9); o aceite num banco real segue aberto** | QD-8 |
| **T7** Avançado | Plano pelo provedor (modo Chave), API, regressão pelo diff, exploratório, acessibilidade, regressão visual, mapa de cobertura, risco, evals dos próprios agentes | Um por vez, cada um com medição | Chave oficial, BP-15 em parte |

Em relação ao pedido: o relatório (fase 6 de lá) sobe para antes dos dados de teste (fase 5 de lá), porque o primeiro fluxo
completo não precisa de escrita em banco e a escrita é a parte de maior risco.

### 8.1 Fase T1: o que foi entregue (2026-12-08)

A fundação existe no motor, com teste, e **não tem tela**: nenhuma parte dela foi vista no aplicativo. O que ela faz hoje é
criar uma avaliação para um ambiente autorizado, conferir se a aplicação responde e guardar a credencial de teste na
memória. Não abre navegador, não planeja e não executa cenário.

| Peça | Onde | O que faz |
| --- | --- | --- |
| Classificação de endereço | `Mariliz.Core/Policy/AddressGuard.cs` | Diz se um IP é público, do próprio computador, da rede interna, link-local, de metadados de nuvem ou reservado. Um IPv4 dentro de um IPv6 (mapeado, compatível, NAT64, 6to4) vale pela classe dele; túnel que não dá para conferir (Teredo, tradução de uso local) nunca passa; a zona do IPv6 é ignorada |
| Guarda de rede | `Mariliz.Application/Network/` | `NetworkScope` (origens permitidas, origens só de leitura, endereços fixados) e `NetworkScopeGuard`. É compartilhada: não conhece a qualidade |
| Redação por valor | `Mariliz.Core/Policy/ValueRedactor.cs` | Troca a senha em qualquer mistura das formas em que ela viaja (percentual, `+`, `\uXXXX`, entidade HTML), o Base64 dela e o do par `usuário:senha` da autenticação básica |
| Domínio e contrato | `Mariliz.Application/Quality/Assessment/` | `quality.assessment.v1`: ambiente, versão do código, conferência, as oito etapas e as limitações |
| Política do ambiente | `EnvironmentPolicy` | Recusa produção, endereço inválido e origem fora da regra, antes de qualquer conexão |
| Conferência do ambiente | `EnvironmentChecker` | Lê só os cabeçalhos da aplicação, segue até cinco redirecionamentos conferindo cada um, em no máximo 45 s |
| Credenciais | `AssessmentSecrets` | Só na memória do processo, por avaliação, com prazo de 4 horas e um alarme que as tira da memória no vencimento |
| Armazenamento | `Mariliz.Infrastructure/FileAssessmentStore.cs` | Uma pasta por avaliação; as 20 mais recentes por projeto ficam |
| Sonda e resolução | `HttpEnvironmentProbe`, `SystemHostResolver` | A conexão vai ao IP conferido, sem proxy, sem cookie, sem seguir redirecionamento e sem ler o corpo; o TLS nunca é desligado |
| Protocolo | `quality.assessment.*` (oito métodos) | Só a interface chama: fora do catálogo do Boot e do MCP, para nenhum agente criar ou ampliar um ambiente |
| Auditoria | seis ações `quality.assessment_*` | Identificadores e contagens; nem endereço, nem usuário, nem senha |

**O que é recusado, e com que código.**

| Situação | Código |
| --- | --- |
| Ambiente de produção | `ASSESSMENT_PRODUCTION_NOT_SUPPORTED` |
| Esquema que não é http nem https (inclusive em redirecionamento) | `NETWORK_SCHEME_DENIED` |
| Origem fora da lista (inclusive em redirecionamento) | `NETWORK_ORIGIN_DENIED` |
| Escrita em origem liberada só para leitura | `NETWORK_ORIGIN_READ_ONLY` |
| Serviço de metadados de nuvem, pelo nome ou pelo endereço | `NETWORK_METADATA_DENIED` |
| Endereço link-local ou reservado | `NETWORK_ADDRESS_DENIED` |
| O próprio computador fora do ambiente local | `NETWORK_LOOPBACK_DENIED` |
| Ambiente local apontando para fora do computador | `NETWORK_NOT_LOCAL` |
| Rede interna sem a autorização explícita | `NETWORK_PRIVATE_DENIED` |
| Nome que mudou depois de conferido: interno para outro interno, interno ou local para público, público para interno | `NETWORK_ADDRESS_CHANGED` |
| Redirecionamento com usuário e senha no endereço (e o que se grava do destino não os leva) | `NETWORK_URL_CREDENTIALS` |
| Nome que não resolve | `NETWORK_HOST_UNRESOLVED` |
| Senha com menos de quatro caracteres | `ASSESSMENT_SECRET_TOO_SHORT` |

Uma recusa de regra não grava nada e não abre conexão. Uma aplicação que não responde, responde com erro do servidor ou
redireciona para fora do ambiente deixa a avaliação gravada, com a etapa do ambiente bloqueada e o motivo.

**Aceite da fase (testes do motor).** A suíte do motor passou inteira em 2026-12-08: 3990 aprovados, 0 falhas e 50 ignorados (os que pedem chave de modelo ou ferramenta externa); 171 desses testes são desta fase. O teste que compara a lista de métodos da interface com a do host e a checagem de tipos da interface também passaram.

- Origem fora da lista, IP interno, metadados e redirecionamento barrados: `NetworkScopeGuardTests`, `AddressGuardTests` e
  `QualityAssessmentTests`, mais `EnvironmentProbeTests` com a sonda de verdade contra um servidor neste computador (uma
  aplicação local que redireciona para `169.254.169.254` é barrada sem nenhuma conexão para fora).
- Religação de DNS: o nome conferido num endereço interno passa a apontar para outro e a conferência seguinte é bloqueada,
  sem conexão.
- Segredo ausente de tudo o que é gravado: a senha e o usuário não aparecem em nenhum arquivo do projeto nem da pasta de
  dados, em nenhuma resposta do protocolo e em nenhum registro de auditoria; o objeto de credenciais não se imprime.
- Recuperação após queda: com uma memória nova (motor reiniciado), a avaliação continua legível, a credencial não existe
  mais e a conferência pode ser repetida.

**Revisão independente.** Antes de fechar a fase, a guarda, o redator e o serviço passaram por uma segunda leitura feita só
para procurar defeito, sem acesso ao raciocínio de quem escreveu. Ela achou oito, que os testes da primeira versão não
pegavam, e todos foram corrigidos com teste próprio:

| Defeito encontrado | Correção |
| --- | --- |
| O destino de um redirecionamento era gravado com o usuário e a senha que viessem nele | O que se grava de qualquer endereço não leva usuário, senha, consulta nem fragmento |
| Um IPv6 com zona (`fd00:ec2::254%1`) escapava da lista de metadados | A classificação é pelos bytes do endereço, sem a zona |
| IPv4 dentro de 6to4, Teredo, tradução de uso local e SIIT passava por público | 6to4 e SIIT valem pelo IPv4 de dentro; Teredo e tradução de uso local nunca passam |
| Faltavam endereços de credenciais de nuvem (agente da AWS em IPv6, WireServer do Azure) | A faixa inteira `fd00:ec2::/32`, `169.254.170.23` e `168.63.129.16` são metadados |
| Um nome local ou interno podia passar a apontar para um endereço público depois de conferido | A fixação guarda também se o nome era público; local e interno não viram público |
| Um loopback embutido num IPv6 de tradução contava como "este computador" | Vale como reservado: o pacote sairia pela rota de tradução |
| Uma conferência em curso regravava como aberta uma avaliação cancelada ou apagada no meio | Ler, mudar e gravar é uma operação só; a conferência atrasada é recusada |
| O redator não pegava a senha codificada pelo formulário do navegador, por `encodeURIComponent`, com hexadecimal minúsculo no JSON nem o par da autenticação básica | Casamento caractere a caractere em qualquer mistura de codificações, sem retrocesso (tempo linear) |

Entraram junto: o id da avaliação não aceita mais quebra de linha no fim; um registro ilegível pode ser apagado (com a
credencial que estivesse na memória); um registro que não diz o próprio projeto ou está sem a fixação é recusado; um nome
que não foi conferido é negado num escopo já fixado; a resolução de nomes na criação tem prazo de 15 s.

**O que mudou em relação ao que a tabela acima previa para a T1.**

- **As fichas do Boot ficaram para a T4.** Uma ficha aponta para uma tela, e a tela da avaliação é da T4; uma ficha sem
  destino seria uma capacidade anunciada que não leva a lugar nenhum.
- **O tipo de execução ficou para a T2.** Na T1 nada roda em segundo plano: a conferência do ambiente responde no próprio
  pedido. O tipo de execução nasce com o executor.
- **O ambiente local aceita outras origens listadas pela pessoa** (uma API em outra porta, um provedor de login), em vez de
  só o próprio computador. A aplicação em teste continua obrigada a estar no próprio computador.
- **A rede interna pede uma autorização própria**, além de a origem estar na lista, e os metadados de nuvem não passam nem
  listados. É mais restrito que a proposta.
- **O endereço da aplicação não aceita consulta nem fragmento**, porque ele é gravado e mostrado, e é ali que um token
  costuma viajar.
- **O teto de tamanho da retenção ficou para a T2**, quando houver evidência ocupando espaço. A regra das 20 avaliações já vale.

**Limites da T1, sem rodeio.**

- Sem navegador, a guarda protege só a conferência feita pelo motor. O redator existe e é testado, mas ainda não há
  evidência gravada para ele limpar.
- O tipo do ambiente é o que a pessoa declara. O motor não tem como saber que um endereço é de produção; o registro diz isso
  como limitação em todo ambiente que não é local.
- O commit registrado é o da pasta do projeto. O motor não confere qual versão está em execução ou publicada.
- O .NET não permite apagar o conteúdo de uma string. Descartar a credencial solta a referência; até o coletor liberar a
  memória, uma cópia do processo ainda a conteria.
- A sonda ignora o proxy do sistema. Um ambiente que só se alcança por proxy aparece como inacessível.
- O sinal de autenticação (redirecionamento para uma tela de entrada, 401, 403) é um indício com critério escrito, não uma
  certeza: uma aplicação pode exigir login sem nenhum deles.
- O prazo de 4 horas da credencial e o limite de 45 s da conferência são padrões do código, ainda sem ajuste na tela.
- O redator não pega a senha dentro de um Base64 maior (um JWT, um corpo inteiro codificado), codificada duas vezes, cifrada
  ou resumida em hash. Na T2 isso pesa: evidência de rede dos passos de autenticação não é gravada, que é a defesa de verdade.
- A pasta de uma avaliação com o registro ilegível fica fora da lista e da poda automática até ser apagada pelo id. Hoje ela
  só tem o registro; quando houver evidência (T2), a poda precisa enxergá-la.
- A lista de endereços de metadados é uma lista: um provedor que publique um endereço novo fora das faixas link-local e
  reservadas só é barrado depois de entrar nela.

### 8.2 Fase T2a: o lado do motor do executor (2026-12-08)

A T2 foi dividida em duas entregas. **A T2a é o lado do motor e não abre navegador nenhum:** ela recebe um plano de testes,
confere, executa por uma porta (`IBrowserDriver`), julga cada cenário por regra e grava evidência sem a senha. Nos testes a
porta é preenchida por um navegador de mentira; no aplicativo ela é preenchida por `UnavailableBrowserDriver`, que diz que o
componente não está instalado e recusa a execução com esse motivo. **Por isso nada desta fase foi validado de ponta a ponta:
o critério de aceite da T2 (plano rodando contra uma aplicação de exemplo, com a senha ausente de todo arquivo) só fecha na
T2b**, com o adaptador de verdade.

| Peça | Onde | O que faz |
| --- | --- | --- |
| Plano e validador | `AssessmentPlan.cs`, `PlanValidator.cs` | Contrato `quality.plan.v1` e conferência determinística. Devolve todos os problemas de uma vez. O hash (SHA-256 do plano normalizado) é a identidade do que foi aprovado |
| Vocabulário fechado | `StepKinds`, `LocatorKinds` | `open`, `click`, `fill`, `press`, `select`, `check`, `wait_visible`, `wait_text`, `wait_url`, `wait_response`, `console_clean`. Localizador só por papel, rótulo ou identificador de teste (sem CSS, sem XPath, sem JavaScript) |
| Contratos da execução | `ExecutionContracts.cs` | Estados de cenário (`passed`, `failed`, `blocked`, `inconclusive`, `not_run`) e de passo, códigos de motivo e `quality.execution.v1` |
| Porta do navegador | `BrowserPorts.cs` | `IBrowserDriver`, `IBrowserSession`, `IBrowserScenario`. Recebe os endereços que a guarda conferiu, um conjunto fechado de passos e a lista de escritas declaradas |
| Executor | `ScenarioExecutor.cs` | Reconfere a guarda por origem no começo, abre uma sessão com os endereços fixados, roda cada cenário com orçamento próprio, resolve a credencial só no instante do passo, redige tudo o que grava, e grava o resultado depois de cada cenário |
| Juiz | `ScenarioJudge.cs` | Regra do motor, sem modelo. O primeiro passo que não deu certo decide; uma expectativa só vale com o arquivo de evidência no disco e o SHA-256 registrado |
| Serviço da execução | `AssessmentExecutionService.cs` | Registra o plano, só roda o plano cujo hash foi aprovado, uma execução por projeto, em segundo plano, no histórico como tipo `assessment` com um passo por cenário. Solta a credencial no fim, de qualquer jeito que termine |
| Armazenamento | `FileAssessmentStore.cs` | `plan.json`, `execution.json` e `evidence/<cenário>/NN-snapshot.txt` dentro da pasta da avaliação; um plano mexido à mão não confere com o hash e não roda; a avaliação apagada no meio não renasce |
| Recuperação | `AssessmentRecovery.cs` | Na partida do motor, a execução que ficou "em andamento" vira falha `ENGINE_RESTARTED`, o cenário em curso fica inconclusivo e os seguintes, não executados |
| Protocolo | `quality.assessment.plan.set`, `plan.get`, `run`, `execution` | Só a interface chama; fora do catálogo do Boot e do MCP |

**Como o juiz decide.**

| Situação | Estado do cenário |
| --- | --- |
| Todos os passos feitos e a evidência de cada expectativa íntegra no disco | `passed` |
| Uma expectativa não se cumpriu, ou a aplicação tentou uma escrita não declarada | `failed` |
| Localizador ambíguo (o motor não escolhe um dos elementos), credencial ausente, escrita em ambiente não local sem confirmação, requisição barrada para uma origem fora da lista | `blocked` |
| Cancelamento, prazo, queda do navegador, passos que não rodaram, ou expectativa atendida sem evidência íntegra | `inconclusive` |
| Execução interrompida antes de chegar ao cenário | `not_run` |

Uma falha anterior à interrupção continua sendo falha. A execução termina como concluída, concluída com limitações (qualquer
cenário bloqueado, inconclusivo ou não executado), cancelada ou com falha. Não há percentual de progresso nem pontuação: só
as contagens por estado.

**Escritas.** Um cenário que faz POST, PUT, PATCH ou DELETE precisa declará-lo (`writes`, com método e caminho). O adaptador
barra qualquer outra escrita antes de ela sair, e a tentativa reprova o cenário. Fora do ambiente local, o cenário que
escreve ainda precisa de confirmação por cenário no pedido de execução; sem ela fica bloqueado. A declaração é por cenário,
e não global, porque um `POST` pode ser uma leitura (uma busca), e a regra tem de poder dizer isso sem liberar tudo.

**Segredo.** O plano guarda só a referência (`username`, `password`); o valor vem da memória no instante do passo e o passo
carrega a marca de sensível. Passo de autenticação não gera evidência. Todo retrato de tela e todo detalhe de passo passam
pelo redator antes de serem gravados. Um plano que traga a senha em texto (ou um campo que pareça segredo preenchido com valor
literal) é recusado, e um plano aprovado antes de a senha ser informada é conferido de novo na hora de rodar.

**Limites padrão** (`ExecutionLimits`): 10 s por passo, 2 min por cenário, 15 min por execução, 20 MB de evidência e 200 mil
caracteres por retrato. Evidência que não cabe não é gravada e o cenário fica inconclusivo, nunca aprovado. São padrões do
código, ainda sem ajuste na tela.

**Decisões desta entrega, e o que mudou.**

- **A evidência é só texto (o retrato de acessibilidade da tela).** Captura de imagem e vídeo ficam para a T2b ou depois,
  porque exigem máscara na imagem e a senha digitada pode aparecer nela.
- **O adaptador de verdade, a aquisição sob demanda do componente de navegador, o processo auxiliar e a aplicação de exemplo
  são a T2b.** Até lá, `UnavailableBrowserDriver` ocupa a porta e a execução recusa com `ASSESSMENT_BROWSER_UNAVAILABLE`.
  Nenhuma execução é simulada.
- **O que o adaptador terá de garantir, e a porta já exige:** resolver os nomes só pelos endereços entregues (nada de DNS
  próprio), sem proxy, sem service worker, barrar origem, método e WebSocket fora do escopo, devolver o retrato sem rodar o
  conteúdo da página como instrução, e honrar o cancelamento. O contrato está nos comentários de `BrowserPorts.cs`.

**Revisão independente da T2a.** Uma segunda leitura, só para procurar defeito, achou onze problemas de peso médio ou alto e
alguns menores. Foram todos corrigidos, com teste, exceto dois que ficaram sem teste próprio: a poda que pula avaliação em
execução e a vaga do diário (precisam de uma falha de disco simulada):

| Defeito encontrado | Correção |
| --- | --- |
| Expectativa vazia (`wait_text` com espaços) e cenário sem `open` aprovavam em qualquer página | Texto não pode ser vazio e o primeiro passo é `open` |
| Escrita não declarada disparada depois do último passo nunca era vista | O executor lê as violações de novo depois do último passo, antes do juiz |
| O redator e a senha vinham de duas leituras da memória, e podiam divergir | O redator nasce da mesma leitura da credencial |
| Descartar a credencial no meio da execução não impedia os passos seguintes de digitá-la | A senha é buscada na memória a cada passo sensível; descartada, o passo bloqueia com `CREDENTIALS_MISSING` |
| A credencial só saía da memória depois de o navegador fechar, e o fechamento não tinha prazo | Sai assim que o último passo termina; fechar o navegador e o contexto tem prazo de 5 s |
| Observações e códigos devolvidos pelo adaptador eram gravados sem redação nem formato | Observação passa pelo redator e tem tamanho limitado; código só vale no formato fechado (`[A-Z][A-Z0-9_]*`), senão vira `STEP_ERROR` |
| A senha podia entrar no `plan.json` pelo nome do localizador ou pelo caminho de uma escrita | O mesmo conferidor vale para eles |
| Trocar o plano ou a poda apagarem a avaliação com execução em curso | `plan.set` recusa com execução em curso e a poda pula a avaliação em execução |
| Falha ao gravar o diário deixava o projeto com a vaga de execução ocupada | A vaga é liberada e o erro sobe |
| Um cancelamento que não era do motor derrubava a execução inteira | Vira falha do navegador naquele cenário; os outros rodam |
| A execução usava o plano gravado, sem normalizar | O motor confere de novo e só roda se o plano normalizado tiver o hash aprovado |

Menores corrigidos: cenário reprovado deixa a execução como "concluída com limitações"; o início da execução registra o tipo
do ambiente e os cenários confirmados; id de cenário que é nome de dispositivo do Windows (`con`, `nul`, `com1`...) e título
com caractere de controle são recusados; caminho só aceita ASCII visível; o limite de tamanho do retrato passa ao adaptador.

**Não corrigido, e dito aqui:** (1) o juiz confere que a evidência existe com o hash que o próprio motor gravou, mas não que o
texto esperado aparece nela; isso depende de o adaptador dizer a verdade sobre o passo. (2) A "aprovação" do plano é o hash
que a interface devolve; não há um segundo fator fora de banda. Isso vale porque só a interface fala esse protocolo (fora
do Boot e do MCP) e deve continuar valendo.

**O que a revisão apontou para o adaptador (T2b):** localizador sempre como dado (`getByRole`, `getByLabel`, `getByTestId`),
nunca seletor montado; `open` com resposta de erro ou falha de rede não pode voltar como feito; a fixação de nomes não
barra IP literal, `ws`, `file:` nem redirecionamento, então a interceptação precisa validar cada requisição e cada salto;
só GET, HEAD e preflight são leitura; sem trace, vídeo, HAR nem o registro de chamadas do Playwright (ele traz o valor
digitado); perfil temporário apagado também na subida após queda; retrato cortado no adaptador e campo de senha mascarado;
o adaptador precisa honrar cancelamento e prazo, porque o corte do motor é cooperativo. Isso está escrito em `BrowserPorts.cs`.

### 8.3 Fase T2b: o navegador de verdade (2026-12-08)

O aceite da T2 foi atendido **no Windows, com o Microsoft Edge instalado, contra a aplicação de exemplo do repositório**:
`AssessmentRealBrowserTests` roda um plano escrito à mão com sete cenários num navegador de verdade e passou.

| Cenário | Resultado | O que prova |
| --- | --- | --- |
| `login` | aprovado | Entrada com a credencial de teste (referências `username` e `password`), espera de URL e de texto, com evidência |
| `pedidos` | aprovado | Espera de elemento, de resposta da API (`GET /api/pedidos` 200), de texto e console limpo |
| `quebrada` | reprovado | A tela não mostra o texto prometido: `EXPECTATION_NOT_MET` |
| `ambigua` | bloqueado | Dois botões "Salvar": `LOCATOR_AMBIGUOUS`, o motor não escolhe um |
| `escreve` | reprovado | A página tentou `POST /api/apagar` sem declarar: `UNDECLARED_WRITE`, e a aplicação **nunca recebeu** a requisição |
| `externo` | bloqueado | A página chamou outra origem: `NETWORK_ORIGIN_DENIED`, e a aplicação não recebeu nada para ela |
| `redireciona` | bloqueado | Redirecionamento para um IP literal fora da lista: a página não abre |

A senha não aparece em nenhum arquivo da pasta de dados, no resultado, nem na auditoria (nem em forma percentual), e a
credencial sai da memória no fim.

| Peça | Onde | O que faz |
| --- | --- | --- |
| Adaptador | `runtime/Mariliz.Browser` | Executável à parte com Microsoft.Playwright 1.65.2 (Apache-2.0). Abre o Edge, ou o Chrome se não houver Edge, sem janela, com `--host-resolver-rules` (cada nome mapeado só para o IP que o motor conferiu, o resto `~NOTFOUND`), `--no-proxy-server`, service workers bloqueados e perfil temporário |
| Filtro de requisições | `PlaywrightAdapter.FilterAsync` | Toda requisição de toda aba passa por esquema, origem, método e escrita declarada; WebSocket só para origem permitida |
| Canal | `BrowserWire.cs`, `ProcessBrowserDriver` | Uma linha JSON por pedido e por resposta no cano do processo. O ambiente herdado passa por `ChildEnvironment`. Cancelar um passo mata o processo, e erros do filho voltam só como código |
| Escolha do driver | `BrowserDriverFactory` | `MARILIZ_BROWSER_ADAPTER` ou `browser/Mariliz.Browser.exe` ao lado do motor; sem eles, `UnavailableBrowserDriver` recusa com o motivo |
| Aplicação de exemplo | `tests/.../Support/SampleApp.cs` | Servidor mínimo local com as telas dos cenários acima; guarda o que recebeu |

**O que descobri ao rodar de verdade.**

- O antivírus deste computador injeta scripts de um domínio dele nas páginas. O filtro os barrou (origem fora da lista), o que
  é o comportamento certo, mas o Chromium registra isso como erro no console. Erro de console causado pelo próprio bloqueio
  (`ERR_BLOCKED_BY_CLIENT`) e o ícone da aba ausente não contam em `console_clean`; sem isso nenhum cenário passaria.
- `--host-resolver-rules` com `MAP * ~NOTFOUND` também impede abrir um IP literal e fecha o redirecionamento para um. Isso
  barra o caminho, mas o passo volta como "a página não abriu" (`STEP_ERROR`), e não com o código de origem negada.
- Uma navegação barrada derruba o passo com erro genérico; o executor agora usa a requisição barrada para explicar o motivo.

**O que a T2b não faz, e limites.**

- **O navegador não vem no instalador** (o driver do Playwright passa de 100 MB por plataforma). Hoje ele é construído com os
  testes ou posto à mão; **não há aquisição sob demanda com consentimento** como a do IaC. Isso fica para uma entrega própria,
  junto com a decisão de onde o executável é hospedado.
- Só foi medido no **Windows com o Edge**. Linux, macOS e o caso do Chrome não foram rodados.
- O Edge ou o Chrome usado é o instalado no computador, com perfil temporário apagado ao fechar. Não há isolamento de rede nem
  de sistema além do filtro de origens e da fixação de nomes.
- Evidência é só o retrato de acessibilidade em texto. Sem captura de tela, vídeo, trace ou HAR (o trace guardaria a senha). A única
  imagem que existe é o quadro da visualização ao vivo (seção 8.11), que não é evidência: fica na memória e nunca é gravada.
- O campo de senha não é mascarado no retrato pelo adaptador; a defesa é a redação por valor e não gerar evidência em passo
  que usa a credencial.
- O corte duro do motor é matar o processo, e o cenário seguinte de uma execução cancelada não roda. O prazo de cada passo é
  do navegador (10 s por padrão).
- A suíte do motor roda o teste real e, sem o executável ou sem o Edge ou o Chrome, o pula dizendo por quê.

### 8.4 Fase T3: conhecer a superfície pelo código (primeira entrega, 2026-12-08)

Esta entrega é o **extrator de rotas, telas e endpoints a partir do código**. Não inclui a leitura da aplicação aberta, nem a
ligação com o índice e com o protocolo, que ficam para a segunda entrega (abaixo).

| Peça | Onde | O que faz |
| --- | --- | --- |
| Extrator | `intelligence/knowledge/surface.py` | Lê os arquivos do projeto como `knowledge.structure` lê: sem modelo e sem executar nada. Devolve itens de tipo tela, redirecionamento, layout e endpoint |
| Origem | cada item | `file`, `line`, a linha escrita (`evidence`) e `origin = code`. O que o código não resolve volta com `resolved = false` e a expressão escrita, nunca um caminho adivinhado |
| Medida | `surface.coverage` | Dado o gabarito (lista de caminhos), diz quantos achou, quais faltaram e quais sobraram, sem olhar a caixa |

**O que ele lê.**

- React Router: rotas em objeto (`createBrowserRouter`, `RouteObject[]`, filhos em `children`, `index: true`, caminho relativo e
  absoluto) e em JSX (`<Route>` aninhado). Constantes de caminho (`paths.pedidos`, objetos aninhados) são resolvidas entre
  arquivos; o mesmo nome com valores diferentes em dois arquivos vira não resolvido. `<Navigate to>` vira redirecionamento com
  destino. A tela aponta o componente e, quando o import leva a um arquivo do projeto (inclusive `import()` sob demanda e o
  alias `@/`), o arquivo.
- ASP.NET: Minimal API (`MapGet`, `MapPost`, `MapPut`, `MapDelete`, `MapPatch`, `MapMethods`, com `MapGroup` encadeado ou
  guardado em variável) e controllers (`[Route]` da classe com `[controller]` e `[action]`, `[HttpGet]` e semelhantes com ou
  sem modelo, modelo absoluto com `/`, `[NonAction]`, só métodos públicos).
- Comentário e texto escrito não geram rota. Arquivo de teste fica de fora (um `createMemoryRouter` de teste não é tela).

**Medição.**

| Alvo | Gabarito | Resultado |
| --- | --- | --- |
| Telas do próprio aplicativo (`desktop/ui`), React Router com caminhos vindos de `shared/routing` | 38 caminhos (as 37 chaves de `paths.ts` mais o padrão da execução), escritos à mão a partir do menu e da tela de cada uma | 38 de 38 achados, nenhum a mais, nenhum não resolvido (inclui 2 redirecionamentos e o índice `/`) |
| Fixtures de React Router (objeto e JSX) e de ASP.NET (Minimal API e controller) | O que cada fixture declara | Todos achados; os casos de recusa (comentário, texto, teste, caminho montado em tempo de execução) não viram item |

`SpockMeasurementTests` roda a medição do aplicativo na suíte, então uma rota nova que o extrator não entende reprova o teste.

**Limites, ditos claramente.**

- **ASP.NET só foi exercitado com fixtures escritas por mim.** O Spock não tem API HTTP, então não há projeto real com gabarito
  para o lado .NET. A medição de ASP.NET num projeto real é pendência, e vale até o dono indicar o projeto (QD-11).
- Não lê rota por arquivo (Next.js, Remix), rota por convenção (`MapControllerRoute`), `[Route]` em interface, versão de API por
  pacote, nem rota registrada por reflexão. Esses casos ficam fora do mapa e só a medição num projeto real mostra o quanto.
- Um grupo da Minimal API recebido por parâmetro (`this RouteGroupBuilder grupo`) tem o prefixo no chamador, que pode estar
  em outro arquivo. O item sai com `partial = true` em vez de ganhar um prefixo inventado.
- Rota declarada por uma função que monta o caminho (`join(a, b)`, modelo com `${}`) é não resolvida. Texto de JSX com
  apóstrofo e expressão regular com aspas podem enganar a leitura de strings, como em `knowledge.structure`.
- As regras de negócio continuam fora do mapa (só entram como candidatas depois de aprovação humana, seção 4.6).

### 8.5 Fase T3: ligar ao motor e ler a aplicação aberta (segunda entrega, 2026-12-08)

O extrator passa a ser chamado pelo motor, e a aplicação aberta é lida só por leitura. As duas fontes ficam no mesmo mapa, cada
item com a sua origem (`code` ou `observed`); um item nunca mistura as duas.

| Peça | Onde | O que faz |
| --- | --- | --- |
| Leitura do código | `AssessmentSurfaceService.ScanAsync`, rota `/v1/knowledge/surface` do Python, contrato `ai.surface.scan.v1` | Os arquivos de TypeScript, JavaScript e C# passam pelas regras de conhecimento do projeto (gitignore, bloqueados, segredo), testes ficam de fora, e o texto vai ao extrator. Teto de 1,5 milhão de caracteres; o que passa dele é contado, não lido |
| Leitura da aplicação aberta | `ObserveAsync`, comando `observe` do adaptador | Abre a página inicial da avaliação, lê título e links (`a[href]`) e segue os do mesmo endereço. Só abre páginas: nenhum clique, nenhuma digitação, nenhuma escrita declarada |
| Cruzamento | `SurfaceComparer` | Confirmadas (declaradas e vistas), declaradas e não vistas, vistas e não declaradas, e não comparáveis (rota com parâmetro ou curinga que nenhuma página vista casou). Compara caminho sem olhar a caixa |
| Gravação | `projects/<id>/assessments/<avaliação>/surface.json` | Um arquivo por avaliação. Ler de novo o código preserva o que a aplicação aberta já mostrou, e vice-versa |
| Protocolo | `quality.assessment.map.scan`, `map.observe` e `map.get` | `scan` e `observe` são lentos (limite de tempo longo); `get` só lê. Cada leitura entra na trilha de auditoria |

**Como a aplicação aberta é lida.**

- Mesma origem da avaliação e mesmo filtro de rede da T2: link para outro endereço é contado (`otherOrigins`) e não seguido;
  `mailto:`, `tel:`, âncora (`#...`) e arquivo de download não são abertos.
- Limites fixos: 25 páginas, 3 níveis a partir da inicial, 100 links por página e 3 minutos. Ao bater no teto de páginas ou de
  tempo, o resultado volta parcial com `truncated = true` e o aviso aparece nos limites do mapa.
- Link que não abre ou responde erro vira `broken_link`, com a página onde foi achado. Redirecionamento vira `redirect` com
  origem e destino.
- Títulos e caminhos passam pelo redator de segredos antes de gravar. O texto da página é dado, nunca instrução.
- Sem navegador instalado, a leitura recusa com o motivo (`BROWSER_UNAVAILABLE`) e não abre nada.

**Verificação.**

| O quê | Resultado |
| --- | --- |
| Testes do motor com o Python de verdade (código) | Mapa, gravação, autorização, cancelamento, exclusão de ignorado, segredo, teste e dependência, e protocolo |
| Testes com navegador de mentira (rastreio) | Só abre páginas e só do mesmo endereço, teto de páginas, teto de níveis, segredo redigido, convivência código e observado, recusa sem navegador, regra do cruzamento |
| Teste com o navegador real (Edge, Windows) | Aplicação de exemplo lida só por leitura: telas, redirecionamento e link quebrado achados, sem escrita |

**Limites, ditos claramente.**

- **Sem login.** Área que pede entrada aparece como a página de entrada. Tela aberta por botão, por formulário ou com parâmetro
  não aparece. Não ver uma rota não prova que ela não funcione.
- **Endpoints só vêm do código.** A aplicação aberta não registra chamadas de API neste mapa.
- **O lado .NET segue só com fixtures** (pendência da seção 8.4, QD-11).
- O navegador real só foi exercitado em Windows com Edge; Linux e macOS seguem como na T2b.
- O navegador não é baixado sob demanda: sem um instalado, a leitura da aplicação aberta recusa.

**Falta.** Aquisição do navegador sob demanda com consentimento, medir o cruzamento contra um projeto real com gabarito (QD-11) e
as telas da fase T4.

### 8.6 Fase T4, primeira entrega: a área Qualidade e as telas da avaliação (2026-12-08)

A T4 foi dividida. **Esta entrega é a interface sobre o que o motor já faz** (T1 e T3): criar a avaliação, informar as
credenciais, ler o mapa do sistema. O plano pela sessão, a revisão e aprovação do plano, a execução e o acompanhamento são a
próxima entrega, e por isso o critério de aceite da T4 (a pessoa revisa, edita e aprova; plano alterado depois da aprovação é
recusado) **ainda não está atendido na tela**. O motor já recusa o plano alterado (T2a); falta a tela que o mostra.

| Peça | Onde | O que faz |
| --- | --- | --- |
| Área Qualidade (QD-10) | `navigation.tsx` | Área própria no menu, entre Projeto e Trabalho, com Avaliações do sistema e Revisão de código. A Revisão de código saiu de Projeto e **manteve o endereço** `/qualidade` |
| Avaliações do sistema | `features/quality-assessment/`, rota `/qualidade/avaliacoes` | Área de trabalho: as avaliações do projeto numa lista e, no centro, o formulário de uma nova ou a avaliação escolhida |
| Nova avaliação | `new-assessment-form.tsx` | Tipo de ambiente (sem produção), endereço, outras origens e origens só de leitura (uma por linha), autorização da rede interna. O motor confere pela guarda de rede e a tela repete o motivo da recusa |
| Resumo | `summary-panel.tsx` | Ambiente e resultado da conferência (com o indício de login dito como indício), versão do código, etapas, o que a avaliação não garante, "Conferir de novo" e apagar com confirmação |
| Credenciais de teste | `summary-panel.tsx` | Usuário e senha vão ao motor e o campo é limpo; a tela só recebe "informadas até" e nunca os valores. Descartar é um botão |
| Mapa do sistema | `map-panel.tsx` | "Ler o código" e "Ler a aplicação aberta"; contagens, cruzamento (as quatro listas, com o aviso de que não ver uma rota não prova que ela não funcione), itens com a origem de cada um e os limites da leitura |
| Schema | `shared/schema/quality-assessment.ts` | Conferido contra respostas do motor de verdade (fixtures `golden`: avaliação, lista, mapa, plano aceito e recusado, execução), que o teste de contrato do motor gera |

**Um defeito do motor apareceu ao gerar os fixtures e foi corrigido:** todo passo de execução saía com
`code = "STEP_ERROR"`, inclusive os que deram certo. Quem lesse o resultado veria erro em passo feito. Agora o código só existe
quando o passo não deu certo, e há teste que o garante.

**Escolhas.**

- Um formulário só, e não o fluxo em passos de `WizardSteps` que a seção 7 prevê: com o plano e a autorização fora desta
  entrega, o fluxo teria dois passos e nenhuma razão de ser. Ele entra quando a tela do plano existir.
- Planos, Execução e Relatório entram como abas da avaliação (seção 7), só quando houver o que mostrar.
- Nada nesta tela executa o sistema: ler a aplicação abre páginas e segue links, sem clicar, sem digitar e sem login.

**Verificação.** Testes de interface com o motor de mentira só no transporte (as respostas são os fixtures do motor): formulário
(endereço vazio recusado antes de falar com o motor, origens uma por linha e sem repetição, recusa do motor mostrada), resumo,
credenciais (a senha nunca aparece, os campos são limpos), conferir de novo, mapa (vazio, ler o código, ler a aplicação aberta,
teto de páginas, sem navegador), apagar com confirmação e desistência, e checagem de acessibilidade (axe). Os testes de
navegação cobrem a área nova e a mudança de endereço da revisão.

**Limites, ditos claramente.**

- **A tela não foi vista ao vivo no aplicativo.** Foi testada só pela suíte de interface. Falta uma rodada com o motor real e o
  aplicativo aberto, que é a verificação que importa para esta entrega.
- O menu e a ajuda foram atualizados. As fichas do Boot entraram na segunda entrega (seção 8.7), quando a tela do plano passou a existir.
- "Ler a aplicação aberta" precisa de um navegador instalado (T2b); sem ele a tela mostra o motivo que o motor dá.

**O que faltava para fechar a T4** (o plano pela sessão, a revisão e aprovação do plano, rodar e acompanhar a execução e as fichas do
Boot) entrou na segunda entrega, na seção 8.7.

### 8.7 Fase T4, segunda entrega: o plano pela sessão, a aprovação e a execução na tela (2026-12-08)

Esta entrega fecha o que a primeira deixou: o agente da IDE escreve o plano, o motor o confere, a pessoa **lê, edita e aprova na
tela**, e só então a execução roda e é acompanhada. O critério de aceite da T4 (a pessoa revisa, edita e aprova; plano alterado
depois da aprovação é recusado) agora está atendido **na tela e no motor**; o que falta é vê-lo ao vivo (abaixo).

| Peça | Onde | O que faz |
| --- | --- | --- |
| Plano pela sessão | `Mcp/AssessmentPlanTools.cs` | `spock_assessment_plan_prepare` entrega o vocabulário fechado, as regras e um exemplo, e diz onde gravar (`.spock/assessment-plan.json`); `spock_assessment_plan_check` confere o arquivo com o **mesmo validador** da tela e devolve cada problema com o caminho do campo. Só leitura, sem modelo, sem abrir a aplicação, sem executar |
| Proposta do projeto | `AssessmentPlanProposals`, `quality.assessment.plan.proposal` | A tela lê o arquivo que o agente gravou, conferido pelo motor. Arquivo fora do formato, com campo desconhecido ou grande demais volta como problema, sem citar o conteúdo |
| Aba Plano | `features/quality-assessment/components/plan-panel.tsx` | Mostra a proposta (com os problemas, se não passa) e o plano guardado; "Usar este plano" o põe no editor. Nada é guardado nem executado até a pessoa salvar |
| Editor | `scenario-editor.tsx`, `step-form.tsx` | Os passos em frases, com os que afirmam algo marcados; remover, subir, descer, acrescentar passo (só o vocabulário do motor), trocar o título, remover cenário. Quem confere é o motor, ao salvar: um plano recusado volta com **todos** os problemas e o rascunho continua como a pessoa o deixou |
| Aprovação | `plan-panel.tsx` | A aprovação vale para a **impressão** (hash) do plano salvo. Havendo alteração não salva, a tela não deixa aprovar. Salvar de novo gera outra impressão e a aprovação some. Se o motor recusa por o plano ter mudado (`ASSESSMENT_PLAN_CHANGED`), a tela mostra o motivo e relê o plano |
| Confirmação de escrita | `plan-panel.tsx` | Cenário que declara escrita (POST, PUT, PATCH, DELETE) só roda se a pessoa o confirmar, por cenário; os que ela não marca ficam sem executar |
| Aba Execução | `execution-panel.tsx` | Acompanha a execução (`followRun`, com releitura por evento e a cada 3 s), mostra o estado de cada cenário decidido pelo motor por regra, o motivo, os passos, as evidências e os limites. "Parar a execução" cancela só a execução, e não a avaliação |
| Fichas do Boot | `Boot/CapabilityCatalog.cs` | Três fichas **de passagem** (abrem a tela): `quality.assess_system`, `quality.plan_system_tests`, `quality.system_map`. Listam só métodos de leitura; nenhum que cria avaliação, informa credencial ou executa entra no Boot, e o teste do motor passou a exigir isso em vez de proibir qualquer método da avaliação |

**Por que o agente não executa.** O plano é uma proposta até a pessoa aprová-lo na tela. Os métodos que criam a avaliação, informam
a credencial e mandam rodar (`quality.assessment.*`) continuam só da interface, fora do MCP e do Boot. O agente escreve, o Spock
confere, a pessoa decide: é o mesmo desenho do plano de modernização e da avaliação de arquitetura.

**O que a aprovação garante e o que não garante.** Garante que o que roda é o plano normalizado cuja impressão a pessoa viu: o motor
recompõe o plano, refaz o hash e recusa se não bate. Não é um segundo fator fora de banda (a seção 8.2 já dizia isso): vale porque
só a interface fala esse protocolo.

**Verificação.**

- Motor: o exemplo do guia do `prepare` passa na conferência (o guia não pode mentir); cada problema do `check` volta com o
  caminho do campo; arquivo com campo desconhecido não vaza o conteúdo; a proposta é o plano normalizado com o hash que a tela
  aprova; ler a proposta não cria avaliação nem execução; os esquemas de saída das duas ferramentas e os fixtures
  (`quality-assessment-plan-proposal*.json`) são gerados pelo motor.
- Interface, com o motor de mentira só no transporte (as respostas são os fixtures do motor): sem plano; plano do agente que o
  motor recusa; usar o plano no editor sem salvar nada; editar (descer, acrescentar, remover) e mandar o plano editado; plano
  recusado com todos os problemas; aprovar presa à impressão e executar; mudar depois de aprovar tira a aprovação; o motor
  recusa por plano alterado e a tela relê; cenário que escreve só vai confirmado; aviso de senha de teste não informada;
  acessibilidade (axe) nas abas Plano e Execução.

**Limites, ditos claramente.**

- **Nada disto foi visto ao vivo no aplicativo com o motor real, o navegador e uma aplicação de verdade.** O que foi provado é a
  suíte do motor (inclusive o executor com navegador real, na T2b, só no Windows com o Edge) e a suíte de interface com o motor
  de mentira. A rodada ponta a ponta pela tela é a verificação que falta.
- Reabrir uma avaliação com a execução rodando mostra o resultado (relido a cada 3 s), mas não oferece "Parar a execução": a tela
  não tem o id da execução que ela não começou.
- O editor não edita o texto dos passos que já existem (só tira, move e acrescenta); para mudar um texto, remove-se o passo e
  acrescenta-se outro. Um plano grande se reescreve melhor pelo agente.
- A aba Execução mostra o resultado e as evidências por contagem, sem abrir o conteúdo delas; o relatório é a aba Relatório da T5 (seção 8.8).

### 8.8 Fase T5: o relatório, o histórico e o painel de contagens (2026-12-08)

A execução passou a deixar um **relatório em Markdown** na pasta da avaliação, a tela passou a mostrá-lo e a lista de avaliações
ganhou um painel com o histórico e as contagens. É a parte da T5 que não depende de um projeto real; o aceite da fase (os critérios
1 a 15 do pedido num projeto real autorizado, sem etapa simulada) continua aberto e depende da QD-11 (abaixo).

| Peça | Onde | O que faz |
| --- | --- | --- |
| Renderizador | `Quality/Assessment/AssessmentReport.cs` | Monta o relatório **só do que o motor gravou**: o registro da avaliação, o plano e o resultado. Não consulta a aplicação nem a memória de credenciais. O mesmo resultado gera sempre o mesmo texto. O que veio do plano ou da página (título, detalhe, motivo) sai numa linha só, com tamanho limitado e sem as marcas do Markdown, para não virar título, tabela, link ou código dentro do relatório |
| Conteúdo | idem | Ambiente e versão do código (commit, ramo, alterações sem commit, ou "não identificada"), plano (impressão), execução (estado, início e fim), veredito em uma frase, contagem por estado, cada cenário com motivo, passos em frases, alterações declaradas e evidências (arquivo, tamanho e hash, sem o conteúdo) e os limites: os da avaliação, os da execução, a falta de isolamento e o destino da senha |
| Quando nasce | `AssessmentExecutionService` | No fim de **toda** execução: a que terminou, a cancelada e a que não chegou a rodar. Na subida do motor, a execução que a queda interrompeu também ganha o relatório (`AssessmentRecovery`). A etapa "Relatar" vira concluída; um plano novo ou uma nova execução a volta para pendente, e a nova execução apaga o relatório da anterior junto com o resultado e as evidências |
| Armazenamento | `FileAssessmentStore` | `report.md` na pasta da avaliação, com o resto. Apagar a avaliação apaga o relatório |
| Protocolo | `quality.assessment.report`, `quality.assessment.history` | O primeiro devolve `{ report }` (markdown, execução, impressão do plano, estado, fim) ou nulo; o segundo devolve `{ history }`. Os dois são leituras do que está gravado, rápidas e só da interface; entram na ficha `quality.assess_system` do Boot como métodos de leitura |
| Histórico | `AssessmentExecutionService.History` | Cada avaliação do projeto (no máximo as 20 que a retenção guarda) com o estado e os totais da última execução e se há relatório. As contagens saem desses mesmos registros: avaliações (abertas, canceladas, executadas) e cenários por estado, somando a última execução de cada uma. Execução em andamento não entra na soma |
| Aba Relatório | `components/report-panel.tsx` | Mostra o texto como o motor o gravou, o estado, o plano e o fim, e copia o Markdown (o mesmo gesto do relatório de Gestão). A tela não refaz nada |
| Painel e histórico | `components/history-panel.tsx` | Item "Painel e histórico" na lista ao lado: contagens, tabela com o resultado da última execução de cada avaliação e "Abrir" para ir à avaliação |

**Sobre o critério 15 do pedido (consulta posterior sem segredo).** O relatório é derivado do resultado gravado e só passa pelo que
já passou pelo redator da execução; a senha nunca esteve nele. O teste do motor roda um cenário em que a página repete a senha e
confere que ela não está no relatório nem em nenhum arquivo sob a pasta de dados. Ler o relatório depois não abre a memória de
credenciais, que a execução já tinha soltado.

**Verificação.**

- Motor: o relatório sai no fim da execução terminada, da cancelada e da que não rodou; não traz a senha nem o usuário; um plano
  novo volta a etapa para pendente; a nova execução apaga o relatório antigo; o histórico conta só o gravado, não conta execução em
  andamento e separa abertas, canceladas e executadas; a queda do motor também deixa relatório; o formato (um título hostil não
  vira cabeçalho, tabela, link nem HTML; o detalhe de passo fica numa linha com as barras verticais escapadas; sem repositório a
  versão do código "não foi identificada"); os fixtures `quality-assessment-report.json` e `quality-assessment-history.json` são
  gerados pelo motor.
- Interface, com o motor de mentira só no transporte: o relatório gravado aparece com o estado e o plano; copiar entrega o
  Markdown do motor; sem relatório a tela diz quando ele nasce; o painel mostra contagens e o resultado de cada avaliação; "Abrir"
  leva à avaliação; sem avaliação o painel diz que não há o que contar; acessibilidade (axe) nas duas telas.

**Limites, ditos claramente.**

- **Nada disto foi visto ao vivo no aplicativo com o motor real e uma aplicação de verdade.** Vale o que a seção 8.7 já diz.
- **A T5 ainda não está aceita.** O critério dela é um projeto real autorizado, sem etapa simulada, e a QD-11 (qual projeto e qual
  ambiente) continua sem resposta do dono.
- **O histórico é por avaliação, uma execução por avaliação.** Executar de novo apaga o resultado, as evidências e o relatório da
  execução anterior (decisão da T2, para o resultado nunca descrever uma execução e as evidências de outra). Quem quer guardar uma
  execução para comparar copia o relatório (Markdown) ou cria outra avaliação. Tendência entre execuções fica para quando houver
  definição escrita (seção 7).
- **Não há "achados por gravidade".** A seção 7 pede isso no painel, mas o juiz ainda não produz achados com gravidade: só estados
  de cenário. O painel mostra só o que existe.
- **A tela mostra o Markdown como texto**, porque o aplicativo não tem um leitor de Markdown. Copiar e abrir noutro lugar é o
  caminho para ver a formatação.
- Exportar para arquivo pela tela e anexar o relatório a um pedido ou a uma entrega ficam para depois.

### 8.9 Fase T6: dados de teste (2026-12-08)

O Spock passou a poder criar linhas num banco que a pessoa marcou como de teste, só por operações tipadas, só com o plano de dados
aprovado e preso a um hash, e a apagar depois **só o que ele mesmo criou**. É a seção 5.5 posta em código. O aceite da fase (os
critérios 16 a 22 do pedido num banco de teste real, dentro de um projeto real) continua aberto: o que foi medido está em
"Verificação", e o que não foi, em "Limites".

| Peça | Onde | O que faz |
| --- | --- | --- |
| Marcar o banco de teste | `Quality/Assessment/Data/TestDataService.cs`, `DatabaseConnectionService.ResolveTarget` | Escolhe uma conexão já cadastrada e a marca como de teste, dizendo o isolamento (banco, schema, tenant ou "compartilhado") e uma nota. Sem a marca, sem isolamento dito ou com engine sem suporte para escrita (hoje MySQL e SQL Server), recusa com código próprio. Trocar de conexão apaga o plano e a credencial de escrita |
| Credencial de escrita | `AssessmentSecrets` (segunda instância) | Usuário e senha **separados** dos de leitura, só na memória do motor. Nunca em arquivo, no registro de conexões, no cofre, na auditoria, no relatório, na resposta ao cliente nem em prompt. A nota digitada pela pessoa é recusada se repetir a senha. A credencial só é solta quando não resta linha a limpar: se a limpeza falhou, ela fica para a pessoa tentar de novo. SQLite (arquivo local) não tem credencial de escrita |
| Schema ampliado | `Data/DataSchema.cs`, `TestDataDatabase` | Lê tabelas, colunas, tipo, se aceita nulo, se tem valor padrão, chave primária, chaves estrangeiras e colunas únicas. A coluna cujo nome parece segredo (senha, token, chave, cartão, documento) é marcada como sensível |
| Plano de dados | `Data/DataPlanValidator.cs`, `Data/DataContracts.cs` | Lista de operações `insert` (id, tabela, campos). O valor é literal ou `ref` a uma coluna de uma operação anterior (é assim que a chave estrangeira se liga). Validado contra o schema: tabela e coluna existentes, não nulo preenchido, tipo, ordem das referências, sem coluna sensível, no máximo 50 operações e 60 campos. **Não existe SQL livre em lugar nenhum**: o motor monta o comando parametrizado |
| Aprovação | `DataApproval`, `AssessmentExecutionService.Start` | O plano de dados tem hash próprio, enviado como `dataPlanHash` junto do plano de testes em `quality.assessment.run`. Hash diferente do gravado, plano alterado no disco depois de aprovado ou isolamento "compartilhado" sem `acceptSharedData` recusa a execução |
| Inventário | `Data/DataInventory.cs`, `FileAssessmentDataStore` | Registro **antes** de escrever (pendente), depois criada ou falhou; na limpeza, apagada, já ausente ou falha. Guarda tabela e chave primária, nunca o valor das colunas. Arquivos `data-target.json`, `data-plan.json` (com o hash conferido na leitura) e `data-inventory.json` na pasta da avaliação |
| Etapa "dados" | `AssessmentExecutionService` | Antes dos cenários cria as linhas do plano na ordem; depois, terminando, cancelando, falhando ou estourando o tempo, apaga as do inventário na ordem inversa, cada uma por chave primária inteira, numa transação, e só se ainda existir. Linha que o inventário não tem nunca é tocada. Chave parcial ou schema que mudou: não apaga e diz |
| Limpeza manual | `quality.assessment.data.cleanup` | Tenta de novo o que ficou (falha de rede, linha referenciada por outra). Uma avaliação com linha ainda a limpar não pode ser removida nem sumida pela retenção (`DATA_CLEANUP_PENDING`) |
| Relatório | `Data/DataReportSection.cs`, `AssessmentReport.cs` | Seção "Dados de teste": conexão, isolamento **como está**, o que foi criado, apagado e o que ainda está no banco, por tabela e chave, sem valor de coluna. Também sai no relatório da execução interrompida pela queda (`AssessmentRecovery`) |
| Auditoria e redação | `ProjectAudit`, `AuditActions` | Marcar, desmarcar, guardar e soltar a credencial, ler o schema, aprovar o plano, criar e apagar linhas: cada um deixa rastro com tabela e contagem, sem valor de coluna e sem a senha. O redator por valor cobre a senha de escrita |
| Protocolo | `ProtocolMethods`, `QualityDataRequestHandler` | Nove métodos `quality.assessment.data.*` (get, target.set, target.clear, credentials.set, credentials.discard, schema, plan.set, plan.clear, cleanup). Schema, plano e limpeza são lentos (falam com o banco, 30 s por comando); os demais são leituras ou gravações locais. Lista espelhada no host Tauri e no cliente da interface |
| Interface | `features/quality-assessment/components/data-*.tsx` | Aba "Dados de teste" na avaliação: marcar o banco e o isolamento, credencial de escrita (campo de senha, sem eco), ler o schema, editar o plano de dados, ver o plano em frases, o inventário e "Apagar as linhas do inventário". A aprovação de dados fica ao lado da aprovação do plano de testes e a execução só liga com as duas |

**Decisões de produto que não estavam escritas e foram tomadas pelo lado conservador** (o dono confirma ou muda, ver
"Pendências"): MySQL e SQL Server não escrevem; coluna com nome de segredo recusa valor; isolamento "compartilhado" exige aceite
explícito a cada execução; a credencial de escrita fica na memória até a limpeza terminar; o plano de dados só nasce na tela
(sem ferramenta MCP); o editor é um texto JSON conferido pelo motor.

**Verificação.**

- **Contra um banco de verdade: SQLite**, um arquivo na pasta do projeto de teste, aberto por fora para conferir o que o motor diz
  ter feito. Criação durante a execução; limpeza ao terminar e ao cancelar no meio; chave estrangeira respeitada na ordem
  inversa (a tabela filha primeiro); falha no meio do plano (coluna única) limpa o que já tinha criado; a limpeza nunca toca linha
  que existia antes nem linha que não está no inventário; linha já ausente vira "ausente"; delete recusado pela chave estrangeira
  fica como falha e a limpeza manual resolve depois; chave parcial no inventário (editado à mão) não apaga nada; o relatório e os
  arquivos não trazem valor de coluna; a queda do motor no meio deixa o relatório dizendo quantas linhas ficaram no banco.
- **Com um dublê do driver de rede** (a única parte sem banco de verdade, ver Limites): a credencial de escrita vem só da memória;
  nem a senha nem o usuário aparecem em arquivo, auditoria, relatório ou resposta; senha curta ou entre aspas é recusada; limpeza
  que falha mantém a credencial; comando que estoura o tempo deixa o item pendente no inventário; duas preparações ao mesmo
  tempo são recusadas; trocar de banco apaga plano e credencial; remover a marca apaga tudo.
- Validação do plano (tabela, coluna, tipo, não nulo, referência fora de ordem, coluna sensível, limites), aprovação presa ao
  hash, plano adulterado no disco, isolamento compartilhado sem aceite, conjunto de métodos lentos, fixtures
  `quality-assessment-data*.json` gerados pelo motor (cinco).
- Interface, com o motor de mentira só no transporte: marcar o banco, credencial sem eco, schema, plano em frases e erros do
  validador, inventário e limpeza, aprovação de dados ligada à execução, acessibilidade (axe).

**Limites, ditos claramente.**

- **Nada disto foi visto ao vivo no aplicativo** com o motor real: vale o que a seção 8.7 já diz.
- **PostgreSQL não foi medido contra um servidor.** Não há binário na máquina e o Docker não estava ativo. O caminho de rede (a
  consulta do schema, `INSERT ... RETURNING`, a tipagem dos parâmetros, a classificação dos erros do Npgsql) é coberto só pelo
  dublê. É o ponto que mais precisa de uma rodada real antes de confiar na fase. Os erros do driver nunca chegam à tela: a
  mensagem do Postgres pode trazer o valor da coluna, então só sai um código fechado (`DATA_*`).
- **MySQL e SQL Server não escrevem.** A recusa diz o caminho alternativo (passo de preparação do cenário pela aplicação).
- **O isolamento é dito, não imposto.** O Spock não consegue provar que o banco marcado é mesmo de teste. A marca é uma
  declaração da pessoa, repetida na tela, na aprovação e no relatório; "compartilhado" é aceito, mas só com aceite explícito.
- **Coluna sensível por nome.** A regra pelo nome pode errar para os dois lados (coluna de segredo com nome neutro passa; coluna
  inofensiva com nome de segredo é recusada). O plano não pode preencher essas colunas, então uma tabela que exige uma senha não
  nula não pode receber linha por este caminho.
- **Só `insert`.** Não há update nem delete no plano; o delete existe só na limpeza, por chave primária inteira. Tabela sem chave
  primária não é aceita.
- **O editor é texto JSON.** Há resumo em frases e o schema ao lado, mas não um formulário guiado.
- **Não há ferramenta MCP nem ficha no Boot para o plano de dados.** O Boot estava sendo alterado por outra fase (T7); a ficha de
  passagem, só com métodos de leitura, fica para depois.
- **A limpeza depende do motor estar de pé.** Se o motor cai depois de criar as linhas, o inventário continua gravado e a tela
  oferece apagar; num banco de rede a pessoa precisa informar de novo a credencial de escrita, porque ela só estava na memória.
- **Limite de uso:** 50 operações e 60 campos por plano; 30 s por comando.

**Pendências com o dono.**

1. Qual banco de teste real usar para o aceite (critérios 16 a 22), e uma rodada com PostgreSQL de verdade antes de dar a fase
   por aceita. É a mesma pergunta aberta da QD-11, agora com banco.
2. Confirmar o lado conservador: MySQL e SQL Server sem escrita; coluna sensível recusada por nome; aceite explícito do
   isolamento compartilhado; credencial de escrita só na memória até a limpeza.
3. A aprovação de dados precisa ser refeita a cada execução, ou vale até o plano mudar? Hoje vale até o plano mudar, mas
   "compartilhado" pede o aceite a cada execução.
4. Querem a ferramenta MCP para a sessão propor o plano de dados e a ficha de passagem no Boot? Entra com a T7, depois que o
   Boot dela estabilizar.
5. Um editor guiado (tabela por tabela, a partir do schema) no lugar do JSON.

### 8.10 Fase T7: o que não depende de chave nem de definição nova (2026-12-08)

Três itens da T7 que o motor decide sozinho, sem modelo e sem chave oficial: **testes de API**, **regressão pelo diff** e
**acessibilidade**. Um por commit, cada um com a sua medição. O que ficou de fora e por quê está no fim desta seção.

#### 8.10.1 Testes de API: o passo `request`

O vocabulário fechado ganhou um passo, `request`: método, caminho a partir da raiz da aplicação, código esperado e, opcionalmente,
autenticação básica, corpo JSON e a **forma** da resposta (caminho e tipo, nunca valor). Roda no **mesmo executor**, sob a **mesma
guarda de rede**, e vale como expectativa (afirma algo).

| Peça | Onde | O que faz |
| --- | --- | --- |
| Vocabulário e validador | `AssessmentPlan.cs`, `PlanValidator.cs` | `request` exige `path`, `method` e `status`; aceita `auth` (só `basic`), `body` e `shape` (até 20 caminhos, tipos `string`, `number`, `boolean`, `object`, `array`, `null`). O caminho é da raiz e pode ter consulta, sem fragmento nem segredo na consulta. Corpo só em método que escreve, uma linha de JSON, só com as marcas `{{username}}` e `{{password}}`, sem segredo literal e sem o valor de credencial por extenso. **Escrita só se declarada** no cenário (`API_WRITE_NOT_DECLARED`). Cenário que começa por `request` é só de API: misturar com passos de tela é recusado (`SCENARIO_API_MIXED`) |
| Compatibilidade do hash | `PlanStep` | Os campos novos são omitidos quando nulos: o texto normalizado e o hash de plano já aprovado não mudam (teste que compara com o texto antigo) |
| Porta e adaptador | `IApiTransport`, `HttpApiTransport` | Um cliente HTTP sem redirecionamento, sem proxy, sem cookies, com a conexão **presa ao endereço que a guarda conferiu** e o TLS nunca desligado. Resposta lida até 1 MiB |
| Execução | `ApiStepRunner.cs`, `ScenarioExecutor` | Confere a origem e cada salto de redirecionamento na guarda (até 3), recusa escrita não declarada antes de enviar, e nunca segue redirecionamento para outra origem nem de escrita. A credencial é resolvida só no passo que a usa e escapada como JSON na substituição. **Plano só de API não abre o navegador**, nem exige que ele esteja instalado |
| Juiz e evidência | `ScenarioJudge.cs`, `ApiStepRunner.Judge` | O estado sai por regra: código diferente, forma diferente (caminho ausente ou tipo errado), corpo que não é JSON, tempo esgotado, recusa de conexão e erro de TLS têm código próprio. A evidência (`NN-api.txt`) é um **resumo**: método, caminho, código, tipo de conteúdo, tamanho e, para a forma, só os tipos. **Nunca o corpo da resposta**, nem em passo com credencial |
| Redação | `ValueRedactor`, `SecretScanner` | A senha, mesmo que a resposta a repita (a aplicação de exemplo tem uma rota que a devolve), não aparece em arquivo, auditoria nem relatório |
| Relatório, guia e tela | `AssessmentReport`, `AssessmentPlanTools`, `step-form.tsx`, `plan-draft.ts` | O passo sai em frase no relatório e na tela; o guia do agente explica o passo. No formulário só se acrescenta chamada de **leitura** (GET e HEAD) e a autenticação básica: corpo, forma e escrita vêm do plano do agente. O esquema da tela aceita os campos novos, para o plano editado não perdê-los |

**Verificação.**

- Motor (`AssessmentApiTests`, 45 testes): validador (cada recusa e a aceitação do passo), o executor contra um transporte de
  mentira (código, forma, redirecionamento no mesmo lugar, para fora da origem, para os metadados de nuvem, para a origem listada
  mas barrada pela guarda, escrita não declarada, não confirmada fora do ambiente local, cenário misturado, falta do cliente de API),
  uma execução só de API sem navegador, a senha ausente de todo arquivo, auditoria e relatório, e o **transporte de verdade**
  contra a aplicação de exemplo do repositório num soquete local (GET, Basic, POST com corpo, rota que repete a senha, redirecionamento).
- Interface: o passo lido em frase, o aviso da credencial no corpo, o plano editado que volta ao motor sem perder corpo e forma, e o
  formulário que só oferece GET e HEAD.

**Limites, ditos claramente.**

- **Não foi visto ao vivo no aplicativo** com o motor real e uma aplicação de verdade; vale o que a seção 8.7 já diz.
- Sem encadear: não há como usar o token de uma resposta na chamada seguinte, nem compartilhar sessão ou cookie entre o navegador e a
  chamada de API. Cada passo de API é independente; autenticação só a básica com a credencial de teste.
- Redirecionamento não é seguido para outra origem nem em escrita; resposta acima de 1 MiB é cortada.
- Um `POST` que na prática só lê (consulta GraphQL, por exemplo) também precisa da escrita declarada e confirmada: a guarda não
  adivinha a intenção.
- A forma conferida é de **tipos**; valor esperado na resposta (um campo igual a algo) não existe, de propósito, para o valor não
  entrar na evidência.
- Sem contrato OpenAPI: o passo não lê o contrato da aplicação nem gera chamadas a partir dele.

#### 8.10.2 Regressão pelo diff: o que rodar de novo

Dado o diff do projeto e o mapa de telas e endpoints com a origem no código (seção 8.4), o motor diz **quais cenários do plano vale
rodar de novo** e **quais telas ou endpoints mudaram sem cenário**. É conta sobre texto: sem modelo, sem navegador, nada executado e
nada gravado (a sugestão é calculada a cada pedido, para nunca descrever um diff que já não é o do projeto).

| Peça | Onde | O que faz |
| --- | --- | --- |
| Seleção | `RegressionSelector.cs` | Função pura: itens do mapa (só os de origem código) + arquivos alterados + plano. Cada item "possui" as linhas da sua declaração até a do próximo item do mesmo arquivo (no máximo 80). Linha mudada nessas linhas é **mudança no próprio item** (`declaration`); o arquivo do componente que a rota carrega (`Module` resolvido no mapa) mudado é `component`; arquivo que declara o item apagado é `removed`. Mudança que não cai em nenhum item do arquivo (importações, cabeçalho, código comum) marca o arquivo inteiro como `file`. Moldura (layout) mudada no próprio código marca como `layout` as telas que o mesmo arquivo declara depois dela e que ficam sob o caminho dela |
| Força | idem | **Direto** (`declaration`, `component`, `removed`) ou **relacionado** (`file`, `layout`). O cenário é direto se qualquer motivo dele for direto |
| Ligação ao plano | idem | O cenário percorre as telas que abre (`open`, `wait_url`) e os endpoints que espera ou chama (`wait_response`, `request`, mais as escritas declaradas), com método. Rota com parâmetro (`/pedidos/:id`, `{id}`) casa com o caminho concreto do cenário; a consulta e o `*` sozinho não contam |
| Sem cobertura | idem | Tela ou endpoint que mudou **no próprio item** (motivo direto) e que nenhum cenário percorre. Item cujo caminho o código monta em execução não entra aqui: é contado à parte, porque nenhum cenário pode ser ligado a ele |
| Serviço e protocolo | `AssessmentRegressionService.cs`, `quality.assessment.regression` | Lê as alterações locais (`GitChangeReader.ReadWorkingTreeAsync`) ou a comparação com uma base explícita (`ReadBranchAsync`), com os mesmos limites do leitor de git da revisão de código (só leitura, sem shell, referência conferida). Exige o mapa de rotas já lido (`REGRESSION_NO_MAP`). Só a interface chama; é método lento (roda o git) e não entra no Boot |
| Tela | `regression-panel.tsx`, na aba Plano | Campo "Comparar com" (vazio = alterações locais) e o botão "Sugerir o que rodar de novo": cenários com a força e o motivo de cada um, os que não têm relação com a mudança, o que mudou sem cenário e os limites |

**Medição, contra um projeto com gabarito.** Um projeto de exemplo (React Router com moldura, cinco telas, uma com parâmetro; uma API
mínima ASP.NET com três endpoints; seis cenários, dois só de API) com git de verdade e o leitor de rotas de verdade. O gabarito, escrito
à mão antes de olhar o resultado, diz para cada uma de **oito mudanças** quais cenários precisam rodar (`must`) e quais ele aceita
como contexto (`may`); o teste `Medicao_contra_o_gabarito_do_projeto_de_exemplo` mede:

| Medida | Resultado |
| --- | --- |
| Cenários que o gabarito manda rodar e o motor achou | **5 de 6** |
| Cenários sugeridos no total | 9, dos quais 8 o gabarito aceita |
| Falso positivo | 1: a moldura arrasta a tela de clientes, que o mesmo arquivo declara depois dela mas que fica fora dela |
| Execuções de rodar tudo contra as sugeridas | 48 contra 9 |
| Tela que mudou sem cenário | achada, com arquivo e linha |

O que o motor **não** acha é o que o próprio gabarito previa: um **utilitário compartilhado** (`shared/format.ts`) que a tela importa,
mas que não é o componente da rota, não liga a tela à mudança. É o limite de ler só o mapa: o motor não segue importações.
Medição só neste projeto de exemplo; num projeto real o número muda e não foi medido.

**Limites, ditos claramente.**

- **Não foi visto ao vivo no aplicativo.**
- Só liga o que o mapa conhece: React Router e ASP.NET (seção 8.4), item por item com arquivo e linha. Rota por convenção de pastas, por
  reflexão ou montada em execução fica fora e é contada como "sem ligação".
- Não segue importações: a mudança num arquivo que a tela usa mas que não é o componente da rota não aparece (medido acima).
- As linhas do mapa são as da pasta de trabalho. Nas alterações locais elas casam com o diff; **na comparação com uma base** o motor
  só separa a tela pelo arquivo do componente e pelo arquivo (relacionado), sem apontar a linha, e a resposta diz isso.
- A moldura é aproximada: o mapa não guarda onde ela termina, então telas irmãs declaradas depois dela no mesmo arquivo entram como
  relacionadas.
- O mapa vale do dia da leitura: rota criada ou movida depois só entra quando as rotas forem lidas de novo (a resposta traz a data).
- É uma **sugestão**: o plano continua sendo aprovado e executado pela pessoa, como em 8.7.

#### 8.10.3 Acessibilidade: o passo `a11y`

O vocabulário fechado ganhou o passo `a11y`: confere regras de acessibilidade da página aberta. Vale como expectativa (afirma algo) e
**quem decide cada regra é o motor**, sobre o retrato de acessibilidade que a execução já lê da página, sem modelo e sem rodar script
nenhum dentro da página sob teste.

| Peça | Onde | O que faz |
| --- | --- | --- |
| Vocabulário | `AssessmentPlan.cs`, `PlanValidator.cs` | Passo `a11y` sem campo novo: o texto, quando existe, é o id de uma regra; sem texto vale todas. Regra desconhecida é recusada (`A11Y_RULE_UNKNOWN`). Só depois de `open`, e nunca num cenário só de API. O hash dos planos sem `a11y` não muda |
| Regras | `AccessibilityRules.cs` | Função pura: o mesmo retrato dá sempre o mesmo resultado. Nove regras, cada uma com `passed`, `violated` ou `not_applicable`, quantos elementos olhou, quantos violam e até 10 achados (o que é, e dentro de que região ou diálogo está) |
| Execução | `ScenarioExecutor.cs` | Lê o retrato (já com a senha de teste trocada por marcador) e, para o título da página, a observação fixa que o adaptador já tinha. Violação deixa o passo como não cumprido (`A11Y_VIOLATION`) e o cenário falha; retrato que não pôde ser lido deixa o passo bloqueado, nunca aprovado |
| Evidência | `NN-acessibilidade.txt` na pasta da avaliação | O resultado por regra e os achados, com hash como as outras. **Não** é o retrato da página |
| Resultado e relatório | `StepResult.Accessibility`, `AssessmentReport.cs` | O resultado por regra fica no passo (campo omitido onde não existe, então o resultado dos outros planos não muda). O relatório traz uma tabela por regra e os achados, e o limite da seção "Limites" |
| Guia do agente | `AssessmentPlanTools.cs` | Explica o passo, as regras e o que a conferência não cobre |
| Tela | `step-form.tsx`, `execution-panel.tsx` | "Conferir a acessibilidade" no formulário do passo (regra opcional) e, na aba Execução, a tabela por regra e os achados de cada passo |

As nove regras (`A11yRules`), todas sobre o que o retrato mostra (papel, nome e nível dos elementos):

| Regra | O que exige | Não se aplica quando |
| --- | --- | --- |
| `button-name` | todo botão tem nome | a página não tem botão |
| `link-name` | todo link tem nome | não tem link |
| `image-alt` | toda imagem exposta tem nome | não tem imagem exposta (imagem decorativa, com `alt` vazio, nem entra no retrato) |
| `field-name` | todo campo (texto, lista, caixa de marcar, opção, interruptor, busca, número, controle deslizante) tem nome; o valor digitado não é nome | não tem campo |
| `heading-name` | todo título tem texto | não tem título |
| `heading-order` | depois do primeiro, nenhum título desce mais de um nível de uma vez (subir não tem limite) | não tem título com nível |
| `landmark-main` | a página tem região principal (`main`) | nunca: sempre se aplica |
| `dialog-name` | todo diálogo tem nome | não tem diálogo |
| `document-title` | a página tem título | nunca: sempre se aplica |

**Por que não o axe-core.** Usar o axe pediria embarcar um script de terceiro (MPL-2.0) e injetá-lo na página sob teste. Isso quebra a
regra de que o plano é fechado e nenhum código roda na página, e traz uma dependência nova para a auditoria de licenças do Spock
decidir. O retrato de acessibilidade já é lido pelo adaptador, e o conjunto de regras acima cobre as violações mais comuns que o
retrato mostra. Se o dono quiser as regras do axe, é decisão própria (ver o fim desta seção).

**Verificação.** Testes do motor em `AssessmentAccessibilityTests.cs` (regras contra páginas escritas à mão com gabarito, validador,
execução com navegador de mentira, evidência no disco sem o retrato, redação, relatório e o desenho que a tela lê, em
`contracts/fixtures/golden/quality-assessment-accessibility.json`) e testes da interface (formulário do passo e a aba Execução).

**Medição, contra um gabarito.** Dois níveis, para não confundir o que a regra decide com o que o navegador mostra:

1. *Regras contra retratos escritos à mão* (`AssessmentAccessibilityTests`): uma página que atende, uma com 9 violações
   conhecidas (uma por regra, mais um segundo botão e um segundo campo sem nome) e os casos de borda de cada regra (linhas de texto e
   de atributo, nomes com aspas, valor digitado que não é nome, descer ou subir de nível). O resultado bate com o gabarito em todas as
   regras: é a prova de que a regra faz o que está escrito, **não** de que o retrato de verdade tem esse formato.
2. *O retrato de verdade do navegador* (`AssessmentRealBrowserTests`, Edge no Windows, só aí): duas páginas da aplicação de exemplo
   com o gabarito escrito no próprio HTML, uma que atende e outra com problemas, cada passo lendo o retrato real.

| Medida (navegador de verdade) | Resultado |
| --- | --- |
| Regras conferidas por página | 9, nas 2 páginas (18 resultados) |
| Resultados que batem com o gabarito do HTML (estado, verificados e violações) | **17 de 18** |
| Violações verdadeiras da página ruim achadas | **9 de 9**, nenhuma perdida |
| Violações da página que atende | 0 achadas, 0 no gabarito |
| Falso positivo | **1**: `image-alt` conta 2 imagens sem alternativa onde o HTML tem 1 |

O falso positivo é o limite principal desta medição: o navegador expõe também o `<svg>` sem nome (o ícone dentro do botão vazio da
página ruim) como imagem, e o retrato não separa um `<img>` de um `<svg>`. Um ícone decorativo em SVG sem `aria-hidden` pode,
portanto, aparecer como "imagem sem texto alternativo". O motor não corrige isso por conta própria, porque não vê o que não está no
retrato. Medição de duas páginas de exemplo: num projeto real o número muda e não foi medido.

**Limites, ditos claramente.**

- **Não foi visto ao vivo no aplicativo.**
- **"Nenhuma violação achada" não quer dizer que a página é acessível.** São nove regras sobre o retrato. Contraste de cor, navegação
  por teclado, ordem de foco, armadilha de foco, idioma da página, tamanho de alvo, texto alternativo que descreve bem (só se confere
  se existe, não se é bom), e leitor de tela de verdade **não são avaliados**, e a execução e o relatório dizem isso.
- O nome que o retrato mostra é o nome acessível calculado pelo navegador: um campo cujo rótulo vem só de `placeholder` ou `title`
  pode contar como nomeado, e é o navegador que decide isso, não o Spock.
- O retrato é do instante do passo: o plano precisa esperar a tela carregar (uma expectativa antes) para o passo não ler uma página
  ainda em branco. Retrato maior que o limite é cortado, e a execução anota que só o começo da página foi conferido.
- Só vê o que está no documento aberto: conteúdo dentro de um quadro (`iframe`) de outra origem, ou que só aparece depois de uma ação
  que o plano não faz, não é conferido.
- A página é a de um navegador só (Edge ou Chrome no Windows, medido); outros navegadores e sistemas não foram rodados.

#### 8.10.4 O que ficou de fora da T7, e por quê

Cinco itens da T7 não foram feitos nesta rodada. Nenhum é esquecimento: cada um depende de algo que o código não resolve sozinho.

| Item | Por que não foi feito | O que destrava |
| --- | --- | --- |
| **Modo Chave do planejador** e **evals dos agentes** | Precisam de chave oficial de um provedor de modelo para rodar de verdade. Sem ela, só se mediria contra um modelo de mentira, o que não prova nada sobre o planejador | A chave oficial (a mesma decisão pendente da QD-7 e do modo Chave dos outros recursos) |
| **Teste exploratório** | Põe um modelo no laço de execução, o que a QD-5 só aceita em leitura e depois de medir o executor fechado. Depende também da BP-15 (autonomia acima do nível 1) | Decisão do dono sobre a BP-15 e sobre quando abrir o escopo da QD-5 |
| **Regressão visual** | Exige captura de tela e máscara de dados. As seções 8.2 e 8.3 deixaram a evidência só em texto (imagem e vídeo ficam para depois), e guardar capturas para comparar põe dado pessoal em arquivo | Decisão do dono de aceitar captura de tela, com a máscara e a retenção definidas |
| **Mapa de cobertura e risco** | A seção 7 pede definição escrita antes de existir tela: o que é "coberto" e o que é "risco" muda o número que a pessoa lê | A definição do dono (a proposta abaixo) |

**Proposta para o dono: definição de cobertura e de risco (só texto; nada foi implementado).** Para o item acima poder andar, a
recomendação é fixar duas definições curtas antes de qualquer código:

- *Cobertura* = a fração das telas e dos endpoints do mapa (seção 8.4, origem código) que ao menos um cenário aprovado do plano
  percorre, por tela e por endpoint, **sem** misturar com cobertura de linhas de teste unitário. A regressão pelo diff (8.10.2) já
  calcula "mudou sem cenário"; a cobertura seria o mesmo cálculo sobre o mapa inteiro.
- *Risco* = um sinal por tela ou endpoint, sem nota única: quantas vezes o arquivo que o declara mudou (histórico do git que o
  Spock já lê), se tem cenário, e se o último resultado dele falhou. Mostrar os três lado a lado, em vez de um número.
- O que a pessoa lê traz a data do mapa e diz que um item fora do mapa (rota por convenção, montada em execução) não entra no cálculo.

Se o dono aprovar, vira a decisão QD-13 e a fase seguinte da T7; se preferir outra definição, o cálculo muda, mas o desenho de tela não.

### 8.11 Navegador ao vivo na execução (2026-12-11)

Pedido: acompanhar, dentro do Spock, a página que o plano está testando, com o relatório e as métricas ao lado. Primeira fatia,
que só **mostra** o que o executor fechado já faz; não muda o que ele decide nem o que grava.

**O que a pessoa vê.** Na aba Plano, uma caixa "Acompanhar a página ao vivo", marcada por padrão só no ambiente local (nos demais a
página pode mostrar dados de gente de verdade, então a pessoa liga se quiser). Na aba Execução, o painel "Navegador ao vivo"
mostra o quadro mais novo, com o cenário e o passo de onde ele saiu, e o painel "Métricas" soma o tempo que o motor mediu em cada
passo por cenário, com a média e o passo mais lento. Depois da execução, o último quadro continua na tela até a próxima execução.
Um quadro também mostra o que um texto não mostra: a página de erro do navegador quando a aplicação não abriu.

**Como funciona.** O executor pede ao adaptador um quadro (`frame`, JPEG em base64) depois de cada passo do navegador, inclusive o
que falhou, e entrega à memória do motor (`LiveFrameStore`, um quadro por avaliação). A tela lê por `quality.assessment.frame`,
a cada segundo enquanto a execução roda, pedindo só um quadro mais novo que o que já tem. Um quadro que não saiu, deu erro ou passa
de 1,5 MB é descartado sem mudar o resultado do passo: a visualização perde um quadro, o plano não.

**Privacidade, a decisão que pesa.** A imagem não passa pelo redator por valor do motor, então a garantia é outra:

- todo campo de texto (`input` que não seja caixa de marcar, opção, botão ou oculto, e `textarea`) sai coberto por uma tarja
  antes de a imagem sair do navegador, tenha passado pela credencial ou não;
- o quadro vive só na memória: não vai para o disco, para o diário da execução, para o relatório nem para as evidências (um teste
  varre toda a pasta de dados atrás dos bytes do quadro), e sai quando a avaliação é apagada ou outra execução começa;
- quem lê o quadro tem de ser do projeto da avaliação;
- o pedido consta da auditoria (`liveView`) e a execução registra o limite: "A visualização ao vivo mostrou quadros da página [...]".

O que ela **não** garante: texto que a própria página mostra fora de um campo (um nome, um número de pedido, um token impresso na
tela) aparece na imagem. Por isso o padrão é ligado só no local.

**Fora desta fatia, de propósito.**

- Um navegador **interativo** dentro do Spock (a pessoa clicar na página): o que a pessoa vê é o quadro do executor, não um
  navegador dela. Seria outra superfície de ataque e outro desenho de segurança.
- Vídeo, trace e comparação visual entre execuções (a regressão visual segue pedindo a decisão da seção 10).
- Métricas de resposta da aplicação (status e tempo por requisição): o adaptador já registra as respostas do cenário, mas não as
  devolve; fica para a próxima fatia, junto com a geração do plano E2E a partir do que a tarefa alterou.
- Quadros em tempo real entre passos (hoje é um por passo).

**Medido.** Motor: 10 testes novos (um quadro por passo, só com o pedido, falha que não muda o resultado, descarte do grande, nada
no disco, protocolo, projeto errado), mais um com o Edge de verdade que devolve um JPEG. Tela: 9 testes novos. A cobertura dos campos de
texto foi conferida com o Edge de verdade: um campo com valor digitado saiu como uma tarja lisa, sem o valor. O painel foi visto no
app real (2026-12-12): um plano de sete passos sobre a tela de login de uma aplicação Angular local rodou em 1,5 s, o quadro mostrou a
página com os dois campos cobertos e as métricas bateram com a tabela de passos. Um plano tão curto termina antes de a pessoa
acompanhar passo a passo; o valor aparece nos planos longos e nos que falham.

### 8.12 Navegador ao vivo, segunda fatia: palco, histórico de quadros, pausa e tamanho da janela (2026-12-12)

Resposta ao redesenho pedido em [qa-intelligence-audit.md](qa-intelligence-audit.md): o navegador era a parte que mais pesava e
a que menos ocupava a tela. Esta fatia mexe só em como se **vê** e em como se **controla** a execução; o que o executor decide e
o que grava continuam como em 8.11.

- **Palco.** O painel ocupa a largura inteira da aba (antes tinha teto de 64 rem), com a imagem em `object-fit: contain`, sem
  filtro, sem desfoque e sem máscara decorativa. Botões Expandir/Recolher e Tela cheia (API de tela cheia do navegador; fica
  desligado onde ela não existe). A única tarja que continua é a de campo de texto, da seção 8.11.
- **Histórico.** O motor guarda os 12 quadros mais novos por avaliação (anel em memória, cada um com o limite de 1,5 MB); a tela
  puxa os novos a cada segundo e guarda até 40. "Quadro anterior", "Próximo quadro", "N de M" e "Voltar ao vivo", também pelas
  setas, Home e End. Os botões desabilitados usam `aria-disabled`, para o foco do teclado não se perder.
- **Endereço.** O quadro traz a URL de onde saiu: só origem e caminho (sem consulta nem fragmento, que costumam levar token),
  e ainda passa pelo redator de segredos do motor.
- **Pausa.** `quality.assessment.pause` (`{assessmentId, paused}`). A pausa vale **entre passos**: o passo em andamento termina, o
  seguinte espera. Os prazos do cenário e da execução ficam suspensos enquanto está pausada e voltam com o tempo que restava;
  só cancelar a execução interrompe a espera. A leitura da execução passou a devolver `{execution, paused}`. Pausar sem execução
  no projeto dá `ASSESSMENT_NOT_RUNNING`. A pausa **não tem ação própria na auditoria** (limite conhecido).
- **Tamanho da janela.** Quatro opções fechadas na aba Plano: desktop 1440×900, notebook 1280×720 (o padrão, o tamanho de antes),
  tablet 768×1024 e celular 390×844. Vale para a execução inteira; não muda no meio. Fora do padrão, o relatório registra o limite
  "Janela do navegador: L×A". Opção desconhecida dá `ASSESSMENT_VIEWPORT_UNKNOWN`.
- **Fidelidade.** Qualidade do JPEG de 55 para 82.

**Medido.** Motor: 13 testes novos em `AssessmentLiveViewTests` (ordem dos quadros, redação da URL, teto do anel, pausa que segura o
passo seguinte e retoma, tempo parado que não conta no prazo (conferido por mutação), cancelar pausado, tamanho até o
adaptador, protocolo) e um com o Edge de verdade (celular dá JPEG 390×844 e a URL sai sem consulta). Tela: 6 testes novos mais os
dados de quadro. Esta seção foi escrita antes da rodada no app real; o que a rodada viu e corrigiu está na 8.14.

### 8.13 Andamento da avaliação no alto de todas as abas (2026-12-12)

Primeira entrega da fase 2 do redesenho ([qa-implementation-roadmap.md](qa-implementation-roadmap.md)). Só tela: nenhum método do
protocolo, nenhuma fixture e nenhum código do motor mudaram.

- **O que a pessoa vê.** Acima das abas, em qualquer uma delas, as oito etapas que o motor já grava (Ambiente, Conhecer o
  sistema, Planejar, Aprovar o plano, Dados de teste, Executar, Julgar, Relatar), cada uma com o estado em texto (Pendente,
  Em execução, Concluída, Bloqueada, Falhou, Pulada), nunca só por cor. Abaixo, "Próximo passo: ..." e o botão "Ir para a
  etapa", que abre a aba onde a etapa se resolve. A etapa a que o passo se refere leva `aria-current="step"` e o contorno mais
  grosso.
- **Como o próximo passo é escolhido** (`domain/stages.ts`, só leitura das etapas): ambiente não conferido, depois plano não
  gravado, depois execução em andamento, depois aprovação pendente, depois execução que não terminou, depois relatório pronto.
  Conhecer o sistema, dados de teste e julgamento não seguram o caminho. Avaliação cancelada não tem próximo passo. Quem decide
  continua sendo o motor; a tela só aponta.
- **A lista "Etapas" da aba Resumo continua**, com o motivo de cada uma; o andamento do alto é a versão compacta, sem motivo
  (o motivo aparece como dica ao passar o mouse).

**Fora desta entrega, de propósito.** A faixa de aprovação fixa (estado, impressão e "Aprovar" visíveis também na Execução)
exige tirar a aprovação do estado local do Plano (hoje ela vive na tela, presa à impressão do plano salvo) e fica para a fase 4,
junto das versões do plano. A aba Evidências vazia também fica para a fase 5: sem leitura de evidência no protocolo, ela só
repetiria uma contagem.

**Medido.** `stages.test.ts` (8 testes: cada caminho do próximo passo, cancelada, mapa etapa para aba) e um teste de página
(oito itens, estado em texto, a etapa atual marcada, o botão leva ao Plano, sem violação de acessibilidade). Não visto no app
real nem em preview.

### 8.14 Rodada no app real (2026-12-12)

Primeira vez que a área Qualidade foi vista com o app de verdade (Tauri e WebView2, motor publicado, Edge de verdade) e não com
motor simulado. Aplicação avaliada: um servidor local pequeno, de uma loja de exemplo, com resposta atrasada de 0,9 s por página,
três páginas e um formulário (um campo de texto). Projeto de teste fora do repositório, aberto pelos "recentes" do app.

**O que funcionou, visto na tela.**
- Criar a avaliação em `http://localhost:3100` (ambiente "Neste computador"), conferência do ambiente (respondeu 200), andamento
  das oito etapas no alto, com o próximo passo levando à aba certa a cada etapa (Planejar, Aprovar, Executar).
- Plano gravado pelo agente em `.spock/assessment-plan.json` (quatro cenários, onze passos): "Usar este plano", salvar, aprovar
  pela impressão e executar. Resultado: três cenários passaram e o cenário feito para falhar falhou; relatório gerado com a
  janela do navegador e as evidências por passo.
- Navegador ao vivo com o Edge de verdade: quadros por passo com o endereço (sem consulta), tamanho natural (1280×720 e, com
  "Celular", 390×844 em retrato, centralizado e sem distorção), histórico de quadros ("N de M", Quadro anterior).
- **Pausa de verdade:** pausada com a execução em andamento, a contagem de quadros ficou parada durante cinco segundos, a faixa
  "Execução pausada" apareceu, e ao retomar a execução seguiu até o fim (3 passaram, 1 falhou).
- **Máscara:** o quadro depois de "Digitar" mostra o campo de texto como uma tarja lisa, sem o valor digitado.
- A guarda de rede barrou, na página, um script que o antivírus da máquina injeta (`NETWORK_ORIGIN_DENIED`), e o relatório o
  registra como deve.

**O que a rodada achou e está corrigido.** O botão **Tela cheia não fazia nada** no app: o WebView2 recusa a API de tela cheia do
navegador (`TypeError: not granted`, mesmo com gesto da pessoa) e o código engolia a recusa em silêncio. Agora, se a API não
existe ou é recusada, o palco cobre a janela do app (com os controles, o endereço e Pausar/Parar à vista); o mesmo botão e o Esc
saem. Visto no app depois da correção. Teste novo cobre o caminho sem a API.

**O que a rodada mostrou e não é defeito desta entrega.**
- A aprovação do plano vive no estado da aba Plano: trocar de aba e voltar a desfaz o "Li o plano e aprovo" e a pessoa aprova de
  novo (a execução só aceita o plano aprovado, então é seguro, mas incômodo). A faixa de aprovação fixa, da fase 4, resolve.
- O "Aprovar e executar" fica no fim de uma página longa, depois de todos os cenários.
- Uma execução que a pessoa pausa com um passo de espera em andamento termina esse passo antes de segurar o seguinte; o quadro
  que sai nesse intervalo chega com a execução ainda marcada como pausada. É o desenho (pausa entre passos), mas surpreende.

**Não coberto pela rodada.** Linux e macOS; uma aplicação com login e credenciais; os cenários que escrevem; dados de teste em
banco; o botão Parar; um projeto real e a QD-11. O navegador era o Edge da máquina, em Windows.

### 8.15 Tipo do problema, linha do tempo e pausa na auditoria (2026-12-12)

Fase 6 do redesenho (qa-implementation-roadmap.md). Motor e tela; **não foi vista no app real**.

**Tipo do problema.** Cada cenário que não passou recebe um tipo, por uma tabela sobre o código de motivo que o motor já gravava
(`FailureClassifier`): nada de modelo, nada de ler o texto da página. É uma propriedade derivada de `state` e `code`, então
não é gravada: um resultado antigo também a recebe, e ela não aparece em quem passou.

| Tipo | Códigos |
| --- | --- |
| funcional | `EXPECTATION_NOT_MET`, `LOCATOR_NOT_FOUND`, `UNDECLARED_WRITE`, `A11Y_VIOLATION` |
| infraestrutura | `BROWSER_FAILED`, `BROWSER_UNAVAILABLE`, `INTERNAL_ERROR`, `ENGINE_RESTARTED`, `EVIDENCE_MISSING`, `API_UNREACHABLE`, `API_TLS`, `API_UNAVAILABLE`, `NETWORK_*` |
| tempo esgotado | `SCENARIO_TIMEOUT`, `RUN_TIMEOUT`, `API_TIMEOUT` |
| autenticação | `CREDENTIALS_MISSING` |
| dados de teste | `DATA_*` |
| plano | `LOCATOR_AMBIGUOUS`, `WRITE_NOT_CONFIRMED`, `STEP_ERROR` |

O tipo **plano** é novo em relação à proposta (eram cinco tipos): um localizador ambíguo ou uma escrita sem confirmação não é defeito
da aplicação nem falha de infraestrutura, é o plano pedindo ajuste. `RUN_CANCELLED` e `STEPS_INCOMPLETE` não têm tipo: cancelar é
ato da pessoa. Um teste percorre **todas** as constantes de `ExecutionCodes` e falha quando um código novo não tem tipo nem está na
lista dos que não são falha.

**Linha do tempo.** O resultado da execução ganhou `timeline`: os fatos na ordem, cada um com o horário em que o Spock o viu
(`run_started`, `scenario_started`, `step_finished`, `scenario_finished`, `paused`, `resumed`, `run_finished`). O executor escreve
os seus; o pedido de pausa da pessoa escreve o dele, **com o horário do pedido**, e só quando o estado muda (pedir pausa de quem já
está pausado não é fato novo). O fim é gravado uma vez só, mesmo quando o executor e o motor chegam os dois. Limite de 2000 eventos
(um plano aceita 30 cenários de 60 passos). Um resultado gravado antes desta versão não tem linha do tempo, e a tela e o relatório
simplesmente não a mostram.

**Pausa na auditoria.** `quality.assessment_run_paused` e `quality.assessment_run_resumed`, uma vez por mudança de estado, com
projeto, avaliação e execução. Aparecem na auditoria do projeto como "Execução de testes pausada/retomada pela pessoa".

**Onde aparece.** Na aba Execução: "Por tipo de problema: ..." no Resultado, um selo do tipo e a frase do que fazer em cada cenário
que não passou, e a seção "Linha do tempo" (passo que deu certo fica de fora, como no relatório). No relatório em Markdown: tabela
"por tipo de problema" no Resultado, "Tipo do problema" em cada cenário e a seção "Linha do tempo".

**Medido.** Motor: 600 testes dos conjuntos de avaliação, protocolo, auditoria e tipografia passam. A remoção do evento de pausa no
motor derrubou o teste dele (mutação), e voltou. Tela: 263 testes de qualidade e esquema. Os goldens `execution`, `report` e
`accessibility` ganharam os campos novos; o normalizador dos goldens passou a zerar a duração de passo (era o relógio de verdade, 0
ms com a JIT quente e 10 ms com ela fria).

**Limites.** Um 401 ou 403 num passo de API que esperava 200 sai como funcional, não como autenticação: o motor não olha o status
da resposta para classificar. A limpeza de dados de teste não entra na linha do tempo (está no inventário de dados). A linha do
tempo é do que o Spock viu: a hora de uma pausa é a do pedido, e o passo que estava rodando termina depois dela.

### 8.16 Versões do plano aprovado e faixa de aprovação (2026-12-12)

Fase 4, primeira fatia (qa-implementation-roadmap.md). Motor e tela; **não foi vista no app real**. A tela de impacto, os campos do
cenário (criticidade, risco, critério de aceite) e as ações de ajuste continuam não iniciados.

**Versão do plano.** Mandar executar é a aprovação: o motor grava, antes de qualquer passo rodar, uma versão em
`plan-versions.json` na pasta da avaliação, com número, impressão do plano, momento, os cenários (id, título e uma impressão curta de
cada um) e o que mudou em relação à versão anterior (cenários novos, alterados e removidos, por id). A primeira versão não tem "o que
mudou". Regras:
- Só nasce versão quando a impressão é diferente da da **última** versão. Aprovar e executar de novo o mesmo plano não cria outra.
- Voltar a um plano antigo cria uma versão nova (é uma aprovação nova), com o que mudou em relação à última.
- Salvar um plano não cria versão; só executar. Uma execução recusada (hash errado, ambiente, run em andamento) não deixa versão.
- A lista só cresce: uma versão gravada não é reescrita. Apagar a avaliação apaga o arquivo junto.
- O relatório diz "Plano: versão N, impressão", pela versão mais nova com a impressão que rodou. Resultado de antes das versões só traz
  a impressão.
- A auditoria ganhou `quality.assessment_plan_approved` (versão, impressão, número de cenários).
- `quality.assessment.plan.get` passou a devolver também `versions`; o golden `quality-assessment-plan-get.json` é novo.

**Sem "quem aprovou".** O motor não tem identidade de pessoa (o Spock é local e de uma pessoa só), então a versão não registra quem.
Se o produto passar a ter usuários, o campo entra aqui.

**Tela.** A aprovação (impressão aprovada, cenários com escrita confirmados, aprovação do plano de dados) passou do estado da aba
Plano para o da avaliação: trocar de aba e voltar não desfaz mais o "Li o plano e aprovo", problema visto na rodada real (§8.14). Uma
faixa no alto do plano, que acompanha a rolagem, diz se há alterações sem salvar, se está aprovado ou não, a impressão e se aquele plano
já tem versão aprovada, com um botão que leva à aprovação. Abaixo da aprovação, "Versões aprovadas": da mais nova para a mais antiga,
com a data e a frase do que mudou. A aprovação continua só na tela: quem recusa um plano que não é o aprovado é o motor.

**Medido.** Motor: 100 testes de execução passam, com os cinco novos (versão uma vez, versões seguintes com o que mudou e a anterior
intacta, voltar a um plano antigo, execução recusada sem versão, leitura pelo protocolo). Tela: 276 testes de qualidade e esquema.

**Limites.** O que a faixa mostra é o estado desta tela: reabrir o app volta a pedir a aprovação (a versão guardada diz que o plano já
foi aprovado antes, mas não substitui a aprovação nova). O texto de um cenário só aparece na lista pelo título guardado na versão.

### 8.17 Impacto em tela e campos do cenário (2026-12-12)

Fase 4, segunda fatia (qa-implementation-roadmap.md). Motor e tela; **não vista no app real**. Fecha o que faltava da fase 4, menos o
"pedir ajuste" que volta à sessão da IDE (ver "Fora desta fatia").

**Impacto.** A regressão pelo diff (§8.10.2) já dizia o que rodar de novo; agora a sugestão traz, para cada tela ou endpoint tocado,
o que o motor *sabe* e *de onde*, sem outro índice nem modelo:

| Campo | Regra |
| --- | --- |
| Natureza | `fact` (a mudança caiu no próprio item: linhas da declaração, arquivo do componente, arquivo apagado) ou `inference` (o arquivo que declara ou a moldura mudaram, e o motor não sabe se isso afeta o item) |
| Confiança | `high` para fato, `medium` para inferência. **`low` não é produzido:** o motor não deduz impacto por dependência (arquivo comum que a tela importa); quando passar a deduzir, entra aqui |
| Fonte | `git_diff_lines` ou `git_diff_file`, mais `route_map`. Brain e busca (RAG) **não** são fonte hoje, e a tela não finge que são |
| Cenários ligados | Os do plano que percorrem o item; vazio é **lacuna de cobertura** |
| Desconhecido | Item cujo caminho o código monta em execução: aparece em "Perguntas em aberto" ("qual cenário cobre isto?") e nunca vira cenário nem número |

Na tela (aba Plano, painel "Impacto e o que rodar de novo"): lista "Itens afetados" com chips de natureza e confiança, o motivo, a fonte
e os cenários por título; a inferência traz "Dedução: o motor não sabe se a mudança afeta este item". Uma tela sem cenário, de caminho
literal, ganha **Criar cenário no rascunho**: acrescenta ao rascunho um cenário de partida (abre a tela e espera o console limpo) com a
origem preenchida. Não salva nem executa; a pessoa acrescenta o que a tela precisa afirmar, salva e aprova. Rota com parâmetro ou
curinga não ganha o botão, porque o motor não a abriria como está. O cenário de partida é fraco de propósito (afirma só "sem erro no
console"): serve para a lacuna não ficar esquecida, não para dar a cobertura por resolvida.

**Campos do cenário** (opcionais, no plano `quality.plan.v1`): `objective`, `criticality` (`critical`, `high`, `medium`, `low`), `risk`,
`acceptance` (até 10 critérios) e `origin`. O validador aceita texto aparado de até 300 caracteres (120 na origem), sem quebra de linha,
recusa criticidade fora da lista e recusa a senha de teste escrita em qualquer um deles (`SCENARIO_FIELD_INVALID` e `PLAN_SECRET_IN_TEXT`,
com o campo em `where`). O que vem em branco **sai do plano**: um plano escrito antes dos campos segue lendo e **mantém o mesmo hash**
(teste dedicado), então aprovações e versões já gravadas continuam valendo. Mudar um campo muda o hash do cenário e entra no "o que
mudou" da versão (§8.16). Os critérios de aceite **não são executados**: são o que a pessoa confere ao ler o resultado. A criticidade
muda o veredito do relatório desde a fase 7 (§8.19).

Na tela: cada cenário tem um bloco recolhido "Dizer por que o cenário existe" (criticidade, objetivo, risco, critérios, um por linha),
um chip de criticidade e a origem, quando há. "Mudar prioridade" é mudar a criticidade.

**Medido.** Motor: testes novos de campos (aparar, hash, recusas, segredo) e de impacto (fato, inferência, desconhecido, lacuna), golden
da regressão regenerado. Tela: testes do impacto (natureza, confiança, fonte, pergunta em aberto, criar cenário, rota com parâmetro sem
botão) e dos campos (vão no plano salvo), com verificação de acessibilidade. O teste dos critérios achou um defeito real da primeira
versão: o campo normalizava o texto a cada tecla e engolia a quebra de linha; hoje o texto digitado vale enquanto disser o mesmo que o plano.

**Fora desta fatia.** "Pedir ajuste" (comentário que volta à sessão da IDE pelo MCP) e "refazer análise" como etapa própria: o botão de
sugerir de novo já refaz a conta, mas não há comentário à IDE. Rascunho separado depois de aprovar: o rascunho já é o plano editado e
não salvo, e a versão aprovada segue intacta (§8.16). O Brain e a busca como fonte do impacto seguem sem existir.

### 8.18 Imagem da tela como evidência e central de evidências (2026-12-12)

Fase 5, primeira fatia (qa-implementation-roadmap.md; decisão QD-14). Motor, protocolo e tela; **não vista no app real**, mas o PNG foi
conferido a olho com o Edge de verdade (página nítida, sem borrão, campos da página como estavam).

**O que o motor guarda.** Depois de cada passo do navegador que **não usa a credencial** e terminou `done` ou `unmet`, o executor pede
ao adaptador uma imagem da página e grava em `evidence/<cenário>/NN-screenshot.png`, com SHA-256, no mesmo cadastro de evidências
(`kind: "screenshot"`) que o retrato de texto. **Sem vídeo, sem trace, sem HAR**; o executável do navegador continua sem gravá-los.
A imagem é PNG sem perda, da página inteira (teto de 6000 px de altura), com animações paradas e cursor escondido.

| Regra | Como é cumprida |
| --- | --- |
| **Sem borrão** | Nenhum desfoque nem tarja geral. A página sai como estava: a QA confere valores e detalhe visual |
| **Máscara pontual** | Só `input[type=password]` e o campo onde a credencial de teste foi digitada (o usuário é texto comum na tela), com tarja lisa |
| **Segredo no texto da página** | Antes de capturar, o adaptador lê o texto visível; se o valor da credencial aparece nele (um "Olá, <usuário>" no cabeçalho), **recusa a imagem** e o executor para de guardar imagens do cenário, com uma nota dizendo por quê. Uma tarja sobre um campo não cobriria isso. Valor com menos de 4 caracteres não entra na conferência |
| **Passo da credencial** | Nunca deixa imagem: é onde a senha está na tela (a mesma regra do retrato de texto) |
| **Tela repetida** | Se a imagem é idêntica à do passo anterior, não é gravada de novo; a tela mostra "mesma tela do passo N" |
| **Tetos** | 12 imagens por cenário e o teto de 20 MB de evidências por avaliação (o mesmo do texto); passou, o cenário continua e uma nota diz que parou |
| **Falta de imagem não julga** | Imagem que não saiu (canal caiu, recusa, teto) não muda o veredito: o juiz continua decidindo só pelas expectativas e pelo retrato de texto |
| **Quadro ao vivo** | Continua só na memória, JPEG com todos os campos de texto cobertos (§8.12). A imagem de evidência é outro caminho, com outra regra de máscara |

O relatório e o limite da execução passam a dizer que há imagens da tela, que os valores digitados no plano aparecem nelas e quais
campos saem cobertos. O relatório lista o arquivo e o hash da imagem, nunca o conteúdo.

**Protocolo.** `quality.assessment.evidence.image` (`{projectId, assessmentId, file}`) devolve `{mime, sha256, data}` (base64). O motor só
entrega o que o **resultado gravado** aponta (`kind: screenshot`) e que ainda **confere com o hash**: caminho qualquer, texto ou arquivo
alterado dá `ASSESSMENT_EVIDENCE_NOT_FOUND`. Golden: `quality-assessment-evidence-image.json`.

**Tela.** Aba Execução, depois que a execução termina: seção **Evidências**. À esquerda, a imagem do passo escolhido (com "Passo
anterior" e "Próximo passo" e a impressão); à direita, o card **Registro do passo a passo** (cada passo, o estado, o tempo e o detalhe, até a
conclusão), clicável para trocar o passo. Abre no primeiro passo que não deu certo, ou no último quando tudo deu. Passo sem imagem própria
mostra a tela do passo anterior e diz isso. Cenário sem imagem diz por quê e mantém o registro. Imagem apagada ou alterada vira aviso, sem derrubar a tela.

**Medido.** Motor: 14 testes novos com navegador de mentira (PNG por passo e hash, texto continua valendo, tela repetida, passo da credencial,
recusa por segredo na página, falha do canal, só o que o resultado registrou, arquivo alterado, apagar a avaliação apaga as imagens,
relatório sem conteúdo, teto de tamanho, sem vídeo, protocolo) e 2 com o **Edge de verdade** (PNG de verdade, sem imagem do passo da
credencial; uma página que mostra o usuário de teste não vira imagem). Tela: testes do domínio e da seção, com verificação de acessibilidade.

**Fora desta fatia, e dito com todas as letras.**

- **Retenção (QD-12, confirmada pelo dono em 2026-12-12 para as imagens):** 20 avaliações por projeto. Já existia: criar a avaliação 21 apaga a
  pasta inteira da mais antiga (registro, texto e imagens), menos a que está rodando ou que ainda tem linhas de teste a limpar no banco.
  Teste novo cobre as imagens. As imagens também saem quando a avaliação é apagada ou roda de novo (a execução nova limpa a anterior).
  Não há retenção por idade nem por tamanho total do projeto.
- **Pacote exportável e comentário em evidência:** feitos depois, na seção 8.21.
- **A página que mostra um segredo que o motor não conhece** (dado pessoal que o ambiente mostra): a imagem guarda o que a página mostrou.
  Em ambiente que não é local o limite da execução já avisa que o ambiente pode ter dados pessoais reais; quem controla os dados decide se
  aquele ambiente pode ser registrado.
- A imagem da fatia mostra a tela **depois** de cada passo; a comparação antes e depois (útil para o bug "ao clicar em salvar aparece um erro")
  é a imagem do passo anterior ao lado, e não uma diferença calculada.

### 8.19 Relatório de 15 seções, veredito por regra e painel de cobertura (2026-12-12)

Fase 7 (qa-implementation-roadmap.md; decisões QD-13 e QD-16). Motor, protocolo e tela; **não visto no app real** e **não rodado contra
um projeto real**: os testes usam navegador de mentira, git de verdade em pasta temporária e o leitor de mapa de verdade (runtime de IA).

**Relatório.** O motor monta o Markdown só com o que está gravado (nunca lê git, aplicação nem credencial). São 15 seções, na ordem:
1 Resumo executivo, 2 Contexto e versão do plano, 3 Escopo e o que ficou de fora, 4 Ambiente, 5 Análise de impacto, 6 Cenários e
resultado, 7 Esperado × observado, 8 Falhas classificadas, 9 Evidências, 10 Dados de teste e limpeza, 11 Métricas e fórmulas,
12 Riscos e lacunas de cobertura, 13 Limites da execução, 14 Recomendações, 15 Histórico e próximos passos. Seção sem dado **diz que não
há** ("Sem dado: ..."), nunca some. No alto, uma legenda; as seções 12, 14 e 15 marcam **Fato**, **Inferência** e **Recomendação**.

**Veredito por regra** (`AssessmentVerdict.cs`; sem nota, sem IA). Na ordem, a primeira que vale decide:

| # | Regra | Veredito |
| --- | --- | --- |
| 1 | Execução falhou, foi cancelada ou interrompida | Não conclusivo |
| 2 | Não há cenário | Não conclusivo |
| 3 | Cenário **crítico ou alto** falhou por comportamento da aplicação (sem tipo ou funcional) | **Reprovado** |
| 4 | Cenário **crítico** bloqueado, sem conclusão ou não rodado; ou crítico/alto que falhou por causa que não é da aplicação (infraestrutura, tempo, autenticação, dados, plano) | Não conclusivo |
| 5 | Qualquer outro cenário que não passou | Aprovado com ressalvas |
| 6 | Nenhum deixou de passar | Aprovado |

Cenário sem criticidade conta como **médio**. A criticidade só vale se o plano gravado é o que rodou (mesmo hash); senão todos contam
como médio e o relatório avisa. **Crítico bloqueado nunca dá "Aprovado"** (teste). Execução em andamento não tem veredito.

**Fórmulas, impressas no relatório e no painel.** Taxa de aprovação = passaram ÷ (passaram + falharam + sem conclusão); bloqueados e não
rodados têm coluna própria e não entram na conta; com denominador zero a taxa é "sem base", **não 0%**. Cobertura do mapa = telas e
endpoints do mapa percorridos por ao menos um cenário que passou na última execução ÷ telas e endpoints do mapa com caminho conhecido.

**Painel** (`quality.assessment.history`, **enriquecido; não há método novo**). Passou a ser lento no protocolo (`ProtocolMethods.Slow`)
porque lê o git.

- **Veredito e taxa** em cada linha do histórico.
- **Tendência (QD-16):** a série traz a **última execução terminada de cada avaliação**, da mais antiga à mais nova. A tela só desenha o
  gráfico com **10 execuções ou mais**; abaixo disso mostra só a tabela e diz por quê. O gráfico tem resumo em texto e a mesma série em tabela.
- **Cobertura e risco (QD-13):** calculada sobre a **avaliação mais recente do projeto que tem o mapa de rotas lido**, e a tela mostra a
  data do mapa e abre essa avaliação. Cada item do mapa (tela ou endpoint com caminho conhecido) mostra **três sinais lado a lado, sem nota
  única**: quantas vezes o arquivo que o declara mudou no git, se há cenário, e o pior resultado entre os cenários que passam por ele.
  Ordem: falhou primeiro, depois sem cenário, depois os que mais mudaram, depois o caminho. Até 200 itens na tela.

**Decisões minhas que o dono pode inverter.**

- "Cenário aprovado" (QD-13) foi lido como **o cenário passou na última execução**. Um cenário aprovado no plano que não rodou, ou que
  falhou, **não cobre**. Se o dono quiser "cobre quem está no plano aprovado", é trocar uma condição em `CoverageCalculator`.
- O relatório mostra **2 dos 3 sinais** (cenário e resultado): a contagem de mudanças no git não é gravada com a execução e o relatório
  não consulta o git. A contagem completa está no painel, e a seção 12 diz isso.
- A seção 5 (análise de impacto) mostra os campos `origin` do plano; a análise em si é calculada na hora e **não é gravada**, então
  o relatório não a reconstrói.

**Limites e o que não foi feito, dito com todas as letras.**

- **Nada foi visto no app real**, nem o relatório de 15 seções nem o painel. Foi testado por componente (com axe) sobre o JSON que o
  motor de verdade devolveu.
- **Não rodou contra um projeto real** nem com o Edge: o relatório é texto, e a cobertura foi testada com mapa e git reais em pasta
  temporária, mas com navegador de mentira.
- Cada avaliação guarda **uma** execução (executar de novo troca a anterior), então a tendência é sobre as últimas execuções de até 20
  avaliações (a retenção), não sobre todas as execuções que já houve.
- A contagem de mudanças lê até 1000 commits (merges fora, renomear conta como apagar e criar) e até 300 arquivos por commit; passou
  disso, o painel diz que está incompleto. Sem repositório git, mostra "não lido", nunca zero.
- Rota montada em execução, curinga (`*`) e rota que o mapa não leu **não entram** na conta (aparecem como "Fora da conta"): não são
  nem cobertas nem descobertas. O mapa lê React Router e ASP.NET.
- **Percorrer não é testar bem:** um cenário que só abre a tela cobre a tela. Cobertura de linhas de teste unitário é outra coisa.
- Plano trocado depois da execução zera a cobertura e o painel diz que os resultados são de outro plano.
- Sem Jira, sem pacote exportável, sem comparação entre execuções além da tendência (fase 8 e seguintes).

**Medido.** Motor: 49 testes novos (41 de regra, fórmula, relatório de 15 seções e texto hostil; 8 do painel com git e mapa de verdade,
plano trocado, sem repositório, sem mapa, tendência, golden e relatório pelo protocolo), goldens regenerados
(`quality-assessment-history`, `-report`, `-execution`) e um novo (`quality-assessment-history-coverage`). Tela: 6 testes do painel
(veredito e taxa, cobertura e três sinais, git não lido, sem mapa, abaixo de 10 sem gráfico, com 10 com gráfico) e 3 do schema.

### 8.20 Publicar o resultado no Jira, com prévia, confirmação e histórico (2026-12-12)

Fase 8 (qa-implementation-roadmap.md; decisão QD-15). Motor, protocolo e tela. **Não vista no app real e nunca exercida contra um Jira
de verdade**: todos os testes usam um transporte de mentira que só guarda o que o motor tentou enviar. O que o Jira faria com cada campo
(tipo de item obrigatório, campo customizado, permissão da conta) não está provado aqui.

**O caminho de escrita.** A integração do Jira só lia. Agora o conector (`JiraConnector`) também implementa `IIssuePublisher`, com três
operações, todas REST v3 e todas com o corpo em ADF (o formato de texto do Jira):

| Operação | Chamada |
| --- | --- |
| Comentar numa tarefa | `POST /rest/api/3/issue/{chave}/comment` |
| Criar um item | `POST /rest/api/3/issue` (projeto da integração, tipo, resumo, descrição, etiqueta) |
| Anexar uma imagem | `POST /rest/api/3/issue/{chave}/attachments` (multipart, com `X-Atlassian-Token: no-check`) |

- **Quem pode escrever.** Token clássico (o site) e token com escopos (o gateway `api.atlassian.com`). O **login pela conta Atlassian
  (OAuth) continua só leitura**: a destinação aparece com o motivo, e nada é tentado. O token com escopos precisa, além de
  `read:jira-work` e `read:jira-user`, do escopo **`write:jira-work`** (o descritor do conector o declara em `publishScopes`; o texto do
  formulário de Serviços, o cartão da conexão e o guia de criação do token passam a dizê-lo).
- **Transporte de escrita à parte.** `IConnectorWriteTransport` é um transporte novo (só HTTPS, só POST, sem redirecionamento, 60 s, sem
  repetição automática) e **só o `Program.cs` o entrega ao conector**. O motor que as IDEs chamam por MCP monta o mesmo conector sem ele,
  e por isso não escreve (teste cobre).
- **Sem repetição.** Uma escrita que cai no meio não é repetida sozinha: a resposta pode ter se perdido depois de o Jira criar o item. O
  motor diz `INTEGRATION_WRITE_UNCERTAIN` e manda conferir no Jira.
- **O que o Jira recusa vira texto do motor, nunca texto do provedor.** 401 e 403 dizem o escopo `write:jira-work`; 404 e 410, que o recurso
  não existe; 429, o limite; 400, 413 e 422, só os **nomes** dos campos recusados; 5xx, desfecho incerto.

**A prévia, a confirmação e o histórico** (`quality.publication.v1`, em `<dados>/projects/<id>/assessments/<asm>/publications/<pub-id>.json`).

1. `quality.publication.preview` monta o que sairia e **grava a prévia**, sem chamar o Jira. A prévia carrega o texto exato de cada item
   (blocos título, parágrafo e lista), as imagens marcadas, os avisos e uma **impressão** (`previewHash`) do conjunto. Uma prévia nova apaga a
   que ninguém confirmou.
2. `quality.publication.confirm` só envia se vier `confirm: true`, o id da prévia, a impressão que a pessoa viu e se o resultado **ainda gera
   a mesma impressão**. Se mudou (nova execução, plano diferente), o motor não envia nada, marca a prévia como falha e a tela pede outra.
3. **A confirmação é de uma publicação só.** Uma prévia confirmada não confirma de novo (`PUBLICATION_ALREADY_USED`). O mesmo conteúdo, numa
   prévia nova, aparece como **já publicado** e não sai outra vez; só o que ainda não saiu volta a ser pendente.
4. O envio é um item por vez, na ordem da prévia, e **para no primeiro que falha**; o que não foi tentado fica `not_sent`. O estado final é
   `published`, `partial` (parte saiu) ou `failed` (nada saiu). Um motor que cai no meio deixa `sending` no disco; ao listar, vira
   **`unknown`** ("pode ter saído algo, confira no Jira").
5. **Falha do Jira não derruba nada.** Ela volta como publicação com o motivo, com o texto que ia sair intacto no histórico; a avaliação, o
   resultado e o relatório não são tocados (teste compara os arquivos antes e depois).

O que sai:

- **Comentário de resumo** numa tarefa que a pessoa informa (contagens, lista de cenários com o estado, ambiente, código, plano). Sem
  "aprovado" nem "reprovado": o veredito por regra é da fase 7.
- **Um item novo por cenário que não passou**, que a pessoa marca: título `[QA] <cenário>`, etiqueta `spock-qa`, resultado e motivo, tipo
  do problema, objetivo e critérios, criticidade e risco, **os passos do plano sem os valores digitados**, ambiente. O tipo do item é digitado
  (padrão `Bug`).
- **Imagens**, só as que a pessoa marcou e só as que o **resultado gravado** registrou e que ainda conferem com o hash (a mesma regra da
  central de evidências). Vão para o item do cenário, ou para o comentário se o cenário não vira item. Até 10 por publicação, 5 MB cada.

**Segredos.** O texto sai por duas barreiras: o redator por valor (a senha de teste, enquanto o motor ainda a tem; ela sai da memória quando a
execução termina) e o redator por formato de segredo (chaves, tokens). Um trecho omitido vira `[segredo omitido]`, a prévia diz quantos, e um
**último exame antes do envio recusa** qualquer texto que ainda pareça conter segredo. A senha de teste não é gravada em lugar nenhum. A imagem
da tela mostra o que a página mostrou (§8.18), e a tela avisa isso ao marcar a imagem.

**Auditoria.** `quality.publication_confirmed` (antes do envio: onde, o que e quantos itens) e `quality.publication_finished` (o desfecho com as
chaves e endereços devolvidos, nunca o texto). O histórico fica na pasta da avaliação; apagar a avaliação apaga o histórico (a auditoria
continua).

**Tela.** Aba Relatório, abaixo do relatório: **Publicar no Jira**. A pessoa escolhe o Jira (se há mais de um), se comenta o resumo (e em que
tarefa), quais cenários que não passaram viram item, o tipo do item e quais imagens anexar (nenhuma vem marcada). **Ver a prévia** mostra o
texto exato; **Confirmar e publicar no Jira** é o único botão que envia, e mexer em qualquer escolha depois da prévia a descarta. Um Jira
que não escreve mostra o motivo e desabilita tudo; sem Jira vinculado, manda vincular em Serviços. Abaixo, o **histórico de publicações** da
avaliação, com a chave e o botão para abrir cada item no Jira. Nada disso roda sozinho: abrir a aba só lê destinos, resultado e histórico.

**Medido.** Motor: 34 testes (`AssessmentPublicationTests`) com transporte de mentira: a prévia não chama o Jira e fica gravada; é
determinística; sem confirmação, com impressão errada ou id desconhecido nada sai; comentário e item com o corpo, a autenticação e os campos
certos; auditoria em ordem; confirmação de uma vez só; duplicado e "nada a enviar"; a senha de teste e um token no texto não saem, nem no
formato quando a senha já não está na memória; imagem só marcada, só registrada, recusa de caminho fora do resultado e de arquivo alterado;
falha do Jira preserva a prévia e a avaliação; cada código de recusa; rede cortada sem repetição; parcial e reenvio sem duplicar; imagem que
falha deixa parcial; resultado que muda depois da prévia; conexão só leitura e OAuth; envio interrompido vira desconhecido; apagar a avaliação
apaga o histórico; histórico forjado é ignorado; o motor dos MCPs não escreve. Golden: `quality-publication-{targets,preview,confirm,list}.json`
e o catálogo de integrações regenerado. Tela: 11 testes do painel e 5 do contrato, com verificação de acessibilidade.

**Fora desta fatia, e dito com todas as letras.**

- **Jira de verdade não foi exercido, e a tela não foi vista no app real.** Nenhuma chamada saiu para a Atlassian nesta fatia.
- **O escopo do token só se descobre ao enviar.** Uma leitura não diz se o token tem `write:jira-work`. A tela avisa antes, mas quem
  descobre é o 401 ou 403 na confirmação, que preserva a prévia no histórico.
- **Campos obrigatórios do projeto** (campo customizado, componente, versão) não são preenchidos: o Jira recusa e a mensagem lista só o nome dos
  campos. **O tipo do item é digitado**, e não escolhido numa lista lida do projeto.
- **OAuth (login pela conta Atlassian) continua só leitura.**
- **Sem veredito no texto** (fase 7) e **sem o relatório inteiro** no Jira: o comentário é o resumo; o Markdown completo não é anexado.
- **Sem destino GitHub e sem agendamento** (o pacote exportável existe desde a seção 8.21, e não é enviado a lugar nenhum). Só Jira, só por gesto da pessoa na tela.
- **Sem preencher a partir da tarefa de origem**: a chave da tarefa é digitada; ligar a avaliação à tarefa do ciclo de engenharia (EP-9) não foi feito.
- **Sem repetição automática, de propósito**; um envio incerto exige conferir no Jira.
- **Sem retenção própria do histórico**: ele vive e morre com a avaliação (20 por projeto, §8.18) e guarda até 100 publicações por avaliação.

### 8.21 Pacote exportável e comentário em evidência (2026-12-13)

Fase 5, o que sobrou da primeira fatia (§8.18; decisão QD-14, e do dono em 2026-12-12: o zip fica na pasta Downloads). Motor, protocolo e
tela; **não visto no app real**. O zip foi gerado e aberto só em teste, e a pasta Downloads de verdade só foi resolvida (não gravada).

**O que é.** Um zip que a pessoa leva para fora do Spock. Nada é enviado a lugar nenhum: quem o manda a alguém é ela.

| Arquivo no zip | O que é |
| --- | --- |
| `relatorio.md` | O relatório de 15 seções da última execução, passado pelo redator de valor |
| `evidencias/<cenário>/<arquivo>` | Só as evidências que o **resultado registrou** e que ainda **conferem com o hash** (imagens PNG e retratos de texto). Um arquivo largado na pasta ou alterado depois não entra |
| `comentarios.md` | O que a pessoa escreveu sobre as evidências; só existe se houver comentário |
| `manifest.json` | Contrato `spock.assessment-package/1`: avaliação, execução, hash do plano, ambiente e, para cada arquivo, cenário, passo, SHA-256, tamanho e comentário. Também lista o que ficou **de fora e por quê** |
| `LEIAME.txt` | O que cada arquivo é e como conferir um hash |

**Regras que o motor impõe.**

- **A credencial nunca entra.** As evidências já saem do executor sem ela (texto redigido; imagem recusada se a página a mostra). O pacote
  confere de novo: um texto de evidência que ainda tem o valor da credencial (enquanto ela está na memória) fica **inteiro de fora**, com o
  motivo `secret_found`, porque trocar o valor mudaria o hash e o arquivo deixaria de ser a evidência. Relatório, comentários e manifesto passam
  pelo redator. Depois do prazo de 4 h a credencial não está mais na memória e essa segunda conferência não tem o que procurar: vale a
  primeira.
- **Ambiente que não é local exige o aviso confirmado.** As imagens mostram o que a página mostrou e podem ter dados pessoais de verdade. A tela
  mostra o aviso e uma caixa de confirmação; o motor **recusa** (`PACKAGE_NEEDS_ACKNOWLEDGEMENT`) sem o `acknowledgeNonLocal`, e o `LEIAME.txt` e
  o manifesto dizem de que ambiente vieram.
- **Só com a execução terminada**, e só quando há resultado e relatório. Limite de 200 MB de evidências por pacote.
- **Nunca sobrescreve.** O nome é `spock-avaliacao-<id>-<aaaammdd-hhmm>.zip`; um pacote da mesma hora ganha `-2`, `-3`. O zip é montado num arquivo
  temporário na mesma pasta e movido para o nome final, então um pacote pela metade não aparece em Downloads.
- **A pasta Downloads vem do sistema.** No Windows, `SHGetKnownFolderPath` (ela pode estar redirecionada para o OneDrive ou outro disco); no Linux,
  o `XDG_DOWNLOAD_DIR` da sessão; no macOS, `~/Downloads`. Sem pasta, o motor recusa com `PACKAGE_DOWNLOADS_UNAVAILABLE` e não escolhe outro lugar.
- **O mesmo resultado dá o mesmo conteúdo:** a hora de cada arquivo no zip é a do fim da execução, não a do clique.

**Comentário em evidência.** Texto livre da pessoa sobre o que a evidência de um **passo** mostra, um por passo (texto vazio o remove), até 1000
caracteres, só neste computador. Passa pela redação antes de gravar: uma senha colada por engano é trocada por um marcador e a tela diz isso.
Fica em `comments.json` na pasta da avaliação (apagar a avaliação o apaga) e **só vale para a execução que o gerou**: rodar de novo troca as
evidências, e os comentários da anterior deixam de aparecer e de entrar no pacote. A auditoria registra os ids e o tamanho, nunca o texto.

**Protocolo** (só a interface chama; nenhum entra no Boot nem no MCP): `quality.assessment.package.preview` e `.export` (lentos: leem e conferem
todas as evidências), `quality.assessment.evidence.comments` e `.comment.set`. Auditoria: `quality.package_exported` e
`quality.evidence_commented`. Goldens: `quality-package-preview`, `quality-package-export` e `quality-evidence-comment-set`.

**Tela.** Na aba onde está a central de evidências: uma caixa de comentário sob a imagem de cada passo e o cartão "Pacote para levar", que diz
quantos arquivos, imagens e comentários vão, o tamanho, a pasta de destino e o que ficaria de fora, e salva com um botão. Depois de salvar mostra
o nome, o tamanho e a impressão do zip.

**Medido.** Motor: 19 testes novos (zip aberto e conferido contra o manifesto; arquivo largado e imagem alterada ficam de fora; senha ausente de
todos os arquivos; texto com a senha omitido; ambiente remoto recusado sem o aviso; prévia que não grava; nome que não sobrescreve; sem resultado
e com a execução rodando; comentário que grava, troca e sai; redação e auditoria sem o texto; comentário que não acompanha uma nova execução;
apagar a avaliação; protocolo com golden; resolução da pasta Downloads desta máquina). Tela: 7 testes de componente, 2 de contrato.

**Fora desta fatia, e dito com todas as letras.**

- **Não escolhe arquivos.** O pacote leva tudo o que confere; não há seleção de imagens. Quem quiser menos abre o zip.
- **Não cifra nem protege com senha.** É um zip comum, em Downloads, legível por quem usa o computador.
- **O zip e a Downloads real não foram vistos no app.** A resolução da pasta foi chamada neste computador; a gravação foi feita só em pasta de teste.
- **Linux e macOS não foram exercidos** (o `XDG_DOWNLOAD_DIR` é lido e o macOS usa `~/Downloads`, sem teste em máquina real).
- **A segunda conferência de segredo depende da credencial estar na memória**; depois de 4 h só vale o que o executor já fez.
- Publicar o zip em outro lugar (Jira, GitHub) continua sendo outra coisa: a publicação da §8.20 anexa só as imagens que a pessoa marcar.

## 9. Decisões do dono

Continuam a numeração da ADR-0011 (QD-1 a QD-3). **Respondidas em 2026-12-08: o dono aprovou a recomendação de todas, de QD-4 a
QD-12, numa resposta só.** A QD-11 (qual projeto real vale como prova) foi aprovada como critério, mas o projeto ainda não foi
indicado; isso só é necessário na fase T5.

| Id | Pergunta | Recomendação | Se for diferente |
| --- | --- | --- | --- |
| **QD-4** | A avaliação do sistema é um segundo pilar do domínio de qualidade que já existe (mesma área, contrato próprio), ou um domínio novo? | Segundo pilar | Domínio novo duplica vocabulário, área e regra de veredito |
| **QD-5** | Quem dirige o navegador: o motor, executando um plano fechado e aprovado, ou um modelo decidindo passo a passo? | O motor. Modelo no laço só no exploratório (T7), em leitura | Com o modelo no laço, a credencial e o conteúdo das páginas passam por ele, a execução deixa de ser reproduzível e o nível 1 de autonomia não basta (BP-15) |
| **QD-6** | Como o componente de navegador chega à máquina: baixado sob demanda pelo Spock (109 MB), pelo Node da pessoa (como o servidor de banco das IDEs), ou embutido no instalador? | Sob demanda, com consentimento, usando o navegador já instalado | Embutido triplica o instalador; pelo Node exige Node na máquina |
| **QD-7** | Qual modo de modelo planeja primeiro? | Sessão (a IDE da pessoa, sem chave), como nas ondas W4. Chave em T7 | Só Chave: a frente fica parada até existir chave oficial |
| **QD-8** | O Spock pode escrever em banco de teste (amplia a DD-10)? | Sim, só operações tipadas com inventário, só em conexão marcada como teste, e só depois de T5. Antes disso, dado só pela própria aplicação | Não: T6 fica só com dado criado pela aplicação |
| **QD-9** | O Spock pode subir a aplicação do projeto (rodar o comando de desenvolvimento)? | Não na primeira versão: a pessoa sobe e o Spock confere o endereço. Depois, com autorização por avaliação, como as verificações do projeto | Sim agora: é código do projeto rodando, mesma classe de risco da QD-3 |
| **QD-10** | "Qualidade" vira área própria no menu, com a Revisão de código dentro? | Sim | Fica em Projeto, com abas |
| **QD-11** | Qual projeto real e qual ambiente valem como prova do primeiro fluxo? | Um projeto seu com ambiente local e usuário de teste | Sem isso, T5 só fecha contra a aplicação de exemplo, e o pedido diz que isso não basta |
| **QD-12** | Retenção padrão das evidências | 20 avaliações por projeto e um teto de tamanho, ajustáveis | |
| **QD-14** | O Spock pode guardar imagem da tela como evidência? (decidida em 2026-12-12) | **Screenshot sim, vídeo e trace não.** A imagem é prova da implementação: tarefa de campo novo mostra o campo no layout; tarefa de bug mostra o fluxo (por exemplo, salvar funcionando). **Sem borrão** na tela nem na imagem, porque a QA valida valores e detalhe visual; só máscara pontual de segurança sobre a credencial de teste. Um card à direita mostra os logs do passo a passo até a conclusão. Retenção: a da QD-12 (20 avaliações por projeto), confirmada em 2026-12-12. O pacote exportável vai para a pasta Downloads da pessoa, e o comentário em evidência é texto local que passa pelo redator | Só texto (a situação de hoje) |
| **QD-13** | Definição de cobertura e risco no painel (decidida em 2026-12-12; a proposta está em §8.10.4) | Cobertura do **mapa**: telas e endpoints que ao menos um cenário aprovado percorre. Risco em **três sinais lado a lado** (quantas vezes o arquivo mudou, tem cenário, último resultado falhou), sem nota única; o painel mostra a data do mapa | Cobertura só dos itens do impacto, ou as duas contas |
| **QD-15** | Para onde o Spock publica relatório e defeitos? (decidida em 2026-12-12) | **Jira primeiro**, com prévia, confirmação explícita e histórico; exige criar o caminho de escrita na integração do Jira, que hoje só lê. **Feita no motor e na tela (2026-12-12), nunca contra um Jira de verdade** ([seção 8.20](AVALIACAO_DO_SISTEMA.md)) | Só exportar pacote, ou GitHub |
| **QD-16** | Amostra mínima para o gráfico de tendência (decidida em 2026-12-12) | 10 execuções; abaixo disso só a tabela de contagens | 5 execuções, ou nunca |

Decisões já abertas que tocam esta frente, sem bloqueá-la: DD-2 (a auditoria não diz quem aprovou), BP-15 (autonomia acima
do nível 1), chave oficial (modo Chave e evals), D2 do workspace (Playwright nos testes do próprio Spock, que é outra coisa).

## 10. Riscos e o que este documento não prova

- **Planos que não batem com a tela.** É o risco principal do desenho. Mitigado pela leitura da aplicação antes de planejar e
  por "bloqueado" como resultado; só a fase T3 mede o quanto.
- **Aplicações que leem com POST** (GraphQL, buscas). A regra de escrita declarada as trataria como alteração. Precisa de uma
  exceção por origem e caminho, a desenhar em T2.
- **Login por provedor externo, segundo fator e CAPTCHA.** Fora da primeira versão. Segundo fator só com a pessoa digitando o
  código na hora; CAPTCHA o Spock não contorna.
- **Guarda de rede por nome.** Ver o limite em 5.3.
- **Peso e licença do componente de navegador.** Medido só no Windows; a análise de licença não foi feita.
- **Sem sandbox.** Continua valendo o que a revisão já declara.
- **A medição da seção 5.1 é uma execução**, numa máquina, contra uma página de três telas. Mostra que o mecanismo existe,
  não que aguenta uma aplicação real.
- **A auditoria leu o `master` de 2026-12-07.** Há trabalho em outras branches (busca, conformidade) que não entrou na matriz.

## 11. Os critérios de aceite do pedido, por fase

| Critério do pedido | Fase |
| --- | --- |
| 1 a 4: selecionar projeto, identificar ambiente, validar endereço, credenciais temporárias | T1 |
| 5 a 7: conhecer a estrutura, recuperar regras, identificar funcionalidades e jornadas | T3 |
| 8 e 9: o planejador cria cenários; a pessoa revisa e aprova | T4 |
| 10 a 12: executar um fluxo real, coletar evidências, o juiz avalia | T2 (plano à mão) e T5 (plano gerado) |
| 13 a 15: relatório, descarte das credenciais, consulta posterior sem segredo | T5 |
| 16 a 22: conexão autorizada, necessidades de dados, plano, aprovação, dados isolados, uso, limpeza | T6 |

O primeiro fluxo só é declarado validado quando os critérios 1 a 15 passarem num projeto real, sem etapa simulada.
