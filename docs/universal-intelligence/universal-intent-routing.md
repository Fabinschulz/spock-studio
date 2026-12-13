# Universal Intent Routing

> Evolução do reconhecimento de intenção e do roteamento conversacional.
> Base: `IntentRecognizer`, `ModelIntentStage`, `CapabilityCatalog`, Home `AskKind`.
> ADR relacionada: [0010](../architecture/adr/0010-universal-boot.md), [0016](../architecture/adr/0016-catalogos-de-capacidade-nao-derivam-de-uma-fonte.md).

## 1. Estado atual

| Mecanismo | Onde | Comportamento |
| --- | --- | --- |
| Léxico ponderado | `Boot/IntentRecognizer.cs` | Termos das fichas; desempate pergunta; `MinScore`/`ClarifyGap` |
| Estágio modelo | `Boot/ModelIntentStage.cs` | Só se léxico não resolve; proposta aceita por regra `WithModel` |
| Hint UI | `AskKind` → `CAPABILITY_BY_KIND` | Reforço; ainda **obriga** a pessoa a marcar tipo |
| Sugestão local | `desktop/.../ask/domain/intent.ts` | Quatro caminhos na paleta; **não** é o reconhecedor do motor |

Decisão estruturada atual (`IntentResult`): resolution, capabilityId, source (`text`|`explicit`|`model`),
domain, candidates, question, objective, modelStage.

## 2. Alvo — híbrido

```text
Regras determinísticas (comandos e capabilityId explícito)
        │
        ▼
Léxico + fatos do projeto/sessão (BootFacts)
        │
        ▼
Recuperação leve pelo Context Engine (quando ambíguo ou engenharia)
        │
        ▼
Classificação semântica / modelo (segundo estágio, medido por eval)
        │
        ▼
Confirmação se ambiguidade relevante
        │
        ▼
Roteamento determinístico → Capability (+ Permission)
```

O modelo **não** escolhe ferramenta livremente. Toda intenção produz `IntentDecision` auditável:

```text
Intent → Context → Capability → Permission → Plan → Execution|Navigation → Evaluation
```

## 3. Roteamento inteligente para menus

Não é redirect seco. O Boot devolve texto + ações + rota.

| Solicitação | Destino | Capacidade típica |
| --- | --- | --- |
| Listar tarefas Jira | Trabalho / Backlog | `management.open_items` |
| Revisar código | Qualidade | `quality.review_changes` |
| Criar ideia | Ideias | `ideas.idea_to_project` |
| Criar projeto | (jornada) | composição ideia→… |
| Configurar MCP | Conexões | handoff (credencial na tela) |
| Configurar Harness | Engenharia / Configurar | `engineering.configure` |
| Project Brain | Projeto / Conhecimento | `engineering.knowledge` + mapa |
| Executar QA | Qualidade | `quality.assess_system` / gates |
| Infraestrutura | Infraestrutura | `infrastructure.*` |
| Indicadores | Gestão | `management.tracking` / report |

### Harness Awareness no roteamento

Se a capacidade exige engenharia e `BootFacts` diz Harness ausente/inválido/desatualizado:

1. Explicar impacto em linguagem simples.
2. Oferecer: configurar (fluxo **real** Configurar), ver plano, manual, continuar sem (se política permitir).
3. **Não** implementar segundo apply de Harness.

## 4. Mudanças de produto (Fase 1)

1. **Home:** campo único; `AskKind` vira opcional/avançado, não obrigatório.
2. **Resposta conversacional** no card do Boot (já parcial) + chips de ação.
3. **Preservar** projeto, filtros e bootId ao navegar (`handoffState`).
4. Estender eval de intenção com frases da visão (Jira, Brain, MCP, riscos, e2e).
5. Telemetria: `source`, candidatos próximos, clarificações, handoffs.

## 5. O que não fazer

- Substituir o léxico por um agente LangGraph de roteamento (rejeitado na ADR-0010).
- Unificar catálogo Boot com MCP/Harness (rejeitado na ADR-0016).
- Deixar o modelo inventar capabilityId fora do registry.
