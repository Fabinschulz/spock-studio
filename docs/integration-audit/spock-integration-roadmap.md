# Roadmap de integração do Spock com agentes externos

> Backlog priorizado a partir do [diagnóstico](spock-integration-audit.md) (lacunas `L#`, execuções `R#`), da
> [análise do fluxo](spock-execution-flow-analysis.md) e da [arquitetura-alvo](spock-target-architecture.md).
> Data: 2026-12-10, commit `4c61e7a1`. **É a Fase 2 em forma de proposta**: nada daqui foi iniciado, e nenhum item deve
> começar antes de a pessoa dona do produto aprovar a ordem. Itens marcados **(decisão do dono)** dependem de escolha dela.

## 1. Como ler

- **Prioridade** — P0: sem isso o resto não pode ser medido nem confiado; P1: fecha a lacuna principal de acionamento;
  P2: amplia o que o agente consegue pedir; P3: saúde e dívida que a auditoria encontrou.
- **Tamanho** — P (≤ 1 dia), M (2–4 dias), G (1–2 semanas). Estimativa grosseira, só para ordenar; não é compromisso.
- **Lacuna** — referência ao `L#` do diagnóstico que o item fecha.
- **Aceitação** — critério observável. Quando o critério exige agente real, está dito; "teste passa" sozinho não prova
  integração (regra da auditoria).
- Cada item entra como **uma entrega pequena e reversível**, com teste, no padrão já usado nos roadmaps do repositório.

## 2. Ordem e dependências

```text
INT-00 rodada com agente real ──┐ (linha de base; repete a cada onda)
INT-01 correlação  ─────────────┼─► INT-10 projeção do Execution Trace
INT-02 worktree de tarefa       │
INT-03 launcher ausente         │
        │                       │
INT-04 bloco de instruções gerado ─► INT-07 brief da tarefa no spock_boot ─► INT-09 gates via MCP
INT-05 gancho de encerramento ◄── (verifica suporte por IDE)        ▲
INT-06 conferência de entrega (frescor) ─► INT-05                   │
INT-08 impacto + busca enriquecida                                  │
INT-11 paridade Codex/Cursor ◄── INT-05, INT-04                     │
INT-12 qualidade da recuperação ─ independente                      │
INT-13 lições e conhecimento ◄── INT-07, INT-10                     │
```

Regra: **INT-00 vem primeiro e é repetido ao fim de cada onda**, porque é ele que diz se a onda mudou o comportamento do
agente ou só o código.

## 3. Backlog

### P0 — medir e destravar

| ID | Entrega | Lacuna | Tam. | Depende de | Aceitação |
| --- | --- | --- | --- | --- | --- |
| **INT-00** | **Rodada com agente real.** Roteiro com os 8 cenários mínimos (bug, funcionalidade, refatoração, investigação, multi-módulo, segurança, consulta de conhecimento, revisão independente), cada um com **rubrica** (o que o agente deveria chamar, o que não deveria, o resultado esperado), executado em Claude Code, Codex e Cursor, **com e sem Spock**. Relatório com adesão, tempo, arquivos lidos, achados da revisão e retrabalho. Projeto de teste descartável, dado isolado, sem credencial real. | L1, L17 | M (por IDE) | — | Relatório publicado com os números por cenário e IDE; classificações do diagnóstico atualizadas de "comprovado no Spock" para "comprovado com agente" **ou** rebaixadas com evidência. Sem depender de mock. |
| **INT-01** | **Correlação mínima.** `connectionId` por processo MCP carimbado em toda linha da auditoria; `origin` (`mcp`/`ui`/`hook`) e `client` nos registros de revisão e entrega; `traceId` opcional devolvido por `spock_boot`/`spock_context_bootstrap` e aceito como `trace` nas demais. Sem tabela nova. | L3 | M | — | Numa sessão real, todas as linhas de auditoria da sessão têm o mesmo `connectionId`; revisão e entrega mostram `origin=mcp`; linhas antigas continuam válidas; nenhum segredo, texto de pedido ou caminho absoluto novo na trilha (teste de varredura). |
| **INT-02** | **Resolução do projeto em worktree de tarefa.** O hook de contexto (`spock context session|prompt`) passa a achar o projeto pelo id estável do `spock.yaml`, como o MCP já faz. | §5.3, R11 | P | — | Hook rodado de um worktree fora da pasta do projeto devolve o contexto (hoje: "esta pasta não está aberta no Spock Studio"); teste cobre worktree e pasta comum; ausência de `spock.yaml` mantém o comportamento atual. |
| **INT-03** | **Launcher ausente.** (a) O plano do Harness grava `.mcp.json` e hooks com o **caminho absoluto** do executável quando `spock` não está no PATH, ou (b) não cita servidor/hook no bloco de instruções e diz a limitação no plano. Diagnóstico na tela Agentes. | §5.3, R6, L14 | P–M | — | Em máquina sem `spock` no PATH, `harness.apply` não deixa bloco citando servidor inexistente; a tela Agentes mostra a causa e o conserto; teste cobre as duas condições. **Decidido pelo dono em 2026-12-11:** nem (a) nem (b). O plano segue gravando só o bloco sem o comando `spock` (não versiona caminho local), e a tela Agentes passa a dizer `no-connection` com o conserto. Feito só o diagnóstico na tela; o aviso na primeira sessão da IDE segue em aberto. |

