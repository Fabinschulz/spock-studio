# Hub local — perfis e unload idle

**Data:** 2026-12-15  
**Escopo v1:** perfis Automático/Econômico/Equilibrado/Desempenho + lease por chat + unload após idle.  
**Base:** empilhado sobre motor embutido (`LOCAL_ENGINE_EMBEDDED_2026-12.md`). Origem: Kaivor `feature-local-ai-hub-v1` (incremento mínimo).

## Comportamento

1. `localmodel.status` inclui `ai` só com motor `embedded`.
2. `localmodel.setAiProfile` grava o perfil em `local-ai/policy.json`.
3. Cada chat local abre um lease; ao soltar o último, agenda unload (`idleSeconds`; 0 → grace 1,5 s).
4. «Ativar» continua pinando via `EnsureLoaded` (sem idle até desativar).

## Fora deste corte

- Metricas de geracao (tokens/s), tela AI Hub dedicada.
- Ladder / GPU / metricas de lease: `LOCAL_START_LADDER_2026-12.md`, `LOCAL_GPU_DEVICE_2026-12.md`, `LOCAL_AI_METRICS_2026-12.md`.
