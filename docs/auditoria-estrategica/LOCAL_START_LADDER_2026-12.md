# Ladder de arranque local (GPU → CPU) + passo aprendido

**Data:** 2026-12-15  
**Escopo:** RF-010 do Kaivor AI Hub — tentar GPU, GPU com contexto menor, CPU; lembrar o passo que funcionou por modelo.  
**Base:** motor embutido + hub mínimo (`LOCAL_ENGINE_EMBEDDED_2026-12.md`, `LOCAL_AI_HUB_2026-12.md`).

## Comportamento

1. `LlamaCppEngine.EnsureLoadedAsync` percorre `LlamaStartLadder.Profiles` (gpu → gpu-small-context → cpu → cpu contexto 4096).
2. Falha com stderr de memória/GPU (ou processo morto no boot) → próximo perfil; timeout sem esse sinal → para.
3. Sucesso grava `{ step, contextSize, updatedAt }` em `local-ai/tuning.json` (`FileLocalAiTuningStore`).
4. Próximo load começa no passo aprendido (pula GPU se o último êxito foi CPU).
5. Remover o modelo limpa o tuning daquela ref; `-ngl 0` usa `--device none`.

## Fora deste corte

- Escolha de GPU dedicada: `LOCAL_GPU_DEVICE_2026-12.md`.
- Métricas por request, tela AI Hub dedicada, empacote macOS/Linux.
