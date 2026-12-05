// Sessão do usuário no navegador: o token fica em memória (nunca em localStorage) e some ao fechar a aba.
let current: string | null = null;

export const session = {
  token: () => current ?? "",
  start: (token: string) => {
    current = token;
  },
  expire: () => {
    current = null;
    window.location.assign("/login");
  },
};
