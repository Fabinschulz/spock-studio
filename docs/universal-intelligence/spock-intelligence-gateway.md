# SPOCK Intelligence Gateway

> Modo 2: o usuário permanece na IDE; o Spock amplifica. Complementa
> [integration-audit](../integration-audit/README.md) sem substituí-lo.

## 1. Papel

Fornecer, por contratos estáveis:

- contexto do projeto (Context Engine / Brain);
- regras, skills e agentes do Harness;
- ferramentas MCP;
- políticas e aprovações do Spock;
- avaliação e evidências pós-execução (onde a IDE permitir hooks).

O agente da IDE **raciocina e edita**. O Spock **não** finge controlar o que a IDE não expõe.

## 2. Arquitetura de adaptadores

Cada `IIdeAdapter` declara capacidades reais com estado:

`Supported` | `PartiallySupported` | `Unsupported` | `NotVerified`

Capacidades a declarar (mínimo):

descoberta, configuração, sessão, contexto inicial, injeção por prompt, MCP, hooks,
ferramentas, eventos, execução de agentes, streaming, histórico, aprovações,
cancelamento, recuperação, resultado, observabilidade.

Hoje o Spock implementa sobretudo **projeção de arquivos** (Harness) + **MCP server** +
**hooks de contexto**. Isso **não** é sessão governada de ponta a ponta.

## 3. Superfície comum (já existente)

| Canal | Uso |
| --- | --- |
| MCP `spock_*` | Ferramentas de leitura/análise; `spock_boot`, `spock_context_bootstrap`, busca, revisão… |
| Hook SessionStart | Bootstrap curto + ponteiro para MCP |
| Hook UserPromptSubmit | Onde a IDE permitir injeção |
| Hook Stop | Lembrete de verificação (INT-05: Claude/Codex `decision`/`reason`; Cursor `followup_message`) |
| Instruções (`CLAUDE.md` / rules / `AGENTS.md`) | Sempre; reserva quando hook falha |

## 4. Separação dos três gateways

```text
IDE Agent  ──usa──►  Intelligence Gateway (MCP/Context/Harness)
     │
     └──opcional──►  Agent Gateway (App Server / SDK oficiais)
                          │
Model Gateway ◄───────────┘  (só com credencial Spock ou runtime oficial da IDE)
```

Assinatura Cursor/Claude/Codex **≠** chave de API do Spock. Sem engenharia reversa.

## 5. PoCs obrigatórias

| POC | Objetivo |
| --- | --- |
| 2 | IDE → MCP: tools, Brain, lexical, semantic (se houver), Harness, audit |
| 3 | Codex App Server/SDK: o que o Spock controla de fato |
| 4 | Limites honestos multi-IDE via `surface` em `ide.diagnostics` (sem presumir controle do modelo interno; sem RealSession) |

Detalhe por IDE: [ide-adapter-compatibility.md](ide-adapter-compatibility.md).
