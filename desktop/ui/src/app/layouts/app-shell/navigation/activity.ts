import { attentionLabel } from '@/features/connections-hub';
import { awaitingRunsLabel } from '@/features/review-center';

import type { AreaId, NavArea, NavItem } from './types';

export interface RunActivityCount {
  running: number;
  awaitingApproval: number;
}

/**
 * O que espera a pessoa vem antes do que só está andando: com aprovação pendente o aviso mostra esse número, em tom de
 * atenção; senão, o de execuções em andamento. O nome acessível do link diz os dois.
 */
export function describeRunActivity(activity: RunActivityCount | null): NavItem['activity'] {
  if (!activity) return undefined;
  const { running, awaitingApproval } = activity;
  if (running === 0 && awaitingApproval === 0) return undefined;

  const label = [
    awaitingApproval > 0 ? `${awaitingApproval} aguardando aprovação` : null,
    running > 0 ? `${running} em andamento` : null
  ]
    .filter(Boolean)
    .join(', ');
  return awaitingApproval > 0
    ? { text: String(awaitingApproval), label, tone: 'warning' }
    : { text: String(running), label, tone: 'info' };
}

/** O mesmo número da leitura global de execuções esperando aprovação: os planos por projeto só se leem na própria tela. */
export function describeReviewCount(count: number): NavItem['activity'] {
  return count > 0 ? { text: String(count), label: awaitingRunsLabel(count), tone: 'warning' } : undefined;
}

/** Conexões que pedem correção: o número fica na área Conexões e no item Visão geral. */
export function describeConnectionAttention(count: number): NavItem['activity'] {
  return count > 0 ? { text: String(count), label: attentionLabel(count), tone: 'warning' } : undefined;
}

/**
 * O aviso de uma área é o do primeiro item dela que tem um. Vale sobre as áreas que o menu mostra: uma área não avisa o
 * que o perfil não acha lá dentro.
 */
export function areaNotices(
  areas: readonly NavArea[],
  badges: Readonly<Record<string, NavItem['activity']>>
): Partial<Record<AreaId, NavItem['activity']>> {
  const notices: Partial<Record<AreaId, NavItem['activity']>> = {};
  for (const area of areas) {
    const notice = area.items.map((item) => badges[item.id]).find(Boolean);
    if (notice) notices[area.id] = notice;
  }
  return notices;
}
