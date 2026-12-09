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

/**
 * Abre a página de autorização de um login com a conta do provedor e diz se abriu. No aplicativo não há plano B: se o host recusa
 * ou o navegador do sistema não abre, a pessoa precisa saber, porque o login ficaria esperando por uma página que ela não vê. A
 * página é sempre a do navegador do sistema, nunca uma janela do aplicativo: quem entra com a conta precisa ver o endereço e o
 * cadeado do provedor.
 */
export async function openAuthorizationPage(url: string): Promise<boolean> {
  if (typeof window !== 'undefined' && '__TAURI_INTERNALS__' in window) {
    try {
      const { invoke } = await import('@tauri-apps/api/core');
      await invoke('open_external_link', { url });
      return true;
    } catch {
      return false;
    }
  }
  window.open(url, '_blank', 'noopener,noreferrer');
  return true;
}
