// O módulo da janela só existe dentro do Tauri: carregado sob demanda, como os demais serviços do host.
async function current() {
  const { getCurrentWindow } = await import('@tauri-apps/api/window');
  return getCurrentWindow();
}

export const windowApi = {
  minimize: async () => (await current()).minimize(),
  toggleMaximize: async () => (await current()).toggleMaximize(),
  close: async () => (await current()).close(),
  isMaximized: async () => (await current()).isMaximized(),
  /** Devolve a função que cancela a escuta. */
  onResized: async (listener: () => void) => (await current()).onResized(listener)
};
