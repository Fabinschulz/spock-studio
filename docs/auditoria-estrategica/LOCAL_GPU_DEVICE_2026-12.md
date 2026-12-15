# Escolha de GPU dedicada (RF-015)

**Data:** 2026-12-15  
**Escopo:** listar dispositivos do `llama-server` e, com kinds mistos, passar `--device` na ladder de GPU.  
**Base:** ladder + passo aprendido (`LOCAL_START_LADDER_2026-12.md`).

## Comportamento

1. `LlamaDeviceProbe` roda `llama-server --list-devices` (sem shell, 10 s), cacheia o resultado.
2. `LlamaGpuDevices.Parse` aceita só ids seguros e GPUs com memória &gt; 0; classifica dedicated / integrated / software / unknown.
3. Com kinds diferentes, `Recommend` devolve até 4 ids do melhor kind (ex.: dedicada); com um só kind ou uma GPU, não passa `--device`.
4. Os passos GPU da ladder recebem o device; CPU continua com `--device none` quando `-ngl 0`.

## Fora deste corte

- Override manual de GPU na UI, métricas por request, tela AI Hub dedicada, empacote macOS/Linux.
