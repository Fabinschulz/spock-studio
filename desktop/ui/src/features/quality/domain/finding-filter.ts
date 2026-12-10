import type { ReviewFinding } from '@/shared/schema';

import type { Severity } from './review-metrics';

/** Cada campo nulo deixa tudo passar. A dimensão filtra pelos achados que o juiz citou. */
export interface FindingFilter {
  severity: Severity | null;
  category: string | null;
  dimension: { id: string; name: string; findingIds: readonly string[] } | null;
}

export const NO_FILTER: FindingFilter = { severity: null, category: null, dimension: null };

export const hasFilter = (filter: FindingFilter): boolean =>
  filter.severity !== null || filter.category !== null || filter.dimension !== null;

export function applyFilter(findings: readonly ReviewFinding[], filter: FindingFilter): ReviewFinding[] {
  const inDimension = filter.dimension ? new Set(filter.dimension.findingIds) : null;
  return findings.filter(
    (finding) =>
      (filter.severity === null || finding.severity === filter.severity) &&
      (filter.category === null || finding.category === filter.category) &&
      (inDimension === null || inDimension.has(finding.id))
  );
}
