# Roadmap de evolução do SPOCK como hub de inteligência

> Parte do estudo [Engineering Intelligence Hub](README.md) (2026-11-16). **Recomendação, não plano aprovado.** Cada
> iniciativa precisa de aprovação do dono, uma por vez, em PR próprio contra `master`, como nas fases anteriores.
> Reconcilia o roadmap recomendado pela auditoria estratégica de 15/11 (removida do repositório em 2026-11-24; está no histórico do git):
> nenhum P0 ou P1 de lá foi descartado; o §7 registra o que mudou de lugar e por quê.

## 1. Visão geral da sequência

```text
P0  Integridade (pré-requisito do hub)  H0-1 … H0-8
        │
P1  Context Foundation     F1 identidade estável → F2 Context Engine → F3 MCP v2 → F4 política por destino
        │                                   │
P1  SPOCK Connect          C1 modo bloco → C2 Claude Code → C3 Cursor + Codex → C4 diagnóstico → C5 homologação
        │
P1  Enterprise Intelligence  E1 catálogo + ferramentas de gestão → E2 Jira completo → E3 frescor
        │
P1/P2 Delivery Verification  D1 Git/GitHub tipados → D2 pacote de tarefa → D3 verificador ; D4 arquitetura existente
        │
P2  Qualidade do RAG · Copilot/Gemini · Azure DevOps · cliente MCP · metadados de banco · pacotes
P2/P3 Portfólio na IDE · Modelo C · identidade · escrita controlada
```

Maior valor por esforço, nesta ordem: **H0-1/H0-2** (fecham o risco que o hub amplifica), **F1+F2+F3+C2** (o cenário 1,
2 e 3 no Claude Code, a ferramenta que o dono já usa), **E1** (gestão na IDE com dados que já existem), **C3**, **D1-D3**.

## 2. P0: integridade

Formato compacto: cada linha tem problema, origem, situação, solução, reuso, dependências, risco, complexidade, valor e
critério de aceite.

