# ADR-0016: Os catálogos de capacidade e os dois reconhecedores de intenção não derivam de uma fonte só

**Status:** decidido em 2026-12-11 (INT-14, lacuna L12 da auditoria de integração). Nenhum código de produção mudou; o que impede
a divergência é o teste `CapabilityCatalogsConsistencyTests` e a fixture `contracts/fixtures/boot/ask-routing.json`.

## Contexto

A auditoria de integração (`docs/integration-audit/spock-integration-audit.md`, L12) apontou "4 catálogos, 2 reconhecedores de
intenção" e o custo de registrar uma função nova em 3 ou 4 lugares. O INT-14 pediu para verificar se tudo deriva de uma fonte e,
se sim, migrar com teste de equivalência; se não, documentar por quê.

### O que existe de fato

| Catálogo | Arquivo | O que descreve | Unidades | Quem consome |
| --- | --- | --- | --- | --- |
| Fichas de capacidade do Boot | `runtime/Mariliz.Application/Boot/CapabilityCatalog.cs` | O que o Spock sabe fazer para a pessoa: id, domínio, métodos do protocolo, tela, classe de operação, termos ponderados, dicas, agentes e skills que apoiam | 53 (29 diretas, 22 de encaminhamento, 2 compostas) | `IntentRecognizer`, `BootService`, `PermissionEvaluator`, `McpBootDispatcher`, tela Início |
| Ferramentas MCP | `Mcp/McpCatalog.cs` (+ `McpToolGuide.cs`) | O contrato com o agente externo: nome da ferramenta, schema de entrada e saída, `readOnly`; o guia diz quando chamar | 37 fixas, mais as de nuvem liberadas por projeto | servidor MCP, tela Agentes, bloco de `CLAUDE.md`/`AGENTS.md`/regra do Cursor |
| Componentes do Harness | `Harness/Catalog.cs` + `Assets/catalog/components.json` (`HarnessCatalogService`) | Arquivos que o Spock grava no projeto: agentes, skills, regras, hooks, ligação com IDE, com versão, hash e estado no lock | 36 | plano e aplicação do Harness, tela Biblioteca de capacidades |
| CLIs de agentes | `AiTools/AiToolCatalog.cs` (+ `Discovery/AiEnvironments.cs`) | Como chamar cada CLI em modo só de leitura: executável, argumentos de trava, credenciais que não passam para o filho | 4 (Claude Code, Cursor, Codex, Gemini) | `AiToolService`, `AgentRunService` |

| Reconhecedor | Arquivo | O que faz | Entrada e saída |
| --- | --- | --- | --- |
| Léxico do Boot | `Boot/IntentRecognizer.cs` | Pontua os termos ponderados das fichas, com dica, contexto e regra de desempate que prefere perguntar a adivinhar; segundo estágio opcional por modelo | texto, dica, projeto aberto → capacidade, pergunta ou nada |
| Sugestão da interface | `desktop/ui/src/features/ask/domain/intent.ts` | Escolhe entre quatro caminhos (`request`, `agent`, `assistant`, `idea`) por sinais simples, sem motor, a cada tecla na paleta de comandos | texto → um de quatro tipos |

`ContextIntents` (`Context/ContextPackage.cs`) não é um reconhecedor: é a enumeração fechada das intenções do contexto
(`bootstrap`, `development`, ...). Entra aqui só porque o guia do MCP cita os valores dela.

## Decisão

**Não unificar.** Cada catálogo continua a fonte da sua própria unidade, e a consistência entre eles é verificada por teste.

### Por que não derivam de uma fonte

1. **As unidades são diferentes e a relação entre elas não é um para um.** Uma ficha do Boot é uma tarefa da pessoa; uma
   ferramenta MCP é uma chamada com schema; um componente do Harness é um arquivo com hash; uma CLI é uma linha de comando.
   Não existe hoje um campo que ligue ferramenta a ficha (só 13 fichas são executadas pelo `spock_boot`, e nenhuma ferramenta
   MCP é "a" ficha de alguma). Derivar exigiria inventar esse mapa, e inventá-lo é mudar o significado de ferramentas.
2. **Os ciclos de vida são diferentes.** O texto do Harness entra no hash do lock de cada projeto: mudar uma ficha do
   Harness exige subir a versão do componente e propor atualização em todo projeto preparado. As fichas do Boot não gravam
   nada em projeto nenhum. Uma fonte única acoplaria os dois.
3. **O catálogo de CLIs é fronteira de segurança.** Os argumentos de trava e a lista de credenciais retiradas do filho não
   podem ser um derivado de texto de produto.
