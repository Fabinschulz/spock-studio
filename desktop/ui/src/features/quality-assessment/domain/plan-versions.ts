import type { AssessmentPlanVersion } from '@/shared/schema';

import { plural } from '@/shared/utils';

import { shortHash } from './labels';

/** A versão que vale para esta impressão: a mais nova com ela (voltar a um plano antigo cria uma versão nova). */
export function versionOf(
  versions: readonly AssessmentPlanVersion[],
  hash: string | null
): AssessmentPlanVersion | null {
  if (hash === null) return null;
  return [...versions].reverse().find((version) => version.hash === hash) ?? null;
}

function titleIn(version: AssessmentPlanVersion | undefined, id: string): string {
  return version?.scenarios.find((scenario) => scenario.id === id)?.title ?? id;
}

/** O que mudou em relação à versão anterior, em uma frase; a primeira versão não tem anterior. */
export function changeSummary(version: AssessmentPlanVersion, previous: AssessmentPlanVersion | undefined): string {
  if (!version.changes) return 'Primeira versão aprovada.';
  const { added, removed, changed } = version.changes;
  const parts = [
    added.length > 0
      ? `${plural(added.length, 'cenário novo', 'cenários novos')} (${added.map((id) => titleIn(version, id)).join(', ')})`
      : null,
    changed.length > 0
      ? `${plural(changed.length, 'cenário alterado', 'cenários alterados')} (${changed.map((id) => titleIn(version, id)).join(', ')})`
      : null,
    removed.length > 0
      ? `${plural(removed.length, 'cenário removido', 'cenários removidos')} (${removed.map((id) => titleIn(previous, id)).join(', ')})`
      : null
  ].filter((part) => part !== null);
  const basis = previous ? ` em relação à versão ${previous.number}` : '';
  return parts.length > 0 ? `Mudou${basis}: ${parts.join('; ')}.` : `Nenhum cenário mudou${basis}.`;
}

export const versionLabel = (version: AssessmentPlanVersion): string =>
  `Versão ${version.number} · impressão ${shortHash(version.hash)} · ${plural(version.scenarios.length, 'cenário', 'cenários')}`;
