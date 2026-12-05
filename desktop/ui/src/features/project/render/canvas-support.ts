let cached: boolean | undefined;

/**
 * Se a janela desenha em canvas 2D. Todo WebView do Tauri desenha, mas o teste de jsdom e um ambiente sem canvas não: nesses casos
 * o mapa abre na lista. A resposta vale para a sessão.
 */
export function canvasSupported(): boolean {
  if (cached !== undefined) return cached;
  try {
    cached = document.createElement('canvas').getContext('2d') !== null;
  } catch {
    cached = false;
  }
  return cached;
}

/** Só para teste: esquece a resposta guardada. */
export function resetCanvasSupport() {
  cached = undefined;
}