### P1 — fazer o uso acontecer

| ID | Entrega | Lacuna | Tam. | Depende de | Aceitação |
| --- | --- | --- | --- | --- | --- |
| **INT-04** | **Bloco de instruções gerado do catálogo.** `agentFacing` + "quando chamar" por ferramenta no `McpCatalog`; o texto de `instructions` do MCP e o bloco de `CLAUDE.md`/`AGENTS.md`/`.mdc` saem da mesma fonte. Passa a citar `spock_boot`, o `bootstrap(development, focus)` e `spock_knowledge_propose`. | L2, L4 | M | — | Teste falha se uma ferramenta `agentFacing` não aparece no texto; as 24 omitidas hoje são ou citadas ou marcadas internas de propósito; bloco continua sob o limite de tamanho; `spock.lock` e a revisão do Harness refletem a mudança sem acionar falso "drift".**Andamento (2026-12-11):** feito com `McpToolGuide` (uma entrada por ferramenta do catálogo, em três níveis: uso espontâneo, por assunto e de jornada). O texto do servidor MCP cita as 36 ferramentas; o bloco do `CLAUDE.md`/`AGENTS.md` e a regra do Cursor citam as 11 de uso espontâneo, incluindo `spock_boot`, `spock_context_bootstrap` com `focus` e `intent` e `spock_knowledge_propose`, e apontam as demais para o texto do servidor. Teste reprova ferramenta sem entrada e bloco acima de 5000 caracteres. Em projetos já preparados o próximo plano propõe a atualização do bloco (é mudança de versão, não deriva). Não coberto: agente real (INT-00), que é o que diz se o texto novo muda o comportamento. |
| **INT-05** | **Gancho de encerramento.** Primeiro, **verificar por IDE** se existe evento de fim de turno (a matriz não cobre) e registrar na matriz. Onde existir, hook leve: sem alteração → nada; com alteração sem revisão fresca → lembra `spock_review_changes`; com `rejected` em aberto → devolve os achados bloqueantes; no máximo uma reabertura por revisão pendente. | L2, L15 | M | INT-06 (frescor), INT-00 | Matriz de compatibilidade ganha a coluna "encerramento" com evidência por IDE; em agente real, tarefa com alteração termina com revisão fresca em ≥ 90% das execuções onde há gancho; em investigação e conversa o hook não produz saída nem custo perceptível; sem laço. Onde não há gancho, a tela Agentes diz "apenas sugerido". O lembrete de fechamento também cita `spock_version_check` quando há manifesto alterado e `spock_knowledge_propose` quando vale propor; os subagentes `code-reviewer`/`verifier` passam a listar as ferramentas do Spock. **Andamento (2026-12-11):** a verificação por IDE está feita só em documentação e registrada na matriz (linha "Hook de fim de turno que reabre o agente"): as cinco IDEs documentam um evento, com guarda contra laço; o Claude Code não o dispara em interrupção; o terminal `grok` do Cursor não descreve a continuação. O hook em si está feito só para o Claude Code: O comando `spock context stop` é registrado pelo adaptador no evento `Stop` de `.claude/settings.json` (componente `mariliz.hook.stop`, dispensável como o hook por prompt, entra no `spock.lock` sem falsa deriva). Sem alteração na pasta de trabalho não há saída (só `git status`, sem ler diff); com alteração e sem revisão fresca (identidade da árvore do INT-06) devolve `{"decision":"block"}` com o lembrete de `spock_review_changes`, citando `spock_version_check` quando há manifesto alterado e `spock_knowledge_propose` a partir de 3 arquivos; com revisão fresca `rejected` e achado bloqueante em aberto devolve os achados (até 5, sem trecho de código). Uma reabertura por identidade de árvore: o estado fica em `<dados>/ide-stop/<projeto>.json` (só o hash e a hora, fora do repositório) e `stop_hook_active` verdadeiro sai calado. Qualquer erro, projeto não registrado ou ausência de git sai sem saída e com código 0; sem modelo, rede ou segredo; a auditoria `ide.stop` guarda só id do projeto e sinais. `code-reviewer` e `verifier` listam as ferramentas do Spock (`mcp__spock__...`, versão 0.1.1) e a tela Agentes mostra "Imposta" para Claude Code com o hook gravado e "Apenas sugerida" nos demais (campo opcional `endOfTurn` no diagnóstico). **Não medido:** a meta de revisão fresca em ≥ 90% das execuções exige agente real (INT-00, tarefa do dono); o hook não foi visto em sessão real do Claude Code, só em testes de integração do motor. Codex e Cursor seguem apenas sugeridos (INT-11). Limites conhecidos: uma árvore já suja antes da sessão gera um lembrete por estado da árvore (não há linha de base no início da sessão); a revisão lê a raiz do projeto registrado, não a pasta da tarefa, igual a `spock_review_changes` e `spock_delivery_check`. |
| **INT-06** | **Conferência de entrega confiável.** `freshness` (identidade da árvore: `HEAD` + hash do diff) na revisão e em `spock_delivery_check`; quando `item` não casa, usar a revisão mais recente do MCP e **dizer qual**; registrar qual revisão foi lida. | L7, L8 | M | INT-01 (campos) | Editar após a revisão faz a conferência devolver `fresh=false` com a instrução; `item` inexistente deixa de dar `[ITEM_NOT_FOUND]` quando há revisão do MCP; testes cobrem árvore igual, árvore alterada e revisão ausente. Reproduz R9/R10 e passa.**Andamento (2026-12-11):** feito em duas partes. `item` sem revisão que partiu dele cai na mais recente sem item de origem (`selection=latest_unlinked`) e diz qual foi usada. O frescor: a revisão da pasta de trabalho grava `treeId` (hash de `HEAD` e das linhas alteradas, sem texto) e `spock_delivery_check` devolve `freshness` (`fresh`, `stale`, `unknown`, `not_applicable`) lendo o git só em modo leitura; revisão antiga ou git que falha nunca vira "fresca". Não coberto: agente real (INT-00) e o aviso de frescor no encerramento do turno (INT-05). |
| **INT-07** | **Brief da tarefa em `spock_boot`.** Ficha `agent.task_brief` (leitura, nível 0): tipo e risco por sinais determinísticos, contexto com `focus`, restrições do Harness, plano mínimo adaptativo (tabela da arquitetura-alvo §5.3), limitações. Pedido de mudança deixa de cair em "abra a tela". | L4, L5, L13 | G | INT-01, INT-04, INT-08 (parcial) | Em R4, os seis pedidos devolvem brief **com planos diferentes** (investigação sem passos de verificação; segurança com revisão obrigatória; correção pequena com plano mínimo); sem modelo configurado o brief ainda sai (determinístico); a falha da 1ª chamada de contexto com foco e a latência de 20,7 s (R7) são reproduzidas e o erro passa a carregar `[CODE]`; `spock_boot` continua somente leitura (teste); contrato antigo continua válido. **(decisão do dono)**: confirmar que o encaminhamento à tela permanece como alternativa. |

