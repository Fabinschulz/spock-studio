# Visão — SPOCK Universal Intelligence Gateway

> Princípio central: **o modelo raciocina e produz; o Spock contextualiza, orienta, governa, amplia e valida.**
>
> O Spock não é outro chatbot, outra IDE nem um agregador de modelos. É a camada de inteligência
> que acompanha o usuário e o projeto, independentemente do ambiente de trabalho.

## 1. Dois modos, um núcleo

```text
                    ┌─────────────────────────────────────┐
                    │     SPOCK Intelligence Core         │
                    │  Brain · Context · Harness ·        │
                    │  Capabilities · Judges · Audit      │
                    └──────────────┬──────────────────────┘
                                   │
              ┌────────────────────┼────────────────────┐
              ▼                                         ▼
   ┌─────────────────────┐                 ┌──────────────────────────┐
   │  Modo 1             │                 │  Modo 2                  │
   │  SPOCK Workspace    │                 │  Intelligence Gateway    │
   │  Conversa nativa    │                 │  Claude · Cursor · Codex │
   │  Sessão persistente │                 │  MCP · Hooks · Context   │
   └─────────────────────┘                 └──────────────────────────┘
              ▲                                         ▲
              │            Universal Boot               │
              └────────────────────┬────────────────────┘
                                   │
                            Intent · Facts ·
                            Permission · Plan
```

| Modo | O usuário... | O Spock... |
| --- | --- | --- |
| **Workspace** | Trabalha no Spock, como num agente de desenvolvimento moderno | Interpreta, contextualiza, executa capacidades, governa, avalia, mostra evidências |
| **Intelligence Gateway** | Continua na IDE preferida | Amplifica o agente da IDE com contexto, ferramentas, regras, memória e validação |

Implementações paralelas das mesmas capacidades entre os dois modos são **proibidas**.
UI e adaptadores de IDE consomem os mesmos contratos.

## 2. Experiência desejada (Home)

O usuário abre o Spock e encontra um **campo conversacional principal**.
Não precisa escolher de antemão "pedido", "ideia" ou "avaliação".

Exemplos de fala natural e destino interno (invisível ao usuário):

| Fala | Capacidade / área |
| --- | --- |
| Listar tarefas do Jira | `management.open_items` / Trabalho |
| Revisar o código que alterei | `quality.review_changes` / Qualidade |
| Configurar o Harness | `engineering.configure` / Engenharia (fluxo real Configurar) |
| Criar uma ideia de produto | `ideas.idea_to_project` / Ideias |
| Ver o Project Brain | Conhecimento / mapa |
| Configurar MCP do banco | Conexões (tela; credenciais nunca no Boot) |
| Implementar tarefas pendentes | `composite.task_to_development` com Harness awareness |

Resposta típica (não redirecionamento seco):

> Encontrei a integração com Jira e o projeto selecionado. Antes de iniciar, verifiquei que
> ainda não há Harness de Engenharia configurado. Sem isso, os agentes podem trabalhar sem
> regras e validações do projeto.
>
> [Configurar automaticamente] [Ver o que será configurado] [Continuar sem Harness, se permitido]

## 3. Pipeline obrigatório

Toda solicitação passa por:

```text
Intake → Context → Authorization → Capability Routing → Execution Control → Evaluation → Audit
```

Etapas de Harness, RAG, Brain, LangGraph, Judges e Quality são **selecionadas por política**,
não forçadas em toda chamada. Obrigatórios em todas: identidade do escopo, contexto mínimo,
autorização determinística, rastreabilidade e registro do que foi (ou não) usado e por quê.

## 4. Separação de gateways

| Gateway | Responsabilidade | Hoje |
| --- | --- | --- |
| **Model** | Provedores, credenciais, finalidades, limites, streaming, fallback | `ModelGateway` / `ModelBroker` |
| **Agent** | Runtimes externos (CLI, App Server, SDKs oficiais) | Parcial (CLI leitura) |
| **Intelligence** | Contexto, Brain, Harness, MCP, políticas, evals, evidências | Peças existem; falta fachada |

O Spock **não** extrai tokens de assinatura de IDE. Credencial de API própria é cobrada e
declarada. Cada execução informa identidade, credencial e modelo usados.

## 5. O que não fazer

- Segundo Boot / segundo Harness / segundo índice.
- Orquestrador LangGraph e MAF competindo pela mesma aprovação.
- Afirmar suporte de IDE sem PoC.
- Nota única de "qualidade da IA" sem método.
- Memória que o modelo altera sozinho (promoção controlada apenas).

## 6. Critério de sucesso (produto)

O diferencial competitivo: **qualquer modelo ou agente** fica mais contextualizado, governado,
consciente do projeto e verificável — **sem** prender o usuário a uma IDE, um modelo ou um provedor.

Detalhe técnico: [universal-intelligence-architecture.md](universal-intelligence-architecture.md).
Roadmap: [universal-intelligence-roadmap.md](universal-intelligence-roadmap.md).
