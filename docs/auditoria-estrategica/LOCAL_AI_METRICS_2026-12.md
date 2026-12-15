# Metricas por lease do hub local (RF-009)

**Data:** 2026-12-15  
**Escopo:** registrar load/unload de cada lease local (sem texto de prompt/resposta), ate 200 entradas.  
**Base:** GPU dedicada + ladder (`LOCAL_GPU_DEVICE_2026-12.md`).

## Comportamento

1. `LocalAiGovernor.LeaseAsync` grava `LocalAiMetricRecord` (modelo, perfil, warm, loadMs, unloadMs, ok).
2. Persistencia em `local-ai/metrics.json` (`FileLocalAiMetricsStore`); falha de IO nao quebra o pedido.
3. `localmodel.status` → `ai.metrics` com os 20 mais recentes (mais novo primeiro).

## Fora deste corte

- Tokens/tokens por segundo da geracao, memoria do processo, fila com espera, tela AI Hub dedicada.
