import type { ReviewFinding } from '@/shared/schema';

export type FindingMode = 'informative' | 'warning' | 'blocking';

/**
 * O que o achado faz com a entrega. Vem do motor; revisões gravadas antes da Q4 não o trazem, e valem pela regra de sempre: só o que
 * o motor provou (confirmado) e é grave bloqueia, e a gravidade informativa só informa.
 */
export function findingMode(finding: Pick<ReviewFinding, 'mode' | 'severity' | 'confidence'>): FindingMode {
  if (finding.mode) return finding.mode;
  if (finding.confidence === 'confirmed' && (finding.severity === 'critical' || finding.severity === 'high'))
    return 'blocking';
  return finding.severity === 'informational' ? 'informative' : 'warning';
}

/** Bloqueia sem ser confirmado e grave: só bloqueia porque o projeto declarou isso em rules:. */
export function blocksByProjectRule(finding: Pick<ReviewFinding, 'mode' | 'severity' | 'confidence'>): boolean {
  if (findingMode(finding) !== 'blocking') return false;
  return !(finding.confidence === 'confirmed' && (finding.severity === 'critical' || finding.severity === 'high'));
}
