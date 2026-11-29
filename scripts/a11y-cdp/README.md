# Auditoria de acessibilidade por CDP

Scripts de Node (22 ou mais, sem dependência a instalar além do `axe-core` já presente em `desktop/ui`) que dirigem o
aplicativo desktop real pelo Chrome DevTools Protocol e medem o que dá para medir sem um leitor de tela. O resultado e o
que ficou de fora estão em [docs/acessibilidade](../../docs/acessibilidade/AUDITORIA.md).

1. Suba o aplicativo com a porta de depuração aberta e um projeto **sintético** ativo:

   ```powershell
   $env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = '--remote-debugging-port=9333'
   pnpm --filter @mariliz/desktop-host tauri dev
   ```

2. Rode o que quiser (`$env:CDP_PORT` muda a porta; `$env:OUT_DIR` a pasta de saída, padrão `%TEMP%\spock-a11y`):

   | Script | Mede |
   | --- | --- |
   | `audit.mjs [rota…]` | landmarks, headings, regiões vivas, axe-core com contraste real, alvos de toque, ordem de foco por Tab |
   | `focus-diff.mjs [rota…]` | se cada parada de Tab tem sinal de foco com contraste ≥ 3:1 (captura focada contra desfocada) e se o controle focado está dentro da janela (um controle fora dela dá diferença zero e parece "sem sinal") |
   | `reflow.mjs` | estouro horizontal e texto cortado a 200% e 400% de zoom |
   | `media.mjs` | `prefers-reduced-motion` e `forced-colors` (alto contraste), com capturas |
   | `dialogs.mjs` | foco, armadilha de Tab e Esc em diálogos, menus e painéis |
   | `ax-names.mjs` | controle sem nome e landmark sem rótulo na árvore de acessibilidade |

Os scripts só leem a página e mandam teclas; nunca usam modelo nem chave. Rodam com o projeto aberto no aplicativo, por
isso use uma pasta sintética: `dialogs.mjs` abre formulários (sem enviá-los).
