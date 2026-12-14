import type { RunList } from '@/shared/schema';

type Summary = RunList['summary'];

/** Linha curta ao lado do título: só contagens que o motor devolveu nesta página. */
export function formatListSummaryMeta(summary: Summary): string {
  const head = summary.total === 1 ? '1 execução' : `${summary.total} execuções`;
  const parts = [head];
  if (summary.running > 0) {
    parts.push(summary.running === 1 ? '1 em andamento' : `${summary.running} em andamento`);
  }
  if (summary.failed > 0) {
    parts.push(summary.failed === 1 ? '1 com erro' : `${summary.failed} com erro`);
  }
  if (summary.awaitingApproval > 0) {
    parts.push(
      summary.awaitingApproval === 1
        ? '1 aguardando aprovação'
        : `${summary.awaitingApproval} aguardando aprovação`
    );
  }
  return parts.join(' · ');
}