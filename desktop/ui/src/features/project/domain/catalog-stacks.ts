import type { CatalogEntry } from '@/shared/schema';

/** A escolha na faixa de stacks: tudo, só o que vale para qualquer projeto, ou uma stack. */
export type StackChoice = 'all' | 'general' | (string & {});

export interface StackOption {
  id: string;
  label: string;
}

/** A ordem e o nome de cada stack que o motor conhece; uma stack nova do motor aparece depois, com o id como nome. */
const KNOWN_STACKS: readonly StackOption[] = [
  { id: 'dotnet', label: '.NET' },
  { id: 'react', label: 'React' },
  { id: 'angular', label: 'Angular' },
  { id: 'javascript', label: 'JavaScript e TypeScript' }
];

export const isGeneral = (entry: CatalogEntry): boolean => entry.sheet.stacks.length === 0;

/** As stacks que o catálogo realmente tem, na ordem do produto. */
export function stackOptionsOf(entries: readonly CatalogEntry[]): StackOption[] {
  const present = new Set(entries.flatMap((entry) => entry.sheet.stacks));
  const known = KNOWN_STACKS.filter((stack) => present.has(stack.id));
  const unknown = [...present]
    .filter((id) => !KNOWN_STACKS.some((stack) => stack.id === id))
    .map((id) => ({ id, label: id }));
  return [...known, ...unknown];
}

export function matchesStack(entry: CatalogEntry, choice: StackChoice): boolean {
  if (choice === 'all') return true;
  if (choice === 'general') return isGeneral(entry);
  return entry.sheet.stacks.includes(choice);
}

/**
 * As stacks do catálogo que o projeto tem, a partir do que a descoberta achou. Next.js é React, e quem tem React ou Angular
 * escreve JavaScript e TypeScript; um projeto só de Node também.
 */
export function detectedStackIds(found: readonly string[]): string[] {
  const ids = new Set<string>();
  for (const id of found) {
    if (id === 'nextjs') ids.add('react');
    else ids.add(id);
    if (id === 'react' || id === 'nextjs' || id === 'angular' || id === 'node') ids.add('javascript');
  }
  return [...ids];
}
