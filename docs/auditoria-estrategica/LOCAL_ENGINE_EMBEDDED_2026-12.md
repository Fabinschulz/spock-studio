# Motor local embutido (llama.cpp)

**Data:** 2026-12-15  
**Escopo v1:** `llama-server` Windows x64, download GGUF com sha256, porta loopback `17834`, fallback Ollama.  
**Origem:** Kaivor `feature-built-in-local-llm-v1` (sem AI Hub / perfis ainda).

## Comportamento

1. Se `native/llama-win-x64/llama-server.exe` existir → motor `embedded`; senão → Ollama como antes.
2. Pull baixa o blob pinado do registry Ollama (`LocalModelCatalog.Digest` + tamanho); mismatch descarta `.partial`.
3. Arquivos em `{dataRoot}/local-models/<ref>.gguf`.
4. Ativar / chat chama `EnsureLoadedAsync` (sobe `llama-server` com `-ngl auto`, `--host 127.0.0.1`).
5. Catálogo alinhado ao Kaivor (10 modelos, incl. Llama e Qwen 3.x).

## Instalar o binário (dev)

```powershell
node scripts/install-windows-llama.cjs
```

## Ainda não nesta v1

- Métricas por request e tela AI Hub dedicada (hub mínimo: `LOCAL_AI_HUB_2026-12.md`)
- Ladder GPU→CPU com passo aprendido: `LOCAL_START_LADDER_2026-12.md`
- Escolha de GPU dedicada: `LOCAL_GPU_DEVICE_2026-12.md`
- Empacote no instalador Tauri / macOS / Linux
- Sanitização de tool schema para grammars
