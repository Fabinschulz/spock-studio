# Model Hub — OpenRouter catálogo dinâmico e modelos grátis

**Data:** 2026-12-15  
**Escopo:** discovery do catálogo da conta OpenRouter + flag `free` + filtro na UI. Allowlist de host/path mantida.  
**Origem:** porta do Kaivor (`openrouter-models.cjs` / `feature-openrouter-v1`).

## Comportamento

1. Ao conectar `compatible` + `gateway=openrouter`, o motor chama `GET https://openrouter.ai/api/v1/models/user` (Bearer, sem redirect).
2. Parse marca `free` só se **todo** o `pricing` for zero (`OpenRouterCatalog.IsFree`).
3. Cache em `models/compatible/openrouter-catalog.json`; falha de rede → lista estática do código.
4. `model.connection` expõe `models[].free`; a UI oferece “Somente modelos grátis do OpenRouter” quando há algum grátis.
5. Chat continua só em `…/chat/completions` allowlisted — o catálogo é path separado, também fechado.

## Testes

```powershell
dotnet test runtime/tests/Mariliz.Application.Tests/Mariliz.Application.Tests.csproj --filter "FullyQualifiedName~OpenRouterCatalogTests"
```
