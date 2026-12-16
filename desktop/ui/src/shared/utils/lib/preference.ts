// O armazenamento do navegador pode faltar ou recusar (janela privada, dados bloqueados): as preferências de tela são
// só conforto e, sem ele, duram até fechar o aplicativo.

export function readPreference(key: string): string | null {
  try {
    return window.localStorage.getItem(key);
  } catch {
    return null;
  }
}

/** Diz se o valor foi guardado; quem precisa avisar a pessoa de que a escolha não vai durar olha o retorno. */
export function savePreference(key: string, value: string): boolean {
  try {
    window.localStorage.setItem(key, value);
    return true;
  } catch {
    // Sem armazenamento a preferência fica só na memória.
    return false;
  }
}

export function removePreference(key: string): void {
  try {
    window.localStorage.removeItem(key);
  } catch {
    // Sem armazenamento não há o que apagar.
  }
}

export function writePreference(key: string, value: string): void {
  savePreference(key, value);
}
