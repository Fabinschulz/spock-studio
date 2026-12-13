# ADR-0019 — Persistência de sessão do Workspace distinta do Boot e do Harness

**Status:** proposta em 2026-12-12, aguarda o dono.
**Contexto:** [../../universal-intelligence/spock-workspace-architecture.md](../../universal-intelligence/spock-workspace-architecture.md).

## Contexto

A visão Universal Intelligence pede conversas persistentes no SPOCK Workspace. Já existem:

- `projects/<id>/boots/` — intake e checkpoints do Boot (não escreve no repo);
- diários / checkpoint LangGraph — execuções com aprovação e undo;
- lock do Harness — arquivos gerenciados no projeto.

Reusar o diário de execução para chat misturaria "o que a pessoa disse" com "o que o
Spock gravou no projeto" e poderia manter o projeto bloqueado durante uma conversa
de leitura. Reusar o Boot store misturaria orquestração de pedido com histórico multi-turno.

## Decisão proposta

1. Criar store **`WorkspaceSession`** (mensagens, refs de anexos, bootIds correlatos,
   projectId, crumbs de navegação), em pasta de dados do Spock.
2. **Não** armazenar histórico conversacional no lock do Harness nem como `RunKind`.
3. Correlação com Boot/execução por ids, sem copiar payloads sensíveis.
4. Fechar o app restaura a sessão sem reabrir apply de Harness.
5. Toda mensagem continua podendo passar pelo Boot; a sessão não despacha LangGraph
   direto da UI.

## Alternativas rejeitadas

- Chat só em `localStorage` (perde evidência e correlação com auditoria).
- Um único store "Activity" para boots + runs + chat.

## Consequências

- Fase 3 do roadmap depende desta ADR.
- Retenção e redação de segredos na sessão precisam de política (alinhar à auditoria).
- UI de Home na Fase 1 pode usar timeline efêmera até o store existir.
