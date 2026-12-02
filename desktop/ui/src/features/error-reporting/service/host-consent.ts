import { isTauriRuntime } from '@/shared/api';

/**
 * Diz ao host a escolha da pessoa. O host guarda o último valor para valer já na abertura seguinte, antes de a interface
 * carregar, e o repassa ao motor quando ele sobe. A interface é a fonte da escolha: falhar aqui nunca a muda nem quebra
 * a tela, só deixa o host com o último valor que ele guardou.
 */
export async function sendConsentToHost(enabled: boolean): Promise<void> {
  if (!isTauriRuntime()) return;
  try {
    const { invoke } = await import('@tauri-apps/api/core');
    await invoke('set_error_reporting', { enabled });
  } catch {
    // Sem host, ou o host recusou: a escolha continua sendo a que a pessoa fez.
  }
}
