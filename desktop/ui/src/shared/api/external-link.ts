/**
 * Abre uma página no navegador padrão. No aplicativo o host faz isso, e só para uma lista curta de endereços de
 * confiança; fora dele (navegador de desenvolvimento) cai no `window.open`.
 */
export async function openExternalLink(url: string): Promise<void> {
  try {
    const { invoke } = await import('@tauri-apps/api/core');
    await invoke('open_external_link', { url });
  } catch {
    window.open(url, '_blank', 'noopener,noreferrer');
  }
}