### P2 — ampliar o que o agente consegue pedir

| ID | Entrega | Lacuna | Tam. | Depende de | Aceitação |
| --- | --- | --- | --- | --- | --- |
| **INT-08** | **Impacto e busca enriquecida.** Ferramenta fina `spock_impact(path\|símbolo)` sobre `graph.related`/estrutura; resposta de `search_project` com `endLine`, `score`, `channel`. | L9, L16 | M | — | "Quem usa X" devolve chamadores reais no projeto de teste (hoje: só definição, R8); campos novos opcionais, clientes antigos funcionam; teste de contrato do esquema MCP atualizado. **Andamento (2026-12-11):** feito. `spock_impact(target)` aceita o caminho de um arquivo ou um nome de código e devolve onde ele é declarado, os arquivos que dependem dele (`uses`, `imports`, `tests`) com até 3 linhas cada, lidas do arquivo no disco pelas mesmas regras de conhecimento da busca, e menções por texto (`mention`) quando sobra espaço. Reaproveita o mapa estrutural: duas perguntas novas ao mesmo ponto de busca (`definitions` e `dependents`, só leitura), sem serviço, sem vetor. Resposta com orçamento próprio (8.000 caracteres, 15 arquivos por padrão, 30 no máximo) e uma seção de limites que diz o que o mapa não vê (reflexão, injeção fora do código, uso entre projetos), quando o índice cortou os dependentes, quando a linguagem não é lida e que "nenhum dependente" não prova que ninguém usa. `search_project` ganhou `endLine`, `score` e `channel` em cada resultado, fora do `required` do esquema (contratos antigos seguem válidos). Entrada `Situational` no `McpToolGuide`. Teste com índice real do Python num projeto de teste: "quem usa a `Tabela`" acha `Fechamento` e `Cotacao` com a linha e `TabelaTests` como teste. Não coberto: agente real (INT-00), que diz se o agente passa a chamar a ferramenta; projeto real grande; linguagens que o mapa não lê (só menções); o teste do contrato TypeScript do desktop não foi rodado nesta máquina. |
| **INT-09** | **Gates pelo agente, com autorização presa a hash.** Regra criada pela pessoa na tela Qualidade ("permitir que agentes rodem o gate X") + `spock_quality_gates(gate)`; o booleano `gatesApproved` do cliente deixa de valer. | L6 | G | INT-07, **(decisão do dono)** | Sem regra, a ferramenta recusa; com regra e comando alterado (hash diferente), recusa; comando nunca vem do agente (teste); saída redigida e limitada a 5 min como hoje; resultado vira evidência da revisão. Sem a decisão do dono, o item fica em "peça à pessoa". |
| **INT-10** | **Projeção do Execution Trace.** Função de leitura que monta o trace por `traceId`/`connectionId` a partir de auditoria, Boot, entregas de contexto e revisões; `state` e `gaps` calculados (cobre também "implementando/entregue" e retomada, hoje só em `localStorage`, e a proveniência do código do agente); exposto na linha do tempo do projeto. | L3, L17 | M–G | INT-01, INT-06 | Para uma tarefa real da rodada INT-00, o trace lista, em ordem, Boot → contexto → ferramentas → revisão → entrega com tempos e desfechos; mostra uma lacuna provocada de propósito (revisão não rodada); varredura confirma ausência de texto de pedido, código, segredo e caminho absoluto; retenção igual à dos registros de origem. |
| **INT-11** | **Paridade Codex e Cursor onde a IDE permitir.** Hooks de abertura e de encerramento equivalentes, subagentes com ferramentas do Spock, política onde existir; a tela Agentes explicita "imposto" × "sugerido" por IDE. | L2, §5.2 | M–G | INT-04, INT-05 | Tabela por IDE na tela Agentes com a diferença real; ao menos o que a matriz declara suportado é gravado e verificado em IDE real (INT-00); nenhum hook prometido que a IDE não executa. |
| **INT-12** | **Qualidade da recuperação.** Recuperar o Recall@5 documentado (medido hoje 0,667 com o glossário e 0,25 sem, contra 0,75 anunciado); sensibilidade ao idioma (PT × EN) tratada por sinônimos/termos do projeto, **sem vetor**; evals do Harness acessíveis pelo MCP; atualizar os textos que citam números defasados. | L10, L11 | M–G | — | `project_recall.py --compare` e `ide_questions.py` voltam a números ≥ aos documentados **ou** os documentos são corrigidos com o número medido; consulta equivalente em PT e EN dá a mesma evidência no topo; nenhum vetor, nenhum serviço novo. |

