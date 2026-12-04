# Model Hub — Custo estimado (tabela local)

**Data:** 2026-12-04  
**Escopo:** estimativa em USD a partir de tokens já medidos × tabela local `ModelPrices`.  
**Não é:** fatura do provedor, cobrança, teto em dinheiro (`maxCostUsd` continua 0 / tokens).

## Comportamento

1. `ModelPrices`: USD por 1M tokens (entrada/saída) por id de modelo do catálogo (inclui gateways compatible).
2. Cada `ChatCompletion` / resposta do broker traz `costUsd` estimado.
3. `run.usage` soma a estimativa pelas linhas do diário (modelo + tokens); modelo ausente ou sem preço contribui 0.
4. UI de Uso mostra “Custo estimado (USD)” e deixa claro que é tabela local.

## Critérios de aceite

| # | Critério | Evidência |
| --- | --- | --- |
| 1 | Todo modelo do catálogo (e gateways) tem preço | `ModelPricesTests` |
| 2 | Broker devolve estimativa ≠ 0 para gpt-4o-mini com tokens | `ModelBrokerTests` |
| 3 | `run.usage.costUsd` = soma das estimativas das linhas | `RunUsageTests` |
| 4 | Schema UI aceita número; fixture com valor | `run-usage.json`, `usage.ts` |

```powershell
dotnet test runtime/tests/Mariliz.Application.Tests/Mariliz.Application.Tests.csproj --filter "FullyQualifiedName~ModelPricesTests|FullyQualifiedName~ModelBrokerTests|FullyQualifiedName~RunUsageTests"
```

## Próximo

1. Exibir custo por modelo na tabela de Uso.  
2. Revisar taxas quando o provedor publicar tabela nova (versão da tabela no doc/código).  
3. Opcional: teto `maxCostUsd` real só com decisão de produto (hoje o limite continua em tokens).
