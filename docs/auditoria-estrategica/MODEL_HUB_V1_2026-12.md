# Model Hub v1 — Failover entre provedores

**Data:** 2026-12-04  
**Escopo:** reserva automática entre provedores **já configurados** (chave no keyring), sem abrir allowlist de endpoints.  
**Fora deste corte:** endpoint OpenAI-compatible customizado, custo estimado, health proativo, roteamento por latência/preço.

## Problema

Com duas ou mais chaves, uma falha transitória do provedor escolhido (timeout, indisponível, sobrecarga) derrubava a chamada inteira. A chave do segundo provedor ficava ociosa.

## Comportamento

`ModelGateway.ChatAsync` monta candidatos na ordem:

1. Provedor/modelo da **finalidade** (ou o padrão).
2. Demais provedores com chave, na ordem do catálogo (`ModelProviders.All`), cada um com o modelo escolhido para aquela finalidade nele ou o default do provedor.

Em falha com código em `{ MODEL_TIMEOUT, MODEL_UNAVAILABLE, MODEL_OVERLOADED }` e mais de um candidato, tenta o próximo.  
**Não** faz reserva em `MODEL_AUTH_FAILED`, `MODEL_RATE_LIMITED`, `MODEL_INVALID_RESPONSE` (nem códigos fora do conjunto): a falha é da chave, do pedido ou do contrato.

A resposta (`ChatCompletion`) passa a expor:

| Campo | Significado |
| --- | --- |
| `Provider` | Quem atendeu |
| `FallbackFrom` | Provedor pedido originalmente, se houve reserva; senão `null` |

Allowlist de endpoints e redaction de chave **não mudam**.

## Critérios de aceite

| # | Critério | Evidência |
| --- | --- | --- |
| 1 | Timeout / unavailable / overloaded no escolhido → próximo configurado atende | `Falha_transitoria_do_provedor_escolhido_passa_ao_proximo_configurado` |
| 2 | Auth failed **não** troca de provedor | `Recusa_de_chave_nao_faz_reserva_para_outro_provedor` |
| 3 | Um só provedor configurado: falha transitória sobe como antes | `Sem_outro_provedor_a_falha_transitoria_volta_como_estava` |
| 4 | Sucesso no pedido: `FallbackFrom` nulo; um único chat HTTP | `Sucesso_no_provedor_pedido_nao_marca_reserva` |
| 5 | Chave de A nunca vai ao endpoint de B | testes multi-provedor existentes |

Comando:

```powershell
dotnet test runtime/tests/Mariliz.Application.Tests/Mariliz.Application.Tests.csproj --filter "FullyQualifiedName~MultiProviderModelTests"
```

## Peças

| Peça | Onde |
| --- | --- |
| Candidatos + failover | `ModelGateway.ChatAsync` / `Candidates` / `FailoverCodes` |
| Telemetria mínima na conclusão | `ChatCompletion.Provider`, `FallbackFrom` |
| Testes | `MultiProviderModelTests` |

## Próximo (não neste corte)

1. Endpoint OpenAI-compatible **allowlisted** (host explícito na allowlist; sem URL livre).  
2. Custo estimado por finalidade/provedor (tabela local + tokens já retornados).  
3. Preferência opcional de “não usar reserva” por finalidade.  
4. Health / circuit breaker leve (evitar martelar provedor em OVERLOADED).
