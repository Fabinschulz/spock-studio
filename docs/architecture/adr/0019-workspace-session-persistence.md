# ADR-0019 — Persistência de sessão do Workspace distinta do Boot e do Harness

**Status:** aceita em 2026-12-13 — store `WorkspaceSession` distinto de Boot/Harness; v1 com `workspace.session.read` / `append`.
**Contexto:** [../../universal-intelligence/spock-workspace-architecture.md](../../universal-intelligence/spock-workspace-architecture.md).

## Contexto

A visão Universal Intelligence pede conversas persistentes no SPOCK Workspace. Já existem:

- `projects/<id>/boots/` — intake e checkpoints do Boot (não escreve no repo);
- diários / checkpoint LangGraph — execuções com aprovação e undo;
- lock do Harness — arquivos gerenciados no projeto.

Reusar o diário de execução para chat misturaria "o que a pessoa disse" com "o que o
Spock gravou no projeto" e poderia manter o projeto bloqueado durante uma conversa
de leitura. Reusar o Boot store misturaria orquestração de pedido com histórico multi-turno.

## Decisão

1. Criar store **`WorkspaceSession`** (mensagens, refs de anexos, bootIds correlatos,
   projectId, crumbs de navegação), em pasta de dados do Spock —
   `projects/{id}/sessions/workspace.json`.
2. **Não** armazenar histórico conversacional no lock do Harness nem como `RunKind`.
3. Correlação com Boot/execução por ids, sem copiar payloads sensíveis.
4. Fechar o app restaura a sessão sem reabrir apply de Harness.
5. Toda mensagem continua podendo passar pelo Boot; a sessão não despacha LangGraph
   direto da UI.

**v1 (mínimo):** mensagens `user`/`assistant` + `bootId` opcional; métodos
`workspace.session.read` e `workspace.session.append`.

**Crumbs de navegação:** `crumbs[]` opcional no mesmo contrato (`route` / `label` /
`at` / `bootId`); gravados no handoff do Boot quando a pessoa abre a tela sugerida.
Sessões antigas sem `crumbs` continuam válidas.

**Refs de anexos:** `messages[].attachments[]` opcional (`id` / `name` / `mediaType` /
`byteLength`) — só metadados, sem bytes no store. Só em mensagens `user`. O Boot ainda
não consome o arquivo; a UI deixa isso explícito. Retenção avançada e leitura pelo
Boot/Gateway ficam para entregas seguintes. Sessões antigas sem `attachments` continuam
válidas.

**Várias conversas por projeto (emenda de 2026-12-16):** cada conversa é um arquivo
`projects/{id}/sessions/{sessionId}.json`. O id é `workspace` (a conversa de sempre, que
continua no mesmo arquivo) ou `ses-` seguido de 12 dígitos hexadecimais; qualquer outro id é
recusado antes de tocar o disco. O documento ganha `sessionId`, `title`, `createdAt` e
`archivedAt`; um arquivo antigo sem esses campos é a conversa `workspace`. Métodos novos:
`workspace.session.list` (aberto; busca no título e no texto, arquivadas só a pedido),
`create`, `rename`, `archive` e `delete` (da pessoa). `read`, `append` e `conversation.turn`
aceitam `sessionId` opcional; sem ele vale `workspace`. O turno lê só o histórico da conversa
pedida, então duas conversas do mesmo projeto não se misturam, e conversas de projetos
diferentes já ficam em pastas diferentes. Excluir apaga o arquivo e pede confirmação na tela.
Limite de 500 conversas por projeto (`SESSION_LIMIT`). Conversa sem projeto aberto ainda não é
guardada.

**Turno do Boot gravado pelo motor (emenda de 2026-12-17):** `boot.start` e `boot.resume` aceitam
`sessionId` opcional (e `boot.start`, `continuesTurn`). Com ele, o Boot guarda a conversa no
registro e, ao terminar, o motor acrescenta a pergunta e a manchete da resposta (`bootId` na
mensagem do assistente), uma vez por Boot; a retomada herda a conversa do Boot de origem ou usa
a aberta, e só repete a pergunta se o Boot de origem não a deixou. Boot sem `sessionId` (IDE,
rotina) não grava turno. A interface só informa a conversa e relê a sessão.

## Alternativas rejeitadas

- Chat só em `localStorage` (perde evidência e correlação com auditoria).
- Um único store "Activity" para boots + runs + chat.

## Consequências

- Fase 3 do roadmap depende desta ADR.
- Retenção e redação de segredos na sessão precisam de política (alinhar à auditoria).
- UI de Home na Fase 1 pode usar timeline efêmera até o store existir.
