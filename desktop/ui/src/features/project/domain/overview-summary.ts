import type { Discovery } from '@/shared/schema';

export const INVENTORY_ROWS: readonly [string, keyof Discovery['inventory'], string][] = [
  ['Agentes', 'agents', 'Assistentes de IA'],
  ['Skills', 'skills', 'Instruções prontas'],
  ['Regras', 'rules', 'Regras do projeto'],
  ['Hooks', 'hooks', 'Checagens automáticas'],
  ['MCP', 'mcpServers', 'Conexões com ferramentas'],
  ['Evals', 'evals', 'Testes automáticos']
];

export function countManaged(discovery: Discovery): number {
  return INVENTORY_ROWS.reduce(
    (total, [, key]) => total + discovery.inventory[key].filter((item) => item.managed).length,
    0
  );
}

export function countCapabilities(discovery: Discovery): number {
  return INVENTORY_ROWS.reduce((sum, [, key]) => sum + discovery.inventory[key].length, 0);
}

export interface MetricText {
  value: string;
  hint: string;
  warn: boolean;
}

/** O estado do git em duas palavras: o número de arquivos mudados diz mais do que "Repositório". */
export function gitMetric(git: Discovery['git']): MetricText {
  if (!git.isRepository) return { value: 'Sem git', hint: 'Pasta sem repositório', warn: false };
  if (!git.hasUncommittedChanges) return { value: 'Limpo', hint: 'Repositório sem mudanças locais', warn: false };
  const changed = git.changedPaths.length;
  return {
    value: changed === 0 ? 'Com mudanças' : changed === 1 ? '1 alteração' : `${changed} alterações`,
    hint: 'Mudanças locais ainda não commitadas',
    warn: true
  };
}

/**
 * As stacks que a leitura reconheceu. É outra coisa que o perfil tecnológico (que lista bibliotecas e ferramentas): o
 * rótulo diz "Stack" e o valor traz o nome quando é uma só, para as duas contagens não parecerem a mesma.
 */
export function stackMetric(stacks: Discovery['stacks']): MetricText {
  const [only] = stacks;
  if (!only) return { value: 'Nenhuma', hint: 'Nada detectado na pasta', warn: false };
  if (stacks.length === 1) return { value: only.name, hint: only.version ?? 'Versão não declarada', warn: false };
  return { value: String(stacks.length), hint: stacks.map((stack) => stack.name).join(', '), warn: false };
}