### P3 — saúde e dívida encontradas na auditoria

| ID | Entrega | Origem | Tam. | Aceitação |
| --- | --- | --- | --- | --- |
| **INT-13** | **Lições e conhecimento.** O brief lembra de propor conhecimento quando o trace tem decisão ou correção de causa raiz; medir propostas aprovadas que reaparecem como evidência em outra tarefa. Sem serviço novo. | L5 | P–M | Proposta cai na fila (limite de 20 respeitado); só a pessoa aprova; métrica aparece no trace/Qualidade. |
| **INT-14** | **Catálogos de capacidade duplicados.** Verificar se os quatro catálogos e os dois reconhecedores de intenção podem derivar de um só; se sim, migrar com teste de equivalência; se não, documentar por quê. | L12 | M | Teste de equivalência entre catálogos; nenhuma ferramenta muda de nome ou significado. **Andamento (2026-12-11):** investigado, **sem migração**: os quatro catálogos (fichas do Boot, ferramentas MCP, componentes do Harness, CLIs de agentes) e os dois reconhecedores (léxico do `IntentRecognizer`, sugestão de quatro caminhos em `intent.ts`) descrevem unidades diferentes, com ciclos de vida diferentes (o Harness entra no hash do lock de cada projeto; as CLIs são fronteira de segurança), e não há mapa ferramenta-ficha para derivar; a interface e o Boot divergem de propósito em 9 das 19 frases da fixture. O porquê e as divergências conhecidas estão no [ADR-0016](../architecture/adr/0016-catalogos-de-capacidade-nao-derivam-de-uma-fonte.md). Feito no lugar: `CapabilityCatalogsConsistencyTests` e a fixture `contracts/fixtures/boot/ask-routing.json` (lida também pelo vitest de `intent.ts`) provam que toda ferramenta citada por ficha, guia, bloco gerado e ativo existe no `McpCatalog`, que todo agente e skill citado existe no Harness, que as quatro dicas (`request`, `agent`, `assistant`, `idea`) e o mapa tipo-capacidade da tela Início batem com as fichas, e que toda divergência entre os dois reconhecedores tem motivo escrito. Achou uma divergência real, não corrigida aqui: o guia de `spock_context_bootstrap` cita `architecture` como `intent`, e a ferramenta recusa o valor (corrigir muda o bloco gravado nos projetos, então pede versão de componente; fica fixada no teste). Nenhum código de produção mudou. Não coberto: agente real (INT-00) e frases fora da fixture. |
| **INT-15** | **Pacote vulnerável.** `System.Formats.Cbor 11.0.0` (aviso `NU1903`, severidade alta) no build. | Achado colateral | P | Build sem `NU1903`, ou exceção documentada com a análise de alcance. **Andamento (2026-12-11):** feito. O pacote vinha de `AWSSDK.CloudWatch` (via `AWSSDK.Extensions.CborProtocol`) na 11.0.0, afetada por GHSA-jhxf-6qff-p2jg (negação de serviço por CPU ao validar CBOR ou JSON). A 11.0.1 é da mesma linha e corrige; ficou fixada como referência direta em `Mariliz.Infrastructure.Cloud`, com comentário dizendo quando sair. Build limpo sem `NU1903` e `dotnet list package --vulnerable --include-transitive` sem achados; inventário e SBOM regenerados. Alcance antes da correção: o CBOR só é lido em respostas do CloudWatch, chamado pela pessoa com as credenciais dela; mesmo assim a versão corrigida é o caminho barato. Não coberto: o runtime .NET embutido no motor autocontido segue em 10.0.15, que o mesmo aviso lista como afetado (corrigido na 10.0.16); depende de atualizar o SDK local e do `global.json`, fora deste item. |
| **INT-16** | **Camada.** `Mariliz.Application` usa o SDK do MCP (violação `infrastructure-in-application` apontada pelo próprio Spock, R13). | Achado colateral | M | O Spock avalia a si mesmo sem essa violação, ou há decisão registrada (ADR) aceitando-a. |
| **INT-17** | **Retenção e rotação da auditoria** antes de ela ganhar campos (INT-01/INT-10). | Achado colateral | P–M | Política escrita; rotação testada; leitura do trace tolera arquivos rodados. **Andamento (2026-12-11):** feito. Política em [retencao-da-auditoria.md](../architecture/retencao-da-auditoria.md): `FileAuditLog` gira o `audit.ndjson` ao passar de 8 MB para `audit.<primeira linha>.ndjson` e guarda os 10 rodados mais novos (`MARILIZ_AUDIT_MAX_MB` e `MARILIZ_AUDIT_KEEP_FILES` ajustam, valor inválido fica no padrão; mesmo desenho `Keep` da retenção do Boot, só que por tamanho). A numeração da linha (`auditLine`, `audit:<linha>`) atravessa os rodados e não muda quando os antigos saem; `ReadAll` lê todos os arquivos retidos (as últimas 100.000 linhas), sem travar quem grava, então a leitura do INT-10 por `traceId` já tolera arquivos rodados. Giro com trava de arquivo e escrita sem trava. Testes (`FileAuditLogRotationTests`): giro e leitura atravessando arquivos, numeração sem buraco, retenção, reabrir, linha ilegível em rodado, dois escritores com giros ao mesmo tempo, leitura durante escrita, padrão e ambiente, e o carimbo da conexão só com identificadores curtos. Não coberto: dois processos do sistema de verdade (os testes usam duas instâncias no mesmo processo, que exercitam as mesmas travas de arquivo); Linux e macOS (limite conhecido de numeração no texto da política); a tela de Auditoria com a trilha rodada. |
| **INT-18** | **Juiz por modelo.** `ModelJudgeCheck` é um stub no caminho do agente; decidir entre ligar (com chave do dono) ou remover do relatório "não verificável". | Achado colateral | P | Itens "não verificável" refletem só o que realmente não se checa; **(decisão do dono)**. |
| **INT-19** | **EV-IDEMP-001 bloqueado** na avaliação do Harness (causa não investigada, R5). | R5 | P | Causa registrada; eval passa ou é explicada como não aplicável. **Andamento (2026-12-11):** investigado, não é defeito. Na rodada R5 o `apply` rodou sem o comando de rede que instala a estrutura de especificação; por isso `EV-SPEC-001` e `EV-IDEMP-001` ficaram bloqueados juntos. `IdempotenceCheck` só confere "repetir não muda nada" com tudo aplicado: havendo pendência de aprovação (aqui o comando e o `spock.lock` que registra a instalação dele), devolve `blocked`, não `failed`, e o motivo vai no próprio resultado ("Falta aprovar 2 itens: spock.lock (atualizar), o comando …"). Arquivo gerenciado que mudaria no novo plano seria `failed`. Teste novo (`ConfigureJourneyTests`) fixa o cenário exato: sem o comando, bloqueado com esse motivo e só essas duas pendências; com o comando aprovado, os dois evals passam. Nenhuma mudança de código: o comportamento já era o desenhado. Não coberto: rodada com agente real e a tela do Harness (não vista). |

