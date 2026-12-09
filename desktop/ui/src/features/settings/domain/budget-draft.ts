import type { ModelBudget } from '@/shared/schema';

/** De quanto em quanto os botões de + e − mexem no teto: o suficiente para sair do lugar sem digitar. */
export const BUDGET_STEP = 1000;

export const formatTokens = (value: number) => value.toLocaleString('pt-BR');

/** O que foi digitado vira número só se for um inteiro; qualquer outra coisa é "ainda não é um teto". */
export function readTokens(text: string): number | null {
  const trimmed = text.trim();
  return /^\d+$/.test(trimmed) ? Number(trimmed) : null;
}

export const isWithinRange = (tokens: number | null, budget: ModelBudget): tokens is number =>
  tokens !== null && tokens >= budget.minTokens && tokens <= budget.maxTokens;

/** A faixa que o motor aceita, dita por extenso: é o que a mensagem de erro e a dica mostram. */
export function describeRange(budget: ModelBudget): string {
  return `De ${formatTokens(budget.minTokens)} a ${formatTokens(budget.maxTokens)} tokens. Padrão: ${formatTokens(budget.defaultTokens)}.`;
}

/** Um passo para cima ou para baixo a partir do valor digitado (ou do salvo, se o campo não é um número), dentro da faixa. */
export function stepTokens(text: string, budget: ModelBudget, direction: 1 | -1): number {
  const from = readTokens(text) ?? budget.tokens;
  return Math.min(budget.maxTokens, Math.max(budget.minTokens, from + direction * BUDGET_STEP));
}

/** Onde o valor cai entre o mínimo e o máximo, de 0 a 1, para a régua. */
export function positionInRange(tokens: number, budget: ModelBudget): number {
  const span = budget.maxTokens - budget.minTokens;
  return span > 0 ? (tokens - budget.minTokens) / span : 0;
}
