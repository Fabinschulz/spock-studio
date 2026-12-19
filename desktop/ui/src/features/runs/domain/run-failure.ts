import { paths } from '@/shared/routing';
import type { RunDetail, RunItem } from '@/shared/schema';
import { matchesText, runKindLabel } from '@/shared/utils';

import { displayState } from './run-labels';
import { deliverySummary } from './run-summary';

export interface RetryTarget {
  label: string;
  to: string;
}

/**
 * A tela onde esse tipo de execução se começa. O diário nunca guarda o texto do pedido, então "tentar de novo" leva à
 * tela, e quem decide executar é a pessoa: nada aqui dispara nada.
 */
const RETRY: Record<string, RetryTarget> = {
  workflow: { label: 'Pedidos', to: paths.engineeringRequest },
  assistant: { label: 'Assistente', to: paths.assistant },
  investigation: { label: 'Assistente', to: paths.assistant },
  apply: { label: 'Configurar', to: paths.configure },
  validate: { label: 'Configurar', to: paths.configure },
  revert: { label: 'Configurar', to: paths.configure },
  security: { label: 'Segurança', to: paths.security },
  idea: { label: 'Da ideia ao projeto', to: paths.idea },
  infrastructure: { label: 'Infraestrutura', to: paths.infrastructure },
  agent: { label: 'Agentes de IA', to: paths.agents }
};

/** Só uma execução que parou no meio (falhou ou foi interrompida) tem o que tentar de novo. */
export function retryTarget(run: Pick<RunItem, 'kind' | 'state' | 'interrupted'>): RetryTarget | null {
  if (!run.interrupted && run.state !== 'failed') return null;
  return RETRY[run.kind] ?? null;
}

/** O primeiro passo que falhou: é onde a investigação começa. */
export function failedStep(detail: Pick<RunDetail, 'steps'>): RunDetail['steps'][number] | null {
  return detail.steps.find((step) => step.status === 'failed') ?? null;
}

/** Vale para o relatório e para quem sabe que a execução não terminou bem. */
export function isTroubled(run: Pick<RunItem, 'state' | 'interrupted' | 'error'>): boolean {
  return run.interrupted || run.error !== null || run.state === 'failed' || run.state === 'requires_intervention';
}

/** Os campos que a busca olha: o que a pessoa vê na linha, mais o motivo, que é o que ela procura numa falha. */
export function matchesRun(run: RunItem, query: string): boolean {
  return matchesText(
    [
      runKindLabel(run.kind),
      run.projectName,
      run.routineName ?? '',
      displayState(run),
      run.error ?? '',
      run.runId
    ].join(' '),
    query
  );
}

/**
 * O texto para o suporte. Traz o que a tela já mostra: tipo, estado, datas, o motivo, os passos e as contagens do diário.
 * Não traz nome nem caminho do projeto, texto de pedido ou credencial, nenhum dos quais o diário guarda.
 */
export function formatRunReport(run: RunItem, detail: RunDetail | null): string {
  const lines = [
    `Execução: ${runKindLabel(run.kind)}`,
    `Estado: ${displayState(run)}`,
    `Identificador: ${run.runId}`,
    `Início: ${run.startedAt}`,
    `Fim: ${run.finishedAt ?? 'não terminou'}`
  ];
  if (run.error) lines.push('', `Motivo: ${run.error}`);

  if (detail) {
    const step = failedStep(detail);
    if (step) lines.push(`Passo que falhou: ${step.title}${step.detail ? ` (${step.detail})` : ''}`);
    if (detail.steps.length > 0)
      lines.push('', 'Passos:', ...detail.steps.map((entry) => `- ${entry.title}: ${entry.status}`));
    const summary = deliverySummary(detail);
    lines.push(
      '',
      `Feito: ${summary.done.join(' ')}`,
      `Validado: ${summary.validated}`,
      `Ficou de fora: ${summary.leftOut.length > 0 ? summary.leftOut.join(' ') : 'nada'}`,
      `Eventos registrados: ${detail.eventCount}`
    );
  }
  return lines.join('\n');
}