## 4. Estratégia incremental

1. **Onda 0 (P0)** — INT-00 *em modo linha de base* (antes de mudar qualquer coisa), INT-01, INT-02, INT-03. Entrega: números
   reais de hoje e três correções pequenas. Não há desenho novo a defender: só medição e remendo.
2. **Onda 1 (P1)** — INT-06 → INT-04 → INT-05 → INT-07, nessa ordem (cada um é pré-requisito do seguinte). Ao fim, repetir
   INT-00. **Ponto de decisão:** se a adesão não subir, não seguir para a onda 2; rever o gatilho antes de empilhar
   ferramentas.
3. **Onda 2 (P2)** — INT-08 e INT-12 em paralelo (independentes); depois INT-10; INT-09 e INT-11 só com as decisões do dono.
4. **Onda 3 (P3)** — saúde e dívida, encaixadas entre ondas conforme custo; INT-15 e INT-17 antes de qualquer item que
   aumente o volume da auditoria.

**Princípios de execução**

- Uma entrega por PR, pequena e reversível; contratos só ganham campos opcionais; versão de esquema pelo mecanismo atual.
- Cada entrega leva o teste que a prova **e** a atualização do `docs/ROADMAP.md` e do diagnóstico (a classificação muda só
  com evidência).
- Rodada com agente real após cada onda; a pessoa vê o resultado, não só o relatório.
- Nenhum item remove ferramenta ou muda contrato público sem análise registrada.