| Id | Problema | Origem | Situação | Solução | Reutiliza | Depende | Risco | Compl. | Valor | Aceite |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| H0-1 | MCP sem vínculo expõe todos os projetos | R-11, P1-6 da auditoria | Feito (#120) | Recusar iniciar sem `--project`/`--project-dir`; erro tipado; `list_projects` só do escopo | `McpOptions`, `McpProjectResolver` | — | Quebrar configurações "Todos" já copiadas; mitigação: mensagem com o comando novo | Baixa | Alto | Teste que falha hoje: servidor sem argumento não lista projeto nenhum |
| H0-2 | Composição do MCP diverge (sem política de edição, sem histórico de riscos, state sem nuvem) | P2-10 da auditoria; MCP-2 neste estudo | Feito (#120) | Fábrica comum usada por `Program.cs` e `McpEntry.cs` | `LocalEngine` | — | Regressão no sidecar; mitigação: testes de composição | Baixa-média | Alto | Teste: edição comercial bloqueia Terraform também pelo MCP; serviços do MCP iguais aos do sidecar |
| H0-3 | Teto de tokens cortado em silêncio no Python | P0-2, R-05 | Feito: o Python usa o teto que o motor envia e recusa um acima da faixa | Remover `MAX_TOKENS` fixo; validar o teto recebido contra o intervalo do motor | `ModelBudgets`, `WorkflowRequests` | — | — | Baixa | Médio | Teste de contrato com 50.000 tokens aplicado de fato |
| H0-4 | IaC com AssumeRole usa o perfil de origem | P0-1, R-01 | Feito: o motor assume o papel e passa as credenciais temporárias só ao processo da IaC; validado em conta real em 16/11 | Credenciais temporárias do STS no motor, ou perfil efêmero com `role_arn` | `AwsCredentials` (leitura já assume) | — | Credencial em log; redação existe | Baixa-média | Alto | `sts get-caller-identity` pelo processo da IaC devolve o ARN do papel |
| H0-5 | Processos filhos herdam segredos do motor | R-10, P1-6 | Feito: a regra do terminal (nomes com cara de segredo ficam de fora) vale para todo filho do motor, com exceção nomeada por ferramenta | Filtro no `SystemProcessRunner` e no Python | Filtro do terminal | — | Ferramenta que precisava de variável herdada; lista por ferramenta | Baixa | Alto (pré-requisito de hooks e cliente MCP) | Teste: variável `SPOCK_TEST_SECRET` não chega ao filho |
| H0-6 | Decisões de identidade e licença tratadas como aprovadas; edição não passada no CI | P0-3, R-02 | Aberto | Decisões do dono; depois, CI de release com `SpockEdition` obrigatório | — | Dono | Mudar identidade sem aprovação | Baixa | Alto | Build de release falha sem edição |
| H0-7 | Nada com modelo rodou com chave real | P0-4, C-17 | Parcial: `scripts/live-validation.py` existe e a campanha de 26 a 29/11 rodou com dois provedores por um gateway ([validacao-real.md](../validacao-real.md)); falta chave oficial, o terceiro provedor e medir o juiz | `scripts/live-validation.py` com orçamento pequeno | Testes `*LiveTests` | Chaves do dono | Custo pequeno | Baixa | Alto | Relatório com fluxos, tokens, latência e falhas |
| H0-8 | Fronteiras sem ADR | P1-1 da auditoria; este estudo | Parcial: 0009 aceita; 0010 e 0011 implementadas; 0002 a 0008 seguem "proposta", embora 0002, 0003 e 0004 já estejam no código | Aprovar ADR-0002 a 0008 e escrever as duas da auditoria (execução e IA) | — | Dono | — | Baixa | Médio | ADRs com status "aceita" ou "rejeitada" |

## 3. P1: Context Foundation

### F1 Identidade estável do projeto
- **Problema:** o id é o hash do caminho; clone, worktree e outra máquina viram outro projeto; configuração por caminho absoluto.
- **Origem:** §6.6 do pedido; `WorkspaceAuthorizer.cs:78-82`.
- **Capacidade:** `project.id` no `mariliz.yaml`, registro local `stableId → caminhos`, resolução por `--project-dir`.
- **Reutiliza:** `WorkspaceAuthorizer`, `FileWorkspaceRegistry`, `DeclaredConfig`, plano com diff (o id entra por plano aprovado).
- **Mudanças:** campo novo na declaração; migração que preserva os dados em `projects/<p-hash>/`.
- **Dependências:** H0-1. **Riscos:** fork com o mesmo id (aviso pelo remoto). **Complexidade:** média. **Valor:** alto.
- **Aceite:** o mesmo repositório em duas pastas resolve para o mesmo projeto, cada uma com estado Git próprio; pasta sem id recusa.
- **Métrica:** zero resoluções ambíguas nos testes de cenário.
- **Estado:** feito. `project.id: spk-<ULID>` entra no `mariliz.yaml` pelo plano (no arquivo novo ou como edição pontual
  aprovada); o id proposto fica no registro local até ser aplicado. O MCP aceita `--project spk-…` (toda cópia autorizada
  com esse id; a pasta da IDE escolhe a cópia) e `--project-dir` (sobe até o `mariliz.yaml`; sem id, recusa). O
  `p-<hash>` segue como chave dos dados de cada cópia: nada foi migrado. Ficam para depois o aviso de remoto Git
  diferente (fork), o id na tela e o comando da tela de Agentes com `--project-dir` (C2).

### F2 Context Engine e modelo canônico
- **Problema:** cada consumidor monta contexto do seu jeito; sem orçamento comum, proveniência tipada nem frescor.
- **Capacidade:** serviço `.NET` com intenções `bootstrap`, `development`, `management`, `infrastructure`, `delivery`, `investigation`
  e o argumento opcional `focus` (arquivo, pasta ou item) em `development` e `investigation`.
- **Reutiliza:** `ProjectBriefing`, `ContextReviewService`, `ManagementService`, `DecisionMemory`, rota de busca do Python.
- **Dependências:** F1. **Riscos:** virar segundo motor; mitigação: o engine só compõe, não calcula. **Complexidade:** média.
- **Aceite:** `bootstrap` ≤ 1.500 tokens em três projetos reais; cada item com `source`, `classification`, `observedAt`, `freshness`.
- **Métrica:** tokens e latência por intenção.
- **Estado:** entrega 1 feita: `ContextEngine` (`Mariliz.Application/Context/`) com o modelo de item (origem, classificação,
  data, frescor), orçamento com `omitted[]`, `contextVersion` e a intenção `bootstrap`; `mariliz context <pasta>` na CLI.
  Medido em três pastas reais (um projeto de homologação, o próprio SPOCK e uma worktree dele): 143 a 153 tokens, menos de 1 s com o
  processo inteiro. Depois vieram `architecture` (W1-3), na entrega 2 as quatro abaixo e, na entrega 3, `investigation` e o `focus`.
  Um nome que não seja uma das sete intenções é erro `CONTEXT_INTENT_UNKNOWN`.
- **Entrega 2 (2026-12-01): `development`, `management`, `infrastructure` e `delivery`.** O engine continua só compondo: cada
  intenção lê o que um serviço já guarda e não calcula nada novo (a partir de agora o `ContextEngine` é `partial`, uma intenção por
  arquivo, e lê de um `ContextSources` opcional, que quem monta o motor passa). Todo item tem `source`, `classification`, `observedAt`
  e `freshness`; o orçamento padrão é o do estudo (6.000, 3.000, 3.000 e 4.000 tokens) e o que não cabe vai para `omitted[]`.
  O `bootstrap` não mudou de comportamento nem de tamanho (a única mudança no caminho dele é ler o perfil uma vez, não duas) e o hook
  de sessão monta o engine sem as fontes novas, como antes.
  - `development`: restrições de versão, tecnologias e comandos do perfil, divergências do Harness e as 5 decisões mais recentes
    (`DecisionMemory`; as decisões entram na versão do contexto). Sem `focus`, não busca trechos de código nem filtra por arquivo ou
    módulo: a limitação manda para `search_project`, `spock_architecture_reference` e `spock_work_item_context`; com `focus`, ver a
    entrega 3.
  - `management`: fontes com a data da última sincronização **completa**, indicadores, os 5 riscos mais graves e marcos, tudo do
    `ManagementService` já filtrado para a IDE (mesmo texto do `project_briefing`). A fonte fechada (`none`) não aparece, só é contada.
    Chave e título dos itens de cada risco só saem se todas as fontes abertas liberam `items` ou mais, porque o risco junta itens de
    fontes diferentes; saem entre aspas, marcados como texto da fonte, sem instrução e sem segredo. Fonte sem sincronização
    aparece sem data e com frescor `unknown`; sincronização que falhou deixa os números `stale` e diz a data da última completa.
  - `infrastructure`: leituras cloud que o vínculo libera aos agentes (e as que não libera), situação das conexões, layout de IaC e
    a última validação, plano, drift e aplicação que a pessoa fez no Spock, com o que a política de aplicação diria do plano
    (`IacApplyPolicy`). Nunca roda ferramenta nem lê a conta. State e backend ficam em `iac_state` (a leitura pode rodar git).
  - `delivery`: a revisão mais recente da Qualidade, como `spock_delivery_check` sem argumentos (um teste compara os ids): estado,
    item de origem, pendências, o que não dá para provar, verificado e decisões da pessoa. A política do vínculo manda como na
    ferramenta: abaixo de `items` o item de origem não é entregue; o texto dos critérios só no `full`.
  - **Dado que falta vira limitação dita**, nunca pacote inventado: sem fonte montada, sem integração, sem revisão, sem decisão, sem
    IaC. O texto de terceiros e as mensagens de ferramentas passam por redação que troca só o trecho com cara de segredo.
  - **Frescor, decisões desta entrega (não vêm do estudo):** plano de IaC 24 h (a vida do plano na política de aplicação), demais
    operações de IaC 7 dias, revisão da Qualidade 24 h (é um retrato), dados de gestão 24 h (como já era), perfil 7 dias.
  - **Exposição:** `mariliz context <pasta> --intent <nome>` aceita as seis intenções (a CLI já aceitava o argumento; ele agora
    funciona e o orçamento padrão acompanha a intenção). `spock_context_bootstrap` ganhou o argumento opcional `intent` (padrão
    `bootstrap`; `architecture` não é oferecida ali, e `investigation` passou a ser na entrega 3) e o schema
    `spock_context_bootstrap.output.schema.json` lista as intenções e seções. A trilha de auditoria registra `intent` só quando não é o
    bootstrap.
  - **Medido** (projeto temporário com dados semeados: 12 decisões, 2 fontes GitHub, 2 contas cloud, 4 operações de IaC e uma revisão com
    6 achados e 5 critérios; tiktoken): `bootstrap` 523 tokens, `architecture` 1.354, `development` 845, `management` 411,
    `infrastructure` 641, `delivery` 1.036, todos dentro do orçamento e sem `omitted`. Sem dados (CLI em projeto temporário e no
    próprio repositório): `bootstrap` 139 a 148 tokens, como na entrega 1; as demais, 81 a 199. Com a CLI inteira (processo, JIT e
    leitura do disco) cada chamada leva de 0,8 a 1,3 s; dentro do processo, a composição leva de 11 a 42 ms depois da primeira
    (26 a 463 ms na primeira, com o tiktoken). A lista de ferramentas do MCP cresceu 812 bytes (descrição, `intent` e o schema).
  - **Não verificado:** nenhuma IDE real chamou `spock_context_bootstrap` com `intent`, nem se o agente segue o que o pacote diz;
    Jira, GitHub, nuvem e OpenTofu reais (tudo com dados semeados e provedores falsos); a revisão da Qualidade com modelo; a
    medição nos três projetos reais de stacks diferentes (foram dois temporários e este repositório); nenhum teste de carga do MCP
    nem comparação de latência do hook antes e depois (o hook não monta as fontes novas, e o que mudou no `bootstrap` é uma leitura de
    arquivo a menos). A tela não usa as intenções novas.
  - **Fica de fora:** o `focus` por módulo (o do estudo também previa); `changes` e a previsão no `management`; state, backend e
    travas da IaC; o sidecar (`Program.cs`) segue montando o engine só para o bootstrap. Resolvido na entrega 3: `investigation`, o
    `focus` por arquivo, pasta e item, a evidência por busca e o contexto do item no `development`.
- **Entrega 3 (2026-12-01): `focus` e `investigation`.** Mesma regra: o engine só compõe, e o que falta vira limitação dita.
  - **`focus`** (argumento opcional de `development` e `investigation`; as demais intenções o recusam com `INVALID_ARGUMENT`): um
    caminho do projeto (arquivo ou pasta) ou a chave de um item (`PROJ-123`, `#45`, `45`). Antes de qualquer leitura ele é
    validado: vazio, com mais de 300 caracteres, com caractere de controle ou de curinga, começando com `-` ou `~`, com `..`, com `:`
    fora de um caminho absoluto ou absoluto fora do projeto é recusado com `INVALID_ARGUMENT` (o absoluto dentro do projeto vira
    relativo). `ContextPackage.Focus` e o JSON (`focus: {kind, value}`) dizem o foco já normalizado; sem foco o pacote é byte a byte o de
    antes. O foco entra na versão do contexto.
  - **Arquivo e pasta:** o motor confere a existência (`Files`; sem ela, o caminho segue não conferido) e busca no mesmo índice de
    `search_project` (agora o serviço `ProjectIndexSearch`, compartilhado: mesma conferência de cada trecho contra as regras de
    conhecimento de agora, mesmo filtro de stacks) com os termos do nome do foco (o arquivo sem extensão; a pasta dele junto quando o
    nome é genérico, como `index.ts`). Até 5 trechos (8 na `investigation`), cada um com `path:linha (título)`, "no foco" quando está
    dentro do caminho, o começo do texto entre aspas, `source` `repo`, `classification` `discovered`, `observedAt` = a data de
    indexação e `freshness` `stale` se o arquivo mudou depois (ou `unknown` sem data). Só arquivos do projeto: decisões, referências da
    Organização e análise de arquitetura não entram na evidência. Caminho que não existe: limitação, sem busca.
  - **Item:** o contexto sai da mesma regra de `spock_work_item_context` (agora `WorkItemLookup`, compartilhada): só de vínculo com
    `ide` em `items` ou mais; metadados (título, tipo, situação, prioridade, prazo, marcos, bloqueios, pai, rótulos, endereço) a
    partir de `items`, e a descrição só em `full`, com os mesmos teto e marca de truncamento, entre `<<<`/`>>>` e marcada como texto da
    fonte (um `>>>` dentro dela é desfeito para não fechar o bloco). Frescor: `stale` se a sincronização passou de 24 h ou a última
    não terminou. A evidência busca a chave (a do Jira é um identificador que o índice acha) e o título; o número do GitHub sozinho
    não busca nada. Item de vínculo fechado, ou não sincronizado: limitação, e o título que a política não libera nunca vai à busca.
  - **Sem índice, sem resultado, busca indisponível ou com falha:** limitação dita (cada caso com o seu texto), nunca trecho
    inventado. Orçamento: a ordem é a prioridade (foco e evidência logo depois das restrições de versão), e o que não cabe vai para
    `omitted[]`.
  - **`investigation`** (8.000 tokens por padrão): o estudo só lista as peças (evidência ampla, mudanças, decisões, gestão,
    infraestrutura, sinais) e o orçamento, sem o recorte de cada uma; esta é a versão mínima que se defende, só com o que as outras
    intenções já compõem, na ordem em que uma investigação as consulta: restrições de versão; o `focus`, se houver (sem ele, a
    limitação diz que não há busca); o estado da última revisão da Qualidade e o que está pendente nela (achados bloqueantes,
    verificações que falharam, critérios sem evidência, pela política do vínculo, como na `delivery`); as 10 mudanças mais recentes que
    o Spock registrou (revisões do Harness e execuções, da linha do tempo); a IaC (plano, drift, aplicação e validação como na
    `infrastructure`); as 5 decisões mais recentes; e a gestão inteira como na `management` (fontes e frescor, indicadores, riscos,
    itens dos riscos, marcos). Nada novo é calculado e nada roda git: o que mudou no código é `spock_git_changes`, e a limitação diz isso.
    Escolhas para o dono confirmar (ver Pendências): o recorte acima, o `focus` na `investigation` e deixar de fora da linha do
    tempo as mudanças do perfil, as integrações e os riscos.
  - **Unificação:** `ReleaseOf` e o texto de estado da entrega saíram de `DeliveryCheckTool` e da `delivery` para `DeliveryRelease`
    e `DeliveryStateText` (uma regra só, usada pelos dois). A única diferença visível: na ferramenta, o lembrete de assinatura passou de
    "Só a pessoa a assina, na tela Qualidade: não a trate como aprovada." para o mesmo texto com ponto e vírgula, que é o do pacote.
  - **Exposição:** `mariliz context <pasta> --intent <nome> [--focus <valor>]` (a CLI sobe o Python da busca só quando há foco e o
    encerra ao fim); `spock_context_bootstrap` aceita `intent: investigation` e o argumento `focus` (descrição, schema de entrada e o
    de saída em `contracts/schemas/mcp/spock_context_bootstrap.output.schema.json`, mais `connection.json`). O runtime de IA passou a
    devolver `indexedAt` por trecho na busca (a data que o índice já guardava por documento); `search_project` ainda não repassa
    esse campo à IDE. A trilha `ide.context_read` grava `intent` e `focus` com o tipo do foco (`file`, `folder`, `item` ou `path`),
    nunca o valor.
  - **Medido** (projeto temporário com 12 decisões, GitHub em `items` e Jira em `full` com um item, 2 contas cloud, 4 operações de
    IaC, uma revisão com 6 achados, 5 critérios e 2 verificações, 6 execuções e 9 trechos indexados; índice trocado por respostas
    prontas): sem foco, `bootstrap` 524 tokens, `development` 623, `management` 598, `infrastructure` 587, `delivery` 864 e
    `investigation` 2.048; com foco, `development` 1.005 (arquivo), 1.012 (pasta) e 1.179 (item `full`), `investigation` 2.602, 2.618
    e 2.776; nada de `omitted`. Composição dentro do processo: 5 a 8 ms nas intenções simples, 29 ms na `investigation`, 12 a 55 ms
    com foco (a primeira chamada é mais lenta). Pela CLI inteira, no próprio repositório (sem índice montado): 0,33 s sem foco,
    cerca de 2,0 s com foco válido (1,7 s é a subida do Python) e 0,12 s com foco recusado.
  - **Verificado:** a busca de verdade (Python do aplicativo) ponta a ponta com a data de indexação, na `development` e na
    `search_project`; o foco recusado não abre o projeto nem chama o índice; o contexto do item igual ao da ferramenta.
  - **Não verificado:** IDE real, Jira e GitHub reais (itens semeados), um índice grande de projeto real (a qualidade da evidência
    por termos do nome do foco só foi vista em dados de teste: ela é aproximação e a limitação diz isso), o foco por item sem item
    sincronizado numa conta real, a `investigation` numa investigação de verdade e se um agente a usa melhor do que a `delivery` e a
    `management` separadas. A tela não usa as intenções.

### F3 MCP v2
- **Problema:** saída só texto; sem bootstrap; sem proveniência; lista de ferramentas fixa; protocolo 2025-06-18 com a spec atual em 2026-07-28.
- **Capacidade:** `spock_context_bootstrap`, `structuredContent` + texto, erros tipados, `tools/list_changed`, auditoria em todas, plano de versão do protocolo.
- **Reutiliza:** `Mcp/` inteiro.
- **Decisão pendente:** manter implementação própria ou adotar o SDK oficial C# (DD-5).
- **Dependências:** H0-1, H0-2, F2. **Complexidade:** média. **Valor:** alto.
- **Aceite:** fixtures de contrato por ferramenta em `contracts/schemas/mcp/`; Claude Code e Cursor exibem a resposta (Cursor descarta resultado só estruturado: sempre mandar texto junto).
- **Estado:** DD-5 decidida (ADR-0009): o protocolo passa a ser o SDK oficial (`ModelContextProtocol.Core` 2.4.0); o
  servidor próprio fica registrado na ADR para restauração. Entrega 2: `spock_context_bootstrap` (primeira ferramenta da
  lista), com texto e `structuredContent` juntos, `outputSchema` e o contrato em
  `contracts/schemas/mcp/spock_context_bootstrap.output.schema.json`; linhas com cara de segredo saem redigidas também
  no JSON. Erros tipados e auditoria: estado de 2026-11-30. `tools/list_changed` e o contrato das demais ferramentas:
  estado de 2026-12-01, mais abaixo.

### F4 Política por destino
- **Problema:** um booleano por vínculo (RT-50).
- **Capacidade:** `management`, `knowledge`, `workflow`, `assistant`, `ide` (com níveis).
- **Reutiliza:** `ContextualizationPolicy`, consumidores existentes. **Dependências:** — . **Complexidade:** baixa-média.
- **Aceite:** testes por destino; `ide: summary` como padrão; migração de `FeedsKnowledge`.

## 4. P1: SPOCK Connect

| Id | Entrega | Reutiliza | Depende | Aceite |
| --- | --- | --- | --- | --- |
| C1 | Modo `block` no plano (Markdown, JSON, TOML), escopo gravável dos adaptadores, `aiEnvironments` como lista | `PlanBuilder`, `ManagedLockFile`, `SettingsMerger`, `ManagedScope` | F1 | Conteúdo fora do bloco intacto em 100% dos testes; edição dentro vira conflito; replano sem mudança |
| C2 | Adaptador Claude Code: bloco no `CLAUDE.md`, `.mcp.json`, `SessionStart` e `UserPromptSubmit` chamando `spock context session/prompt`, lançador `spock` | Catálogo `Assets/`, hook atual, `IdeConnection` | C1, F2, F3, DD-6 | **Cenários 1, 2 e 3** num projeto real |
| C3 | Adaptadores Cursor (`.cursor/rules/spock.mdc`, `.cursor/mcp.json`, `sessionStart`) e Codex (bloco no `AGENTS.md`, `.codex/config.toml`, hooks) | C1, `HarnessInventoryReader` (já lê AGENTS.md e Codex) | C2 | **Cenários 4 e 5**; limitação "sem hook por prompt" exibida para o Cursor |
| C4 | Diagnóstico de IDE na tela; evals `EV-CTX-001..003`, `EV-CTX-SEC`; eventos `ide.bootstrap`, `ide.denied` | Auditoria, evals | C2 | Tela mostra última consulta, versão do contexto e divergências por IDE |
| C5 | Homologação multi-IDE com roteiro (como a de 16/11) | — | C3, H0-7 | **Cenário 6** e relatório com tokens e latência por IDE |

**Estado do C1:** feito. `ManagedRegion` gerencia um trecho em Markdown (marcadores `spock:begin`/`spock:end`), uma
chave própria em JSON (sem comentários, que a regravação apagaria) e uma tabela própria em TOML; formato que não dá
para editar com segurança vira conflito. O plano e o lock comparam só o trecho (modos `block`, `json-key`,
`toml-table`, campo `region` no lock), o fim de linha do arquivo da pessoa é mantido, e o escopo gravável inclui
`CLAUDE.md`, `AGENTS.md`, `.mcp.json`, `.cursor/mcp.json`, `.cursor/hooks.json`, `.cursor/rules/`, `.codex/config.toml`
e `.codex/hooks.json`. `aiEnvironments` aceita lista. Tirar só o trecho quando um componente é dispensado fica para o
C2, que é o primeiro a compor trechos.

**Estado do C2:** DD-6 decidida em 2026-11-17. Entrega 1 feita: o motor aceita `version` e `context session` (o que o
hook de sessão chama; pasta fora do Spock ou erro viram aviso com código 0) e recusa argumento desconhecido em vez de subir
como sidecar; o lançador `spock` (`desktop/launcher`, Rust, sem dependências) acha o `mariliz-runtime` ao lado ou na pasta
de cima e repassa argumentos e stdio; o instalador do Windows copia o lançador para `bin\` e põe só essa pasta no PATH do
usuário (e tira na desinstalação); no Linux o `.deb` leva `spock` para `/usr/bin` (não verificado num pacote). Entrega 2
feita: a descoberta detecta o lançador (`spock version`); o Harness do Claude Code grava o bloco no `CLAUDE.md`
(`mariliz.ide.claude-bootstrap`), a chave `spock` no `.mcp.json` (`mariliz.ide.mcp`, `spock mcp --project-dir .`) e o hook
`SessionStart` (`mariliz.hook.session`, `spock context session`) no mesmo `.claude/settings.json` do hook de política; sem o
lançador, entra só o bloco e o plano diz por quê, e numa máquina sem ele nada do que a equipe versionou é apagado;
dispensar um componente tira só o trecho dele, se ninguém o editou. A tela de Agentes usa `spock` nos passos de cada IDE
quando o lançador está instalado (procura no PATH e em `bin\` ao lado do motor) e avisa quando não está.

**Homologação do cenário 1 (2026-11-18, master `09d7e4d`, com os nomes `spock` do #132):** motor e lançador gerados do
master, lançador só no PATH do processo de teste (sem instalar), projeto Node descartável. O plano para `claude-code`
detectou o lançador (sem `LAUNCHER_MISSING`) e gravou `spock.yaml` e `spock.lock` com cabeçalho Spock Studio, o bloco
`spock.bootstrap` no `CLAUDE.md`, o servidor `spock` no `.mcp.json` e o `SessionStart` ao lado do hook
`spock-policy.py`; a validação passou. `spock context session` devolveu o contexto de abertura (identidade, conexões,
Harness com 11 componentes íntegros) com código 0 e registrou `ide.bootstrap`. `spock mcp --project-dir .` respondeu
`initialize`, listou as 12 ferramentas, e `spock_context_bootstrap` devolveu 4 itens sem omissões e registrou
`ide.context_read`, com o mesmo `contextVersion` do hook. O Claude Code 2.1.326 reconheceu o servidor do `.mcp.json` como "Pending approval": na primeira
sessão interativa a pessoa aprova o servidor do projeto uma vez, como para qualquer `.mcp.json`. Ficaram de fora: a resposta
de um modelo numa sessão logada (o CLI fora do app não tinha login) e o instalador de verdade (validado antes só como
pacote).

**`contextVersion` e o lock (decidido pelo dono em 2026-11-18):** o lock não guarda a versão do contexto. A parte do
Harness da versão (componentes com versão, ambiente, especificação, dispensados) já vem do lock e da declaração, e os
arquivos que o Spock grava para a IDE (bloco, `.mcp.json`, hooks) não dependem de vínculos, políticas nem nomes de
conexão. Guardar a versão faria cada mudança de vínculo deixar um plano só com o lock. O critério do cenário 1 passa a ser:

- o `ide.bootstrap` do hook e o `ide.context_read` do MCP registram o mesmo `contextVersion`, o que a homologação acima
  mostrou;
- a versão muda quando uma aplicação muda o lock ou a declaração, ou quando um vínculo ou uma política muda;
- ela não muda com sincronização, edição à mão ou replano vazio (`ContextEngineTests`).

A versão volta a ser gravada nos arquivos projetados quando o bloco passar a citar conexões (C3 e C4), porque aí ela
indica arquivo de IDE desatualizado.

**Hook por prompt (2026-11-18):** feito como pede o §6 de `CONTEXT_PERSISTENCE_AND_ADAPTERS.md`, sem modelo e sem busca,
por isso sem depender da intenção `development` (a anotação anterior estava errada). O componente `mariliz.hook.prompt`
grava o `UserPromptSubmit` (`spock context prompt`, prazo de 5 s) no mesmo `.claude/settings.json` e pode ser dispensado
sozinho. O hook de sessão guarda, por sessão da IDE e fora do repositório (`<dados>/ide-sessions`), a versão do contexto e
as fontes já velhas na abertura. A cada prompt saem só três tipos de linha, cada um uma vez por sessão: o contexto mudou no
Spock, uma fonte ficou velha durante a sessão, ou o assunto (gestão, com integração vinculada; arquitetura;
infraestrutura) pede uma ferramenta do Spock. O teto é de 900 caracteres (cerca de 300 tokens), e no resto não sai nada.
Sem `session_id`, fora de projeto do Spock ou com erro, o hook fica em silêncio com código 0. A trilha registra
`ide.prompt` com os sinais, nunca o texto do prompt. Medido pelo lançador num projeto descartável, com a máquina carregada
(o motor sem trabalho subia em 90 a 190 ms): cerca de 310 ms por prompt, dos quais uns 120 ms são a primeira inspeção do
Harness. Sem o tiktoken, que o aviso não usa, o tempo caiu a um terço do hook de sessão.

**Estado do C3 (2026-11-18):** o C3 sai em três entregas: Codex, Cursor e skills em `.agents/skills`.

A **entrega 1 (Codex)** está feita, conferida contra a documentação oficial do Codex de 2026-11-18:

- O Codex passa a ser um ambiente suportado e recebe quatro componentes, cada um só no trecho do Spock:
  - `mariliz.ide.codex-bootstrap`: o mesmo bloco `spock.bootstrap` no `AGENTS.md`;
  - `mariliz.ide.codex-mcp`: `[mcp_servers.spock]` no `.codex/config.toml`, com `spock mcp --project-dir .`;
  - `mariliz.hook.codex-session` e `mariliz.hook.codex-prompt`: `SessionStart` e `UserPromptSubmit` no `.codex/hooks.json`.
    É o mesmo formato do `.claude/settings.json`, e o Codex aceita o texto do hook na saída padrão, então os comandos são
    os mesmos.
- **Codex como único ambiente:** o projeto recebe só essas peças, a declaração e o lock, sem nenhum arquivo do Claude
  Code. O plano avisa (`ENVIRONMENT_PARTIAL`) que agentes, regras, o hook de política e a especificação ainda são só do
  Claude Code (a skill do contrato chegou na entrega 3). As avaliações de regras e requisitos do Claude Code não se aplicam.
- **Equipe com os dois:** quem usa os dois declara `aiEnvironments: [claude-code, codex]` no `spock.yaml`, e o Codex entra
  sem tocar no que o Claude Code já tem.
- **Confiança:** o plano lembra que o Codex só lê `.codex/` em projeto confiável e que cada hook precisa ser revisto com
  `/hooks`. As duas coisas são da pessoa.

Homologado pelo lançador num projeto descartável, sem o Codex instalado:

- o plano mexeu só no `AGENTS.md`, no `.codex/config.toml`, no `.codex/hooks.json`, na declaração e no lock;
- os hooks responderam à entrada no formato do Codex, com `cwd` numa subpasta e sem `CLAUDE_PROJECT_DIR`;
- o servidor MCP achou o projeto subindo de uma subpasta. A documentação não diz em que pasta o Codex sobe o servidor
  quando falta `cwd`.

A **entrega 2 (Cursor)** está feita, conferida contra a documentação oficial do Cursor de 2026-11-18. O Cursor passa a ser
um ambiente suportado e recebe três componentes:

- `mariliz.ide.cursor-rule`: `.cursor/rules/spock.mdc` com `alwaysApply: true`. É um arquivo do Spock; o texto pede para
  chamar `spock_context_bootstrap` de novo numa sessão longa, porque o Cursor não avisa a cada prompt.
- `mariliz.ide.cursor-mcp`: a chave `spock` no `.cursor/mcp.json`, com `spock mcp --project-dir ${workspaceFolder}`. O
  Cursor resolve a variável como a raiz do projeto, então o servidor não depende da pasta em que sobe.
- `mariliz.hook.cursor-session`: `sessionStart` no `.cursor/hooks.json`, que tem formato próprio
  (`{"version": 1, "hooks": {"sessionStart": [{"command", "timeout"}]}}`). O comando é `spock context session --ide cursor`,
  que responde no JSON que o Cursor lê (`{"additional_context": ...}`) e acha a pasta por `workspace_roots`.

O plano registra `PROMPT_HOOK_UNAVAILABLE`, porque o Cursor não tem hook por prompt que injete contexto. Também lembra que
o Cursor só roda hooks de projeto em workspace confiável e pede aprovação antes de cada ferramenta MCP. Um projeto pode
declarar os três ambientes em `aiEnvironments`, e cada IDE recebe só as peças dela.

Homologado pelo lançador num projeto descartável, sem o Cursor instalado:

- o plano mexeu só em `.cursor/` e nos arquivos do Spock, preservando os hooks e servidores da equipe;
- o hook respondeu em JSON com o contexto de abertura;
- o MCP achou o projeto pelo caminho absoluto, subindo fora da pasta.

A **entrega 3 (skills)** está feita, conferida contra a documentação oficial do Codex e do Cursor de 2026-11-18:

- **Onde as IDEs leem skills:**
  - o Codex lê `.agents/skills/<nome>/SKILL.md` em cada pasta, da atual até a raiz do repositório;
  - o Cursor lê `.agents/skills` e `.cursor/skills` e, por compatibilidade, também `.claude/skills`;
  - nos dois, o frontmatter traz `name` e `description`, e no Cursor o `name` tem que ser igual ao nome da pasta.
- **O componente novo:** `mariliz.skill.agents-harness-contract` grava a mesma skill do contrato de evidência em
  `.agents/skills/spock-harness-contract/SKILL.md`.
- **Quando entra:** quando o Codex está entre os ambientes, ou quando o Cursor está sem o Claude Code. Com o Claude Code e o
  Cursor juntos, o Cursor já lê `.claude/skills`, e a segunda cópia apareceria duas vezes.
- **Quem é dono de `.agents/`:** a pasta continua sendo do instalador da especificação (`.agents/.skill-lock.json`) e da
  equipe. O escopo gerenciado abre só a pasta da skill do Spock.
- **Especificação:** com o Claude Code e o Codex juntos, o plano registra que `.claude/skills/tlc-spec-driven`, que o Codex
  não lê, continua só no Claude Code.

A **escolha de vários ambientes na tela** também está feita:

- **Tela:** a jornada Configurar marca as IDEs com caixas de seleção. O ponto de partida é a declaração; sem ela, as IDEs
  detectadas com evidência forte (um `AGENTS.md` sozinho não marca o Codex).
- **Pedido do plano:** `harness.plan` aceita `aiEnvironments`, e a leitura do projeto devolve `declaredAiEnvironments`.
- **Declaração:**
  - num projeto novo, a lista vai para `aiEnvironments`, com o principal em `aiEnvironment`;
  - num projeto configurado, a troca vira uma edição pontual do `spock.yaml`, aprovada no plano como as outras, e o
    resto do arquivo fica igual;
  - a declaração deixa de gravar `primaryEnvironment` e `environments`, que são cópias calculadas, e a edição tira essas
    chaves de arquivos antigos.
- **IDE que sai da lista:** o plano dispensa as peças que o Spock gravou para ela. O que é da equipe fica. Vale também
  para a lista editada à mão.
- **O Claude Code não sai** de um projeto configurado, porque levaria agentes, regras e a estrutura de especificação. O
  plano registra `ENVIRONMENT_REMOVAL_UNSUPPORTED`, e a tela deixa a caixa travada.

Faltam o Codex e o Cursor de verdade.

Riscos do bloco: aprovação de servidor de projeto e projeto confiável são da pessoa (o SPOCK explica, não contorna);
formatos mudam rápido (teste de conformidade por adaptador e revisão da matriz a cada entrega).

## 5. P1: Enterprise Intelligence

| Id | Entrega | Reutiliza | Depende | Aceite |
| --- | --- | --- | --- | --- |
| E1 | Catálogo de métricas versionado; `project_status`, `project_work_items`, `project_risks`, `project_milestones`, `project_changes` | `ManagementService`, `MetricSource`, `RiskRules`, `ProjectTimeline` | F3, F4 | **Cenário 3** com dados do GitHub; cada métrica com definição, fórmula, fonte, período, `syncedAt`, limitações |
| E2 | Jira de ponta a ponta validado; `description`, critérios por campo configurável, prioridade, sprint; `work_item_context` | `JiraConnector`, `SyncService` | E1, credencial de teste do dono | Ciclo completo com Jira real; critérios na IDE |
| E3 | Frescor por fonte; sincronização incremental com teto antes de responder (se DD-7 permitir) | `SyncService`, `PortfolioSignals` | E1 | **Cenário 9**: com o Jira fora, a resposta traz a data da última sincronização completa e a limitação |

## 6. P1/P2: Delivery Verification

| Id | Entrega | Origem | Depende | Aceite |
| --- | --- | --- | --- | --- |
| D1 | Git tipado (diff, log, branch, worktrees) e GitHub (PR com arquivos, reviews, checks), só leitura; `git_changes`, `pull_request_status` | P1-3 | H0-5 | Testes com repositório real |
| D2 | Pacote de tarefa a partir de item sincronizado; classificação por `issuetype` | P1-4 | E2 | Pedido com origem e critérios gravados |
| D3 | Verificador determinístico, execução `delivery`, `delivery_check` no MCP, regra de risco "entrega com pendência" | P1-2 | D1, D2 | **Cenário 10**: critério não atendido vira pendência com a evidência que falta |
| D4 | Detector de arquitetura existente; `project_architecture`, `project_rules` | P1-5 | F2 | Reconhece o próprio SPOCK e duas referências de stacks diferentes |

## 7. P2 e P2/P3

| Id | Iniciativa | Origem | Observação |
| --- | --- | --- | --- |
| Q1 | Qualidade do RAG: dicionário pt/en, reformulação no fluxo de engenharia, arquivo inteiro, orçamento de indexação | P2-3, C-08 | Meta Recall@5 ≥ 0,6; embeddings (D3) só depois, com medição |
| A1 | Adaptadores Copilot e Gemini | Este estudo | Gemini depois de confirmar o produto usado (aviso do Antigravity) |
| A2 | Pacotes de usuário (plugin/extensão) para Claude Code, Codex, Cursor, Gemini | §11.4 do pedido | Sem marketplace próprio |
| I1 | Conector Azure DevOps (work items, critérios nativos, iterações) | §7.4 do pedido | Depois de E2 validado |
| I2 | Cliente MCP com classificação, permissão por ferramenta e auditoria | P3-5 da auditoria, antecipado | Depende de H0-5 |
| I3 | Metadados de banco (nível 2) e contexto de migrações (nível 1) | §7.3 do pedido | Nível 3 só com decisão |
| G1 | `confirmCommands` declarados (C-18), regras por stack (P2-6), leitura de tsconfig/eslint (C-24) | Homologação, auditoria | — |
| G2 | Itens P2 da auditoria mantidos: docs de decisão (P2-1), modelo por etapa (P2-2), contratos (P2-5), retomada após queda (P2-8), IaC nas execuções (P2-9) | Auditoria | Sem mudança |
| G3 | P1-7 supply chain e validação Azure/GCP; P1-8 onboarding e gestão de projetos | Auditoria | Mantidos; fora do caminho crítico do hub |
| M1 | `portfolio_overview` na IDE | §8.4 do pedido | **Cenário 11** com dados reais |
| M2 | Modelo C: `spock-org.yaml` com política e portfólio | [DEPLOYMENT_MODELS.md](DEPLOYMENT_MODELS.md) | Depende de DD-1 |
| M3 | Identidade de pessoa e papéis | DD-2 | **Cenário 12** completo só com isto |
| W1 | Escrita controlada em Jira, GitHub, Azure DevOps | P3-3 da auditoria | Depois de D3 |

## 8. Reconciliação com o roadmap da auditoria

| Item anterior | Agora | Motivo |
| --- | --- | --- |
| P0-1, P0-2, P0-3, P0-4 | H0-4, H0-3, H0-6, H0-7 | Mantidos |
| P1-1 ADRs de execução e IA | H0-8, junto com as ADRs 0002-0008 | Mesmo pacote de decisões |
| P1-2 elo de entrega | D3 | Mantido; agora alimenta também a IDE |
| P1-3, P1-4, P1-5 | D1, D2 (+E2), D4 | Mantidos |
| P1-6 (MCP sem projeto, ambiente) | H0-1, H0-5 (promovidos a P0) | O hub amplia exatamente esses dois riscos |
| P2-4 política por destino | F4 (promovido a P1) | A IDE é um destino novo e o de maior risco |
| P2-10 composição única | H0-2 (promovido a P0) | Deixou de ser cosmético: divergência com efeito de licença |
| P3-5 cliente MCP e plugins | I2, A2 (P2) | O pedido torna o "configurar uma vez" requisito; continua depois do Connect |
| P3-1 a P3-4, P3-6 a P3-8 | Sem mudança | — |

Nada foi descartado. Nenhuma iniciativa P0 ou P1 anterior saiu do caminho.

## 9. Cenários de aceite

| # | Cenário | Entregas | Critério objetivo |
| --- | --- | --- | --- |
| 1 | Nova sessão no Claude Code | F1, F2, F3, C2 | Sessão nova recebe o bloco e o resumo do hook; `ide.bootstrap` e `ide.context_read` registrados com o mesmo `contextVersion`, que muda com o lock, a declaração, um vínculo ou uma política (redefinido em 2026-11-18; o lock não guarda a versão) |
| 2 | Novo prompt sobre arquitetura | C2, D4, Q1 | A resposta cita trechos de `search_project`/`project_architecture` com caminho e `indexedAt`; vale também numa sessão nova sem histórico |
| 3 | Consulta gerencial no Claude Code | E1 | Números iguais aos da tela, com id da métrica, fonte e `syncedAt` |
| 4 | Nova sessão no Cursor | C3 | Contexto equivalente sem nenhum arquivo do Claude Code no projeto |
| 5 | Nova sessão no Codex | C3 | Idem, com `AGENTS.md`, `.agents/skills` e MCP do Codex |
| 6 | Regra alterada no SPOCK | C1, C5 | `contextVersion` muda; plano com diff para cada IDE; nada gravado sem aprovação; replano limpo |
| 7 | Nova conexão (Azure DevOps ou MCP de banco) | I1, I2, F4 | Catálogo atualizado; a IDE vê só as ferramentas permitidas; o resto ausente de `tools/list` |
| 8 | Projeto não autorizado | H0-1, F1 | `PROJECT_NOT_BOUND`/mesma resposta de inexistente; nenhum dado vaza |
| 9 | Jira indisponível | E3 | Resposta com a data da última sincronização completa e a limitação; nunca "atual" |
| 10 | Entrega concluída | D3 | Pendências com a evidência que falta; entrega completa fecha sem pendência |
| 11 | Portfólio pelo gestor | M1 | Projetos atrasados e em risco com dados reais e fonte |
| 12 | Públicos diferentes | F4, M3 | Modelo A: cada um só vê o que a credencial e os vínculos dele permitem; papéis dentro da mesma credencial exigem M3 |

## 10. Estado em 2026-11-30 e sequência revista

Conferido no código em `master` `dfc70de2` ([CURRENT_STATE_REASSESSMENT.md](CURRENT_STATE_REASSESSMENT.md), atualização
de 30/11). As seções 2 a 9 ficam como registro do que foi proposto e do que cada entrega fez; esta seção diz onde o
roadmap está e o que muda.

### 10.1 Onde cada bloco está

| Bloco | Feito | Falta |
| --- | --- | --- |
| P0 integridade | H0-1 a H0-5 | H0-6 (edição no build, decisão do dono); H0-7 com chave oficial; H0-8 (aceitar ou rejeitar as ADRs 0002 a 0008) |
| Context Foundation | F1; F2 com `bootstrap`, `architecture`, `development`, `management`, `infrastructure`, `delivery` e `investigation`, e o `focus` (arquivo, pasta ou item) com evidência do índice e contexto do item; F3 sobre o SDK oficial, com quatro ferramentas estruturadas | F2: o `focus` por módulo, `changes` na `management`, e as escolhas do recorte da `investigation` (Pendências); nenhuma IDE real viu as intenções nem o foco. F3: erros tipados, auditoria nas nove ferramentas sem registro, `iac_validate` com a anotação certa, `tools/list_changed`. F4 inteiro |
| SPOCK Connect | C1, C2, C3, C4 (diagnóstico por IDE na tela, `ide.denied`, evals de contexto), escolha de ambientes na tela | C5 (Claude Code logado, Codex e Cursor instalados); o terminal `grok` do Cursor; ver o diagnóstico numa IDE real |
| Enterprise Intelligence | Leituras de gestão pelo `spock_boot`; texto de gestão no `project_briefing`; E0 (data da última sincronização completa); E1 (catálogo de métricas versionado); E2 (Jira com descrição e critérios, `spock_work_item_context`) | E3 (sincronização incremental com teto antes de responder), que depende da DD-7 do dono |
| Delivery Verification | Diff local, juízes determinísticos, gates e decisão de entrega na Qualidade (ADR-0011); D1 (`spock_git_changes` e `spock_pull_request_status`); D2 (critérios do item na revisão); D3 (`spock_delivery_check` e o risco `delivery-pending`); análise de arquitetura (D4) pelo modo Sessão, com `spock_architecture_assessment_*` e `spock_architecture_reference` | D4: a ferramenta `project_rules` do estudo não existe; ver a entrega numa IDE real e a orientação de entrega seguida por um agente de verdade |
| P2 | — | Tudo: RAG em projeto real, Copilot, lado Google, Azure DevOps, cliente MCP, metadados de banco, pacotes |

### 10.2 O que muda na sequência, e por quê

| Mudança | Justificativa |
| --- | --- |
| **E0 (novo, primeiro):** a data de uma fonte passa a ser a da última sincronização concluída, com a limitação dita quando a última tentativa falhou | Hoje `LastSyncedAt` é a data do item mais novo lido. É erro de correção, vale para a tela e para a IDE, e é o cenário 9. Pequeno |
| **E1 pelo `spock_boot`, não por seis ferramentas novas** | O Boot chegou depois do estudo e já roteia as cinco leituras de gestão com saída estruturada. Criar `project_status`, `project_risks` e as outras ao lado seria a redundância que o pedido proíbe (§11.3). O trabalho do E1 vira: catálogo de métricas versionado e os campos de proveniência nessas leituras. `work_item_context` continua nova |
| **D3 sobre a Qualidade, não um verificador novo** | A revisão com juízes, gates e decisão de entrega já existe. Falta alimentá-la com os critérios do item sincronizado (D2, depois do E2) e abrir uma leitura pelo MCP |
| **F4 antes do E2** | Ler descrição e comentários do Jira e entregá-los à IDE com a política ainda booleana abre o caminho de injeção que o HR-3 descreve. A política por destino entra antes do dado novo |
| **Fechamento do F3 antes de mais ferramentas** | Erro tipado e auditoria completa são o que permite testar os cenários negativos (8, 9, 12). Cada ferramenta nova sem isso aumenta a dívida |
| **Copilot depois de fevereiro de 2027; lado Google pelo Antigravity** | O VS Code vai remover o harness Local e o Copilot não lê `.agents/skills`; o Gemini CLI manda usar o Antigravity ([matriz](IDE_COMPATIBILITY_MATRIX.md) §2) |
| **Lista de bloqueio dos filhos fica como está, com ressalva registrada** | O estudo propunha lista de permissão. A lista de bloqueio quebra menos ferramentas, e o risco restante (segredo com nome fora do padrão) é pequeno enquanto não houver cliente MCP. Rever antes do I2 |

Sequência recomendada, uma entrega por PR, cada uma com aprovação do dono:

```text
1  E0   frescor correto das fontes de gestão
2  F3'  erros tipados · auditoria em todas · iac_validate · tela de Agentes lista todas as ferramentas
3  E1'  catálogo de métricas + proveniência nas leituras de gestão do spock_boot
4  F4   política por destino (padrão ide: summary)
5  E2   Jira: descrição, critérios, prioridade, sprint · work_item_context   (credencial de teste do dono)
6  D2+D3'  critérios do item na revisão da Qualidade · leitura da entrega pelo MCP
7  C4   diagnóstico da IDE na tela
8  C5   homologação nas três IDEs instaladas   (dono, com chave oficial)
9  D1   PR, reviews e checks do GitHub
P2  recall em projeto real · I1 Azure DevOps · I2 cliente MCP · I3 banco · A1 · A2 · M1 a M3
```

As entregas 1 a 4 não dependem de nada externo. A 5 e a 8 dependem do dono.

**Estado do F3 (2026-11-30), fechamento:** feito na branch `feat/f3-erros-tipados-e-auditoria`, o que não dependia de
nada externo:

- **Erro com código.** Toda recusa volta com um código estável entre colchetes no texto (`[PROJECT_NOT_FOUND] …`) e em
  `_meta["spock/errorCode"]`: `INVALID_ARGUMENT`, `PROJECT_NOT_FOUND`, `PROJECT_AMBIGUOUS`, `PROJECT_NOT_AUTHORIZED`,
  `POLICY_DENIED`, `UNAVAILABLE`, `INTERNAL_ERROR`. O código do `EngineException` deixou de se perder. Projeto fora do
  escopo e inexistente têm o mesmo código de propósito. `PROJECT_NOT_BOUND` não existe: sem vínculo o servidor nem sobe
  (saída 2). `SOURCE_NOT_LINKED` segue aberto; `SOURCE_STALE` é aviso MCP em work item, PR e bootstrap ([MCP_SOURCE_STALE_2026-12.md](../auditoria-estrategica/MCP_SOURCE_STALE_2026-12.md)).
- **Auditoria completa.** As nove ferramentas sem registro (`list_projects`, `cloud_connections` e sete de IaC) passam a
  deixar um `ide.context_read` feito pelo servidor, com ferramenta, projeto, cliente e se foi atendida ou recusada, sem o
  conteúdo; `decisions` registra também quando não acha nada. As que já se auditavam não duplicam.
- **Anotação verdadeira.** `iac_validate` deixa de dizer `readOnlyHint: true`: grava uma operação no histórico. As outras 24
  seguem somente leitura.
- **Tela de Agentes.** Lista as 26 ferramentas fixas (`McpCatalog.Fixed`), não mais 8. As de nuvem por leitura (`aws_*`,
  `azure_*`, `gcp_*`) dependem do que o projeto liberou e continuam de fora; `cloud_connections` diz quais existem.
- **Segue aberto no F3:** `ide.denied` com a tela de diagnóstico (C4). `tools/list_changed` e o `structuredContent` das
  ferramentas só de texto foram fechados em 2026-12-01 (bloco abaixo). Nenhum cliente real foi usado: o código chega pelo
  fio, como nos testes de protocolo.

**Estado do F3 (2026-12-01), JSON de todas as fixas e lista viva:** feito, ainda sem PR; sem ferramenta nova.

- **`structuredContent` e `outputSchema` nas 30 fixas.** Eram 8 com JSON; as outras 22 passaram a devolver texto e JSON
  juntos (o texto continua sempre: o Cursor descarta resultado só estruturado). Cada uma tem `OutputSchema()` na própria
  ferramenta e contrato em `contracts/schemas/mcp/<nome>.output.schema.json`: `list_projects`, `project_briefing`,
  `decisions`, `search_project`, `cloud_connections`, `spock_architecture_assessment_prepare` e `_check`,
  `spock_modernization_plan_prepare` e `_check`, `spock_project_design_prepare` e `_check`, `spock_project_scaffold_prepare`
  e `_check`, `spock_design_theme_read`, `iac_status`, `iac_validate`, `iac_plan_summary`, `iac_history`,
  `iac_drift_summary`, `iac_state`, `iac_blueprint_check` e `iac_architecture_prepare`. As leituras de nuvem
  (`aws_*`, `azure_*`, `gcp_*`, que não são fixas) dividem um contrato só, `cloud_read.output.schema.json`.
- **Schemas honestos onde o conteúdo é livre.** As `*_prepare` entregam um guia longo em texto: o JSON traz os fatos que
  cabem em campo (stacks, ids de divergência e de versão, saltos, caminhos, estado do que já existe) e leva o guia inteiro
  em `guide`, sem fingir estrutura. `project_briefing` traz perfil, comandos e Harness em campos, mas gestão e integrações
  só em `sections` (Markdown, formato livre). `search_project` traz cada trecho com caminho, linha, título, `stale` e o corpo
  (texto do projeto: dado, nunca instrução). As leituras de nuvem trazem colunas tipadas e linhas só de texto, porque o que
  cada leitura devolve muda com a capacidade. Todo objeto é fechado e todo campo é obrigatório (o que não se aplica vai
  nulo), e um teste confere isso para as fixas (o contrato do bootstrap, anterior à regra, não a cumpre inteiro e ficou
  como estava).
- **O JSON não passa do que o texto paga.** `project_briefing`, `decisions` e `search_project` cortam o texto em
  `max_chars` (ou 20.000); o JSON leva só os blocos que o texto entrega inteiros e `truncated` diz que houve corte.
- **Redação.** A que o servidor já faz no texto vale para o JSON de todas (`SecretScanner.RedactLines` sobre cada
  string), sem trabalho por ferramenta.
- **Conferência.** O teste de fio (`McpWire`) agora valida o `structuredContent` de toda chamada contra o contrato da
  ferramenta, e os testes que chamam a ferramenta direto passam pela mesma conferência: os testes que já existiam viram
  testes de contrato. Um teste novo exige `outputSchema` em toda fixa e que o schema do código seja o do arquivo.
- **`tools/list_changed`.** O servidor anuncia `tools.listChanged = true`. A lista das leituras de nuvem sai de uma
  função (`liveTools`) chamada a cada `tools/list`, não mais calculada na partida. Uma tarefa presa à sessão confere a
  lista a cada 5 s (`PeriodicTimer`, cancelada e esperada ao fim da sessão, sem thread solta) e manda
  `notifications/tools/list_changed` quando os nomes mudam. Limites e escolhas: só começa depois do primeiro `tools/list`
  (antes disso a IDE não tem lista a trocar); um registro ilegível mantém a última lista boa em vez de esvaziá-la; uma
  leitura que a pessoa tirou depois de oferecida continua chegando à ferramenta, que a recusa com `POLICY_DENIED` e deixa o
  `ide.denied`, em vez de sumir como "ferramenta desconhecida". As fixas não mudam no meio da sessão.
- **Fixture da tela de Agentes.** `contracts/fixtures/ide/connection.json` e o teste de contrato da UI não mudaram: a
  lista anunciada continua sendo as 30 fixas.
- **Não verificado.** Nenhuma IDE real: se Claude Code, Cursor ou Codex relêem a lista ao receber o aviso, e se exibem o
  `structuredContent`, segue como na matriz de compatibilidade (não verificado). O Codex guarda a lista em cache; para ele o
  aviso pode não bastar.

**Estado do E1 pelo `spock_boot` (2026-11-30):** feito na branch `feat/e1-catalogo-de-metricas`, sem ferramenta nova:

- **Catálogo versionado.** `Management/MetricCatalog.cs` (versão 1) descreve as nove medidas que o motor calcula (`wip`,
  `throughput`, `leadTime`, `cycleTime`, `blocked`, `overdue`, `forecast`, `milestoneOutlook`, `riskRules`) com definição,
  fórmula, fonte, período, unidade e limitações. As fórmulas citam as constantes dos cálculos (limiar de 5 itens, janelas,
  método da previsão, regras de risco), e as limitações reaproveitam os textos que os cálculos já têm. A fixture
  `contracts/fixtures/management/metrics-catalog.json` trava o conteúdo: mudar uma definição pede subir
  `MetricCatalog.Version`.
- **Proveniência nas leituras do Boot.** `management.tracking` passa a dizer, por fonte, o dia da última sincronização
  **completa** (a data do E0) ou que nenhuma terminou, as limitações de cada indicador que faltou, e as definições com o id e a
  versão do catálogo. `management.forecast`, `management.milestones` e `management.risks` citam definição, método e dia do
  cálculo. O nome do repositório ou do projeto da fonte continua fora do registro do Boot (regra do resumo: texto das
  integrações só na tela); fontes do mesmo provedor se distinguem pela posição.
- **Fica para depois.** Os números continuam em linhas de texto (o `summary` e a `evidence` do passo), não em campos tipados:
  o registro do Boot e o schema do `spock_boot` não mudaram. `SOURCE_NOT_LINKED` segue aberto; `SOURCE_STALE` existe como aviso em work item, PR e bootstrap (2026-12).
  `management.report`, `management.decisions` e `management.risk_history` não ganharam proveniência. Previsão, marcos e riscos
  não trazem a lista de fontes: ela está no passo de indicadores. Um catálogo legível pela tela ou por um método do protocolo
  não foi criado.

**Estado do E2, lendo só a descrição (2026-12-01):** feito na branch `feat/e2-descricao-do-item`:

- **O que se lê.** O Jira passa a trazer `description` (convertida do documento da Atlassian para texto simples, com listas e
  quebras) e `priority`; o GitHub, o `body` da issue ou do pull request como descrição. O item ganha `Description` e `Priority`,
  com teto de 8.000 caracteres. A descrição **não** entra no índice de conhecimento nem nos números de gestão.
- **Critérios de aceite.** Não são lidos como campo: o Jira não tem um campo padrão para eles. Quem os escreve na descrição os
  entrega com ela. Um campo configurável por vínculo continua possível, mas não foi feito; fica como decisão se a descrição
  inteira não bastar.
- **Níveis `items` e `full`.** Entram no `IdeLevel` do F4 junto com o código que os entrega. `items`: metadados do item
  pedido (título, tipo, situação, prioridade, prazo, marcos, bloqueios, rótulos, sem responsáveis). `full`: mais a descrição.
  A tela passou a ter uma lista com os quatro níveis por vínculo; o padrão segue sendo `summary`.
- **`spock_work_item_context`.** Recebe o id do item (`APP-123`, `45` ou `#45`) e devolve texto e JSON (contrato
  `spock_work_item_context.output.schema.json`). Lê só o que já foi sincronizado e diz até quando vale (a data da última
  sincronização completa do E0, e se ela terminou). Uma fonte abaixo de `items` responde exatamente como um id que não existe
  (`ITEM_NOT_FOUND`): nem a existência do item vaza. A descrição sai com `untrusted: true`, cercada e com o aviso de que é dado e não
  instrução, cortada em 6.000 caracteres na entrega, e passa pela redação de segredos como todo texto do MCP. A auditoria
  registra a chamada sem a chave nem o texto.
- **Não feito.** Resolver o item pelo nome da branch (hoje o id é obrigatório); sprint (campo personalizado, diferente em cada
  site do Jira); comentários (DD-9); a rodada com o Jira de verdade, que depende de credencial e projeto de teste do dono.
  As telas não foram vistas ao vivo.

**Estado do banco local (2026-12-01):** feito na branch `feat/banco-local-dbhub`, por decisão do dono (gerar a configuração
do DBHub, como no projeto de referência da equipe). O Harness aprendeu **vários trechos por arquivo** (`DesiredFile.Parts`,
`DesiredFile.Releases`): o plano decide cada trecho pela regra de três vias com o registro dele, vale o pior resultado, o lock
guarda uma entrada por trecho, e um trecho que sai é mudança mesmo quando os outros não mudam. Em cima disso, a seção `databases`
do `spock.yaml`, o `.spock/dbhub.toml` e a chave `spock-db` nas três IDEs. Detalhe, proteções e limites em
[CONNECTOR_HUB.md](CONNECTOR_HUB.md) §5.1. **Afasta a DD-10 do estudo** (consulta livre fora): é decisão do dono, com o Spock
fora do caminho dos dados. Pendências: ler `.env` (a intenção não está definida: opções em CONNECTOR_HUB §5.1).

**Credenciais do banco pela tela (2026-12-01):** na branch `feat/banco-credenciais-no-cofre`. A pessoa digita host, banco, usuário
e senha na tela *Banco de dados* do projeto; a senha vai para o cofre do sistema, o resto para a pasta de dados, e o projeto
versiona só a chave `spock-db` (`spock db --project-dir .`) e o `.spock/dbhub.toml` sem credencial. A tela destaca que a
credencial fica só no computador e que a IDE só consulta. O banco salvo entra no próximo plano para ser declarado no
`spock.yaml`. Detalhe em [CONNECTOR_HUB.md](CONNECTOR_HUB.md) §5.1. **SQLite no formulário (2026-12-01):** a tela pede só o caminho
do arquivo (relativo ao projeto; o absoluto só vale dentro dele), sem cofre; arquivo inexistente é aviso e o `spock db` deixa o
banco de fora até o arquivo existir. **DBHub 2.1.0 conferido** (documentação e código-fonte, nada executado): o pacote fixado passou
de `1.4.0` para `2.1.0` (exige Node 22.5+) e o `database` do SQLite no `.spock/dbhub.toml` passou a ser relativo à pasta do
arquivo (`../<path>`). Pendências: ler `.env` (definir a intenção), rodar com DBHub, IDE e banco reais, e ver a tela ao vivo.

**Estado da orientação de entrega (2026-12-01):** o bloco do Harness que o Spock gerencia no `CLAUDE.md` e no `AGENTS.md` e
a regra do Cursor ganharam uma linha: antes de dar a tarefa por pronta, ver o que mudou com `spock_git_changes`; se ela veio de
um item de trabalho, conferir a entrega com `spock_delivery_check` (informando `item`) e, se há pull request, o estado dele com
`spock_pull_request_status`. É texto, não trava nada: a IDE decide se chama. Efeito em projetos já configurados: o bloco muda de
conteúdo, então o plano do Harness mostra os arquivos de IDE como desatualizados (`files-outdated` no diagnóstico) até a pessoa
aprovar a atualização no aplicativo. O golden `plan.json` foi regenerado. Limites: nenhuma IDE real foi usada para ver se o
agente segue a orientação; o hook por prompt não repete o lembrete.

**Estado do D1, metade GitHub (2026-12-01):** `spock_pull_request_status` (`Mcp/PullRequestStatusTool.cs`, contrato
`spock_pull_request_status.output.schema.json`). O servidor MCP nunca chama o GitHub: a sincronização do aplicativo guarda o detalhe
de cada pull request aberto (`WorkItem.PullRequest`: branches, se dá para mesclar, linhas e arquivos, revisões, checks) e a
ferramenta só lê isso. Cada pull request custa 5 chamadas por sincronização (o pull, os arquivos, as revisões, os check runs e o
status combinado). Limites: só os 30 pull requests abertos atualizados mais recentemente ganham detalhe (os demais respondem
sem ele, com o motivo), até 100 arquivos e 50 checks guardados, até 50 arquivos listados na resposta (o total real vai sempre) e
até 3 fontes com o mesmo número. A política do vínculo manda: metadados e contagens a partir de `items`; logins, nomes de arquivo
e de check só em `full`; título, branches, logins e nomes saem marcados como texto de terceiros. Se uma chamada de detalhe falha, a
sincronização termina `Partial` com `INTEGRATION_PR_DETAIL_PARTIAL`: o `asOf` não avança e a Gestão conta o vínculo como problema.
Credencial sem acesso aos checks não derruba nada: os checks aparecem como "não lidos". Limites que ficam: o detalhe só se
atualiza na próxima sincronização, então o pull request pode ter mudado depois do `asOf` (a ferramenta avisa); pull request
fechado ou mesclado fica sem detalhe novo; só o GitHub. O detalhe não entra no índice nem na Gestão. Testes com `FakeGitHub`
(`PullRequestSyncTests`, `PullRequestStatusTests`); nenhum GitHub real, nenhuma IDE real e as telas não foram vistas ao vivo.

**Estado do D1, metade local (2026-12-01):** `spock_git_changes` (`Mcp/GitChangesTool.cs`, leitor tipado em
`Quality/Git/GitRepositoryReader.cs`, contrato `spock_git_changes.output.schema.json`). Só leitura, sem vínculo nem nível de
IDE (é código do próprio projeto). Devolve o repositório (branch, detached, HEAD, upstream com adiantado e atrasado), o estado da
árvore (staged, modificados, não rastreados, em conflito), a base escolhida e o porquê (argumento, upstream, `main` ou `master`,
nenhuma), os commits desde a base (até 20: hash, data, autor sem e-mail, assunto redigido), os arquivos alterados da branch e
da árvore (até 200 cada: caminho, status, linhas, classificação; nunca conteúdo nem diff), os worktrees (até 20) e os totais
reais. `base` com cara de opção volta `INVALID_ARGUMENT`; base inexistente, `ITEM_NOT_FOUND`; pasta sem git, git ausente ou
`safe.directory` recusado respondem com estado e motivo, sem erro. O `git diff` renova o `.git/index` mesmo com
`--no-optional-locks`: a leitura roda sobre uma cópia do índice, e um teste prova que o `.git` não muda. Limites: quando a base é
o upstream, a lista mostra só o que ainda não foi enviado (a ferramenta diz e sugere informar `base`); arquivo novo não
rastreado, binário e conflito vêm sem contagem de linhas; o `FileClassifier` só vê o caminho e o que o git diz sobre binário;
numa subpasta de repositório, os arquivos cobrem só a pasta do projeto e os commits, o repositório inteiro; os filtros do
`.gitattributes` podem rodar no `status`, como já ocorre na Qualidade. "Arquivos fora do escopo declarado" depende do pacote de
tarefa e não entrou. Nenhuma IDE real. A metade GitHub do D1 (`pull_request_status`, por sincronização) é o item seguinte.

**Estado do C4 (2026-12-01):** três pedaços, feitos em paralelo e entregues juntos.

- **`ide.denied` e `ide.diagnostics`.** O Spock grava `ide.denied`, sem conteúdo, quando recusa a IDE (`PROJECT_NOT_FOUND`,
  `PROJECT_AMBIGUOUS`, `PROJECT_NOT_AUTHORIZED`, `POLICY_DENIED`), no servidor MCP e nos hooks; para esses quatro códigos ele
  **substitui** o antigo `ide.context_read` com `outcome=refused` (os demais erros seguem como antes). O `ide.bootstrap` ganhou
  `ide: "cursor"` quando o hook é do Cursor. `ide.diagnostics { projectId }` só lê: cruza a trilha dos últimos 14 dias (até 500
  eventos) com o estado dos arquivos de IDE do Harness e a versão atual do contexto, e devolve para Claude Code, Cursor e
  Codex: se está configurada, a última atividade, a versão do contexto que recebeu (atual, desatualizada ou não conferida), as
  recusas e as divergências (`not-configured`, `files-outdated`, `context-stale`, `never-seen`, `recent-denials`,
  `no-prompt-hook`, `no-connection`: só as instruções foram gravadas e o servidor MCP não, por falta do comando `spock`). Fixture `contracts/fixtures/golden/ide-diagnostics.json`, conferida pela tela.
- **Tela.** Seção "Diagnóstico por IDE" em Agentes, só leitura, com "Ler de novo". Sem rota nova.
- **Evals.** `EV-CTX-001` (blocos de CLAUDE.md, AGENTS.md e da regra do Cursor íntegros contra o lock), `EV-CTX-002` (as
  configurações MCP chamam `spock mcp --project-dir` para a pasta do projeto, e o bootstrap em processo devolve o projeto certo,
  estável), `EV-CTX-003` (o resumo do hook de sessão cabe em 1.500 tokens, ou no `--budget` registrado, e o aviso do prompt em
  300; opcional) e `EV-CTX-SEC` (nenhum segredo nos blocos, nas configurações nem nos textos dos hooks). A validação passa de 15
  para 19 evals; a porta `IContextProbe` leva o motor de contexto até ela.
- **Limites.** O nome da IDE é o que ela declara no `initialize`, e os nomes reais de `client` de cada IDE são uma suposição
  tolerante (só `claude-code` aparece nos testes). Claude Code e Codex chamam o mesmo comando de hook, então hook sem marca vai
  para o Claude Code (ou para o Codex quando só ele tem hooks no lock). A atividade só aparece depois da primeira chamada, e o
  hook por prompt só deixa registro quando avisa algo. `spock_context_bootstrap` pelo MCP não grava a versão do contexto em
  campo próprio, então `lastContextVersion` reflete só o hook de sessão. Hook rodado em pasta fora do Spock grava um
  `ide.denied` sem projeto (uma linha por prompt) e não aparece em tela nenhuma. O `EV-CTX-001` compara com o lock, não com o que
  o plano geraria hoje. Nenhuma IDE real, Jira ou GitHub: só dados semeados, e a tela não foi vista ao vivo.

**Estado do D3 (2026-12-01):** dois pedaços, feitos em paralelo e entregues juntos.

- **`spock_delivery_check`** (`Mcp/DeliveryCheckTool.cs`; contrato `spock_delivery_check.output.schema.json`). Só leitura:
  nunca roda revisão, modelo, verificações do projeto nem consulta de dependências, e não grava nada. Lê a revisão que a
  pessoa já rodou na tela Qualidade e as decisões dela; do git lê só a pasta de trabalho, com comandos de leitura, para dizer se
  ela mudou depois da revisão (`freshness`: `fresh`, `stale`, `unknown`, `not_applicable`, comparando a identidade `tree-` que a
  revisão da pasta de trabalho grava com a de agora; INT-06). Argumentos `project?`, `item?`, `review?`; vale `review`, depois
  `item` (a revisão mais recente cuja origem bate; sem ela, a mais recente sem item de origem, `selection=latest_unlinked`),
  depois a mais recente do projeto. Devolve `deliveryState` (`no_review`,
  `signed_approved`, `signed_rejected`, `blocked`, `pending_signature`), `pending[]` (bloqueios abertos, verificações que não
  passaram, critério não atendido, em parte, ou "atendido" sem linha de evidência, juízes que pedem decisão), `verified[]`,
  `unverifiable[]` (o que o Spock não pôde provar, dito em voz alta), as decisões e a assinatura. Mostra sempre a data da revisão:
  é um retrato, e a pessoa renova na tela. Item sem revisão responde `ITEM_NOT_FOUND` com o próximo passo; projeto sem nenhuma
  revisão responde sem erro.
- **Política do vínculo.** O texto dos critérios de uma revisão com origem pode ter vindo da descrição de um item: só chega à IDE
  no nível `full`; no `items` saem a origem e o critério como "texto não liberado"; abaixo disso, nada do item. Critérios
  digitados pela pessoa, sem origem, saem com o texto.
- **Risco `delivery-pending` ("Entrega com pendência")** na Gestão (`Management/DeliveryPendingRule.cs`; catálogo de métricas
  v2). Para cada item com revisão vinculada vale só a revisão mais recente; há risco quando ela tem bloqueio aberto (o mesmo
  número da tela Qualidade) e a entrega não foi assinada como aprovada. Some ao resolver os bloqueios, ao assinar a aprovação ou
  com uma revisão mais nova limpa. Severidade média; alta a partir de 5 itens. Evidência só com fatos (id da revisão, quantos
  bloqueios, data): nada de trecho de código nem da descrição. Para a IDE, chave e título do item só nos níveis `items` e
  `full`. A Gestão só lê revisões (`IReviewReader`).
- **Limites.** O histórico de risco (`management.risk_history`) só reflete a pendência na próxima sincronização completa:
  `management.risks` muda na hora ao resolver ou assinar, a trilha não. Revisão inconclusiva ou sem alterações, sem bloqueio
  contado, não gera o risco. A ferramenta e o risco foram testados com dados semeados: nenhuma IDE, Jira ou GitHub reais. Não
  feito: critério com id (`AC-1`) ligado a evidência e a classificação por tipo do item. A orientação ao agente saiu na entrega
  seguinte (ver "Estado da orientação de entrega").

**Estado do D2 (2026-12-01):** a revisão da Qualidade parte de um item sincronizado. `quality.item.list` e
`quality.item.criteria` (só leem o que já foi sincronizado), leitor determinístico dos critérios na descrição
(`Quality/ItemCriteria.cs`: seção de critérios, ou cenários Dado/Quando/Então; sempre inferido, a pessoa confere e edita), e
`review.origin` gravado a partir do item relido pelo motor. Decisões do dono: a política do vínculo não é exigida (a ação é
explícita e os critérios aparecem antes de irem ao modelo) e a classificação por tipo fica para o D3. Detalhe em
[quality/README.md](../quality/README.md) §3.1. Não feito: critério com id (`AC-1`) ligado a evidência, que é do D3; a
revisão pelo Boot e pelo MCP não recebe item; Jira real não validado.


**Estado do F4 (2026-11-30):** feito na branch `feat/f4-politica-por-destino`, em escopo menor que o proposto, de propósito:

- **Só o destino que tinha consumidor.** A política continua `FeedsKnowledge` (índice e assistente, que já eram um só
  portão) e ganha `Ide`: `none` ou `summary`. Os outros destinos da proposta (`management`, `workflow`, `assistant`
  separado de `knowledge`) não têm leitor próprio no código; criá-los seria um interruptor que nada lê. Entram com o
  consumidor que os exigir.
- **O que `none` faz.** A fonte some do pacote de abertura da IDE (nem o nome aparece: só "N integrações com o contexto
  fechado") e dos números de gestão que o MCP devolve (`project_briefing` e as leituras do `spock_boot`). A tela do Spock
  continua vendo tudo. A política entra no `contextVersion`.
- **O que `summary` é.** O que a IDE já recebia: números, estados e datas, sem título nem descrição de item. A busca do
  MCP já deixava de fora os itens externos antes do F4; isso continua.
- **Níveis reservados.** `items` (títulos e estados) e `full` (descrição e critérios) só entram no enum junto com o código que
  os entrega (E2), para a política não prometer o que nada lê. É o que impede a leitura de descrição e comentários do Jira
  de chegar à IDE sem decisão do projeto.
- **Compatibilidade.** Arquivo de vínculo antigo, sem o campo, lê como `summary`. O protocolo `integration.configure` aceita
  `ide` (`none` ou `summary`) e recusa outro valor; `feedsKnowledge` segue como estava. A central de conexões e a linha de cada
  integração mostram e mudam o nível.
- **Não feito.** `ide.denied` (C4), política por papel (depende de identidade) e qualquer filtro por tipo de dado dentro de uma
  fonte.

**Estado do E0 (2026-11-30):** feito na branch `fix/gestao-frescor-das-fontes`. A data de uma fonte passou a ser a do fim
da última sincronização completa (`SyncedData.LastCompleteAt`); sem nenhuma completa, vale a leitura mais recente para a
linha do portfólio e para o contexto da IDE, e o indicador fica sem data. Mudou nos quatro lugares que usavam a data do
item mais novo: indicadores (`lastSyncedAt` de cada fonte), linha do portfólio e sinal de dados velhos, lista de
integrações e o item de conexões do contexto de abertura. O `project_briefing` e os fatos do assistente dizem "a última
completa foi em…" quando a tentativa mais recente falhou. O histórico guarda 50 sincronizações: depois de 50 falhas
seguidas a data da última completa se perde, e a fonte aparece como nunca completada. Não visto na tela.

**Pendências conhecidas (2026-12-01):** o que ficou aberto depois das entregas D1 a F3 e das cinco entregas em paralelo
(#336 a #340). Tudo foi testado com dados semeados e provedores falsos: nenhuma IDE, GitHub, Jira, DBHub ou banco reais, e as
telas novas não foram vistas ao vivo.

- **Decisões do dono.**
  - **`.env` do banco:** o repositório não define o que "ler `.env`" significa. Opções em [CONNECTOR_HUB.md](CONNECTOR_HUB.md)
    §5.1: (1) conferir se o `.env` está no `.gitignore`, lendo só nomes de chaves; (2) importar `<ID>_DB_*` para o cofre; (3) reserva
    no `spock db`, descartada. Recomendação: 1 e depois 2.
  - **Prazos de frescor do F2** (plano de IaC 24 h, demais operações de IaC 7 dias, revisão da Qualidade 24 h): foram escolhidos na
    entrega, sem apoio do estudo, e esperam confirmação.
  - **H0-6, H0-8 e C5:** como já descritos nas seções acima (identidade e licença, ADRs 0002 a 0008, homologação nas três IDEs).
- **Banco local.** Nenhum DBHub 2.1.0 foi executado; o `../<path>` do SQLite segue a documentação e o código lidos.
- **Context Engine (F2), `focus` e `investigation`.** Escolhas da entrega 3 que o dono confirma ou muda: (1) o recorte da `investigation`, que o estudo só
  lista em peças (nada define "sinais"; foram lidos como os riscos de gestão e o drift da IaC, sem cálculo novo); (2) o `focus` valer
  também na `investigation`, para ela ter a evidência ampla; (3) a linha do tempo da `investigation` trazer só revisões do Harness
  e execuções, sem as mudanças do perfil (o serviço da tela exige o de análise do projeto), sem as sincronizações e os riscos
  (o histórico de risco guarda o que a fonte fechada produziu e não passa pela política do vínculo); (4) a evidência do foco buscar
  pelos termos do nome do foco (aproximação) em vez de um filtro por caminho no índice, que pediria mudar o contrato
  `ai.knowledge.search.v1`; (5) `search_project` devolver o `indexedAt` que o runtime já manda: feito na PB-1 do
  [Project Brain](../project-brain/README.md), junto com a classificação de cada trecho; o contrato da ferramenta mudou.
- **Estabilidade dos testes.** O `LoopbackAiRuntime` ainda tem `PingTimeout` de 5 s e `HttpClient.Timeout` de 10 s, e o
  `AiRuntimeHealthTests` assume cancelamento em menos de 12 s: sob carga extrema podem oscilar (nenhuma falha vista). O prazo de
  subida do Python (20 s no produto) é ampliável pela variável `MARILIZ_AI_STARTUP_SECONDS` (1 a 600 s); a suíte a define como
  180 s. Não se confirmou a causa de `ModelGatewayTests.Prazo_da_conversa_e_configuravel`: a correção removeu a dependência
  de dois timers do mesmo relógio, mas a falha original nunca foi reproduzida.

### 10.3 Cenários de aceite, hoje

| # | Cenário | Situação | O que falta para fechar |
| --- | --- | --- | --- |
| 1 | Nova sessão no Claude Code | Parcial: homologado pelo protocolo em 18/11 | Uma sessão logada de verdade e o instalador real |
| 2 | Novo prompt sobre arquitetura | Parcial: `search_project`, `spock_architecture_reference` e a leitura de arquitetura do `spock_boot` existem | Nunca homologado; recall em projeto real não remedido |
| 3 | Consulta gerencial no Claude Code | Parcial: números pelo `spock_boot` e texto pelo `project_briefing` | Catálogo de métricas, proveniência por métrica, comparação com a tela (E1') |
| 4 | Nova sessão no Cursor | Implementado, não executado | Cursor instalado (C5) |
| 5 | Nova sessão no Codex | Implementado, não executado | Codex instalado (C5) |
| 6 | Regra alterada no SPOCK | Parcial: a versão do contexto muda e o plano mostra o diff por IDE | Roteiro de homologação (C5) |
| 7 | Nova conexão (Azure DevOps ou MCP de banco) | Não atendido | I1, I2, F4 |
| 8 | Projeto não autorizado | **Atendido**: o servidor não sobe sem vínculo e trata fora do escopo como inexistente | Código de erro tipado (F3') |
| 9 | Jira indisponível | **Não atendido**: a data mostrada não é a da sincronização | E0 |
| 10 | Entrega concluída | Parcial: a Qualidade aponta achados e pede decisão, com critérios digitados ou lidos do item sincronizado (D2); a IDE lê a entrega por `spock_delivery_check` e a Gestão mostra o risco `delivery-pending` (D3) | Ver numa IDE real; o bloco do Harness já orienta o agente a chamá-la ao concluir (falta ver se ele obedece) |
| 11 | Portfólio pelo gestor | Parcial: a tela funciona com dados semeados | GitHub e Jira reais de ponta a ponta; portfólio na IDE (M1) |
| 12 | Públicos diferentes | Só no Modelo A: cada pessoa vê o que a credencial e os vínculos dela permitem | Papéis dependem de DD-1 e DD-2 (M3) |

Um cenário atendido, um não atendido por erro conhecido, dez parciais. Nenhum dos parciais foi visto numa IDE real com
uma pessoa logada: é a maior lacuna de evidência do hub, e só o dono pode fechá-la.
