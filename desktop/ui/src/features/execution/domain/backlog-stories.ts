/**
 * As histórias do backlog que um pedido nomeia, com as mesmas regras do motor (`BacklogStories`): na ordem em que aparecem,
 * sem repetir, com os intervalos abertos ("US-01 a US-10" são dez); "US-016" e "US-16" são a mesma.
 */

/** Quantas histórias cabem numa parte: o teto que o `spock_delivery_check` aceita em `story`. */
export const MAX_CITED_STORIES = 3;

// Um intervalo maior que isso é engano de digitação, não um pedido.
const MAX_RANGE = 100;

const SINGLE = /(?<![\w-])US-(\d{1,6})\b/gi;
const RANGE = /(?<![\w-])US-(\d{1,6})(?:\s+(?:a|à|até|ate|to)\s+|\s*(?:-|\.\.)\s*)US-(\d{1,6})\b/gi;

function span(from: number, to: number): number[] {
  return to > from && to - from <= MAX_RANGE ? Array.from({ length: to - from + 1 }, (_, offset) => from + offset) : [];
}

/** Todas as histórias pedidas, contando os intervalos, na ordem em que aparecem. */
export function citedStories(text: string): string[] {
  const ranges = Array.from(text.matchAll(RANGE), (match) => ({
    index: match.index,
    numbers: span(Number(match[1]), Number(match[2]))
  }));
  const singles = Array.from(text.matchAll(SINGLE), (match) => ({ index: match.index, numbers: [Number(match[1])] }));
  const ordered = [...ranges, ...singles].sort((first, second) => first.index - second.index);
  return [...new Set(ordered.flatMap((mention) => mention.numbers))].map((number) => `US-${number}`);
}