4. **Os dois reconhecedores têm propósitos diferentes.** O da interface roda sem motor, a cada tecla, e só escolhe a *família*
   de tela; o do Boot escolhe a *ficha*. Derivar o primeiro do segundo exigiria uma ida ao motor por tecla ou gerar o léxico
   em TypeScript, e hoje 9 das 19 frases da fixture divergem de propósito (a interface vê "risco" e manda para o assistente;
   o Boot tem a ficha de riscos). Unificar mudaria o resultado de frases reais. O `IntentRecognizer` também é o que o brief da
   tarefa (INT-07) usa: a API dele fica como está.
5. **O que podia derivar já deriva.** O texto do servidor MCP e o bloco dos arquivos da equipe saem do `McpToolGuide`
   (INT-04), que o teste amarra ao `McpCatalog`; o schema de saída de cada ferramenta é amarrado ao contrato em
   `contracts/schemas/mcp/`.

### O que o teste prova hoje

`CapabilityCatalogsConsistencyTests` (C#) e o bloco "fixture compartilhada" de `intent.test.ts` (vitest):

- toda ferramenta MCP citada por ficha do Boot, guia, bloco gerado, regra do Cursor e ativos do Harness existe no `McpCatalog`
  (as de nuvem por leitura, `aws_*`, `azure_*` e `gcp_*`, dependem do projeto e não estão no catálogo fixo: citar uma pelo nome
  completo reprova, só o prefixo genérico passa);
- todo agente e skill citado por uma ficha existe no catálogo do Harness, com o tipo certo, e o agente tem arquivo de definição;
- as quatro dicas do Boot (`request`, `agent`, `assistant`, `idea`) são as mesmas em `BootService`, nas fichas, em `BootHint` e
  em `AskKind`; cada uma leva a uma única ficha; o mapa `CAPABILITY_BY_KIND` (`home/request-flow/use-request-flow.ts`) e a rota de cada caminho da
  interface (`ASK_OPTIONS`) são os da ficha que leva a dica;
- as 19 frases da fixture: o que a interface sugere (vitest) e o que o Boot resolve (C#) estão fixados, e toda divergência
  entre os dois tem `reason` escrito; concordância não pode ter `reason`;
- o guia do `spock_context_bootstrap` cita toda intenção de contexto que o MCP oferece;
- toda CLI de agente tem ambiente de IDE, exceto o Gemini (declarado), e a ficha `ai.agents_detect` cita todas.

### Divergências conhecidas (listadas; a do guia foi corrigida em 2026-12-12)

| Divergência | Efeito | Por que não foi corrigida neste item |
| --- | --- | --- |
| ~~O guia de `spock_context_bootstrap` cita `architecture` como `intent`, e a ferramenta recusa esse valor~~ **Corrigida em 2026-12-12.** O lado certo era a ferramenta: `ContextIntents.ForMcp` deixa `architecture` de fora de propósito (a arquitetura vai por `spock_architecture_assessment_*` e pela CLI). O guia deixou de citar o valor; os componentes `mariliz.ide.claude-bootstrap`, `mariliz.ide.codex-bootstrap` e `mariliz.ide.cursor-rule` subiram para 0.1.1, então cada projeto já configurado recebe a atualização proposta. **Superada em 2026-12-21 pela entrega 6.5:** `ForMcp` passou a incluir `architecture` (com o mapa de módulos), o guia voltou a citá-la e os três componentes subiram para 0.1.3 | O teste não aceita mais nenhuma exceção: o guia só pode citar valores de `intent` que `ForMcp` aceita |
| O Gemini está em `AiToolCatalog` e não em `AiEnvironments` | Existe como CLI chamável, mas o Harness não projeta arquivos para ele | É de propósito: não há formato de projeção definido para ele |
| 9 das 19 frases da fixture levam a caminhos diferentes na interface e no Boot | A interface sugere "assistente" para "riscos" e o Boot resolve a ficha de riscos | Propósitos diferentes (ver acima); a pessoa vê e troca o caminho sugerido pela interface |

## Consequências

- Função nova continua a ser registrada em mais de um lugar, mas esquecer um deles reprova teste em vez de aparecer em
  produção: ferramenta MCP nova exige entrada no `McpToolGuide` e schema (já era assim); citação a ferramenta, agente ou
  skill que não existe reprova; dica nova ou rota trocada reprova.
- Se um dia o Boot precisar executar por MCP o que uma ferramenta já faz, o mapa ferramenta-ficha entra como campo opcional
  da ficha (contratos só ganham campos opcionais), com este teste estendido para conferi-lo.
- Não verificado: o comportamento de um agente real diante do guia (INT-00); o léxico da interface contra frases fora da
  fixture.
