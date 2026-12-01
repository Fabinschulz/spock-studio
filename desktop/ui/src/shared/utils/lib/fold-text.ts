/** Sem acento e sem caixa: quem busca "execucao" ou "Execução" quer a mesma coisa. */
export function foldText(text: string): string {
  return text.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase();
}

/** Todas as palavras da busca precisam aparecer, em qualquer ordem; busca vazia combina com tudo. */
export function matchesText(haystack: string, query: string): boolean {
  const tokens = foldText(query).split(/\s+/).filter(Boolean);
  if (tokens.length === 0) return true;
  const folded = foldText(haystack);
  return tokens.every((token) => folded.includes(token));
}
