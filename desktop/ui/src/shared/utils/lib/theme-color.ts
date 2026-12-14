/** Lê um token CSS já resolvido no tema ativo. Gráficos e canvas precisam de cor concreta, não de `var()`. */
export function themeColor(token: string, fallback: string): string {
  if (typeof document === 'undefined') return fallback;
  const value = getComputedStyle(document.documentElement).getPropertyValue(token).trim();
  return value || fallback;
}
