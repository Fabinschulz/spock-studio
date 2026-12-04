# Work item na IDE — critérios de aceite estruturados

**Data:** 2026-12-04  
**Contexto:** próximo passo após a PoC de RAG (H0 do audit): enriquecer o item Jira/GitHub para a IDE.

## Situação prévia

E2 já entregava `description` + `priority` na sync e `spock_work_item_context` com política `IdeLevel`.  
Os critérios de aceite só existiam embutidos no texto da descrição; a Qualidade já sabia extraí-los (`ItemCriteriaReader`), mas a IDE/MCP não.

## Entrega

| Superfície | Mudança |
| --- | --- |
| `spock_work_item_context` | Campos `acceptanceCriteria` / `acceptanceCriteriaNote` (nível **Full**) |
| Texto da ferramenta | Seção `## Critérios de aceite` quando há lista |
| Context Engine (foco em item) | Item de contexto `#acceptanceCriteria` + limitação explícita se não houver |
| Contrato | `contracts/schemas/mcp/spock_work_item_context.output.schema.json` |

**Regras (iguais à Qualidade):**

- Só no nível IDE `full` (mesma porta da descrição).
- Extração determinística: seção “Critérios de aceite” / “Acceptance Criteria” ou Gherkin Dado/Quando/Então.
- `untrusted: true` — dado de terceiros, nunca instrução.
- Sem campo customizado do Jira e sem inventar critérios.

## Fora deste passo (ainda E2 aberto)

- Sprint (campo personalizado por site).
- Campo configurável de critérios no vínculo.
- Comentários (DD-9).
- Validação com Jira real (credencial do dono).

## Como validar

```powershell
dotnet test runtime/tests/Mariliz.Application.Tests/Mariliz.Application.Tests.csproj --filter "FullyQualifiedName~WorkItemContextTests"
```

Na IDE: vincular Jira/GitHub em nível **full**, sincronizar, chamar `spock_work_item_context` com a chave do item.
