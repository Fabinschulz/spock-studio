# Model Hub — Endpoint OpenAI-compatible allowlisted

**Data:** 2026-12-04  
**Escopo:** provedor `compatible` com hosts **fixos** na allowlist (OpenRouter, Groq, DeepSeek). Sem URL livre.  
**Fora deste corte:** custo estimado, hosts locais (`localhost`), Azure OpenAI com resource na URL, health/circuit breaker.

## Comportamento

1. Catálogo `ModelCompatibleGateways`: id + host HTTPS + caminho + modelos.
2. `model.save` com `provider=compatible` **exige** `gateway` ∈ allowlist.
3. Transporte só aceita o endpoint do gateway escolhido (`ByEndpoint`); qualquer outro host → `MODEL_ENDPOINT_DENIED`.
4. Formato = OpenAI chat completions (`OpenAiFormat`).
5. Trocar de gateway descarta finalidades cujo modelo não existe no novo destino.
6. Failover v1 continua valendo: `compatible` entra na fila como qualquer provedor com chave.

## Critérios de aceite

| # | Critério | Evidência |
| --- | --- | --- |
| 1 | Host fora da lista / http é recusado | `Allowlist_so_aceita_hosts_conhecidos_e_https` |
| 2 | Connect sem gateway → `MODEL_GATEWAY_DENIED` | `Conectar_compatible_exige_gateway_da_lista_e_usa_o_endpoint_dele` |
| 3 | Chat vai ao endpoint do gateway escolhido | `Chat_compatible_vai_ao_host_allowlisted_com_o_modelo_dele` |
| 4 | `gateway` em OpenAI/Anthropic/Google é recusado | `Url_livre_e_gateway_em_provedor_fixo_sao_recusados` |

```powershell
dotnet test runtime/tests/Mariliz.Application.Tests/Mariliz.Application.Tests.csproj --filter "FullyQualifiedName~CompatibleModelGatewayTests"
```

## Peças

| Peça | Onde |
| --- | --- |
| Allowlist | `ModelCompatibleGateways` |
| Provedor | `ModelProviders.Compatible` |
| Preferência de host | `FileCompatibleGatewayStore` |
| Protocolo | `model.save` + `gateway` |
| UI | cartão OpenAI-compatible + escolha do destino |

## Próximo

1. Custo estimado por finalidade (tabela local + tokens).  
2. Avaliar Azure OpenAI / gateway corporativo só com host allowlisted adicional.  
3. Não abrir URL livre nem `http://localhost` sem decisão explícita de ameaça.
