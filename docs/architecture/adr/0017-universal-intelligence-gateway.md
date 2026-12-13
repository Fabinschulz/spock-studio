# ADR-0017 — Dual mode Workspace + Intelligence Gateway sobre o mesmo núcleo

**Status:** proposta em 2026-12-12, aguarda o dono.
**Contexto completo:** [../../universal-intelligence/](../../universal-intelligence/README.md).

## Contexto

O Spock já tem Boot, Context Engine, Harness, MCP, Project Brain e workflows LangGraph.
A Home já envia pedidos ao Boot, mas ainda incentiva escolher o tipo de atividade. As IDEs
recebem projeção de Harness e ferramentas MCP, sem sessão governada de ponta a ponta.
Há risco de construir um "chat Workspace" e um "gateway IDE" com cópias das mesmas
capacidades.

## Decisão proposta

1. **Dois modos de superfície, um Intelligence Core.** Workspace (conversa nativa) e
   Intelligence Gateway (IDE via MCP/hooks/adaptadores) consomem os mesmos serviços.
2. **Universal Boot permanece o intake** de UI, MCP, hooks e futuro CLI (ADR-0010).
3. **Não criar** segundo Harness, segundo índice, segundo reconhecedor autoritativo nem
   orquestrador paralelo de aprovação.
4. **Model Gateway, Agent Gateway e Intelligence Gateway** são responsabilidades
   separadas; só o Model Gateway está maduro hoje.
5. **Adaptadores de IDE** declaram Supported / PartiallySupported / Unsupported /
   NotVerified; Supported exige prova.
6. Entrega por fases 0–7 e PoCs obrigatórias no
   [roadmap](../../universal-intelligence/universal-intelligence-roadmap.md).

## Alternativas rejeitadas

- Agregar só modelos na Home (vira chatbot).
- Forçar o usuário a abandonar a IDE.
- Controlar IDEs por protocolos privados ou tokens de assinatura.

## Consequências

- Fase 1 prioriza UX/intent sem reescrever o motor.
- Investimento em PoCs IDE/MAF antes de marketing de compatibilidade.
- Session store do Workspace exige ADR-0019 para não misturar com Harness.