## 5. Critérios de aceitação globais

1. **Comprovação:** para cada um dos 8 cenários, há registro de execução com agente real e a rubrica preenchida.
2. **Acionamento:** nos cenários com alteração, a revisão fresca ao fim ocorre em ≥ 90% das execuções onde a IDE oferece
   gancho; nas demais, a tela Agentes diz "sugerido" e a adesão é medida.
3. **Rastreabilidade:** uma tarefa pode ser reconstruída de ponta a ponta (Boot → contexto → ferramentas → juízes →
   evidência) sem texto de pedido, código ou segredo na trilha.
4. **Sem regressão de segurança:** nenhuma ferramenta nova escreve no projeto; execução de comando só com regra prévia
   presa a hash; o hook de política continua intacto.
5. **Sem custo gratuito:** investigação e conversa não ganham chamadas nem latência.
6. **Reuso:** nenhum serviço novo além da projeção do trace (que é leitura); catálogos não aumentam.

## 6. Riscos e perguntas abertas

| # | Risco / pergunta | Tipo | Mitigação |
| --- | --- | --- | --- |
| 1 | Cada IDE repassa o ambiente (`SPOCK_TRACE_ID`) aos hooks e ao servidor MCP? | Hipótese | Verificar em INT-01 antes de depender do nível 3 de correlação. |
| 2 | Existe evento de fim de turno em Codex e Cursor? Claude Code tem `Stop`; a matriz do repositório não cobre. | Hipótese | Primeiro passo do INT-05; sem ele o item vira "medir adesão". |
| 3 | Os subagentes `code-reviewer`/`verifier` herdam as ferramentas do Spock? | Hipótese | Conferir em INT-00; ajuste no arquivo gerado se não. |
| 4 | O modelo vai repassar o `trace` e seguir o brief? | Hipótese | Por isso o nível 1 de correlação independe do modelo; adesão é medida, não presumida. |
| 5 | Brief mal calibrado vira ruído e custo. | Risco | Plano mínimo por padrão, tabela determinística, A/B do INT-00 mede custo de contexto. |
| 6 | Gancho de encerramento irritar a pessoa (lembretes repetidos). | Risco | Uma reabertura por revisão pendente; sem alteração, silêncio. |
| 7 | Agentes disparando gates amplia a superfície de execução. | Risco | INT-09 só com decisão do dono, regra prévia e hash do comando. |
| 8 | Números de recuperação defasados nos documentos. | Fato (L10) | INT-12 corrige o código **ou** o texto. |

## 7. Limites desta proposta

- Estimativas de tamanho são ordenadoras, não prazos.
- Nenhum item foi prototipado; as hipóteses 1 a 4 acima podem mudar o desenho de INT-01, INT-05 e INT-07.
- A prova de valor depende de INT-00, que exige agentes e contas reais fora desta auditoria; até lá, "o Spock amplifica o
  agente" continua **não demonstrado**, apenas "o Spock tem os recursos e eles funcionam do lado dele".
