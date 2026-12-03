import { en } from './messages/en';
import { ptBR } from './messages/pt-BR';
import type { MessageTree, UiLocale } from './types';

export const catalogs: Record<UiLocale, MessageTree> = {
  'pt-BR': ptBR,
  en
};

export function lookup(tree: MessageTree, path: string): string | undefined {
  const parts = path.split('.');
  let node: string | MessageTree | undefined = tree;
  for (const part of parts) {
    if (!node || typeof node === 'string') return undefined;
    node = node[part];
  }
  return typeof node === 'string' ? node : undefined;
}

export function format(template: string, vars?: Record<string, string | number>): string {
  if (!vars) return template;
  return template.replace(/\{(\w+)\}/g, (_, key: string) => String(vars[key] ?? `{${key}}`));
}
