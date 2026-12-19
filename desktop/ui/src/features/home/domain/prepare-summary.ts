import { defaultApprovals } from '@/features/configure-project';
import type { ConfigurationPlan } from '@/shared/schema';

type FileChange = ConfigurationPlan['changes'][number];

export interface PrepareSummary {
  /** O que vai ser gravado: só criar e atualizar, o mesmo ponto de partida que Configurar já deixa marcado. */
  creates: FileChange[];
  updates: FileChange[];
  input: {
    approvedChangeIds: string[];
    approvedCommandIds: string[];
    resolutions: ReturnType<typeof defaultApprovals>['resolutions'];
  };
  /** O que o plano traz e este caminho não aplica: remover, conflito com arquivo da pessoa e comandos. Pedem a revisão de Configurar. */
  held: { conflicts: number; removals: number; commands: number };
}

export function summarizePlan(plan: ConfigurationPlan): PrepareSummary {
  const approvals = defaultApprovals(plan);
  const approved = new Set(approvals.approvedChanges);
  const applied = plan.changes.filter((change) => approved.has(change.id));
  return {
    creates: applied.filter((change) => change.action === 'create'),
    updates: applied.filter((change) => change.action === 'update'),
    // Nenhum comando roda aqui: instalar a estrutura de especificação mexe fora da pasta do projeto e é decisão da pessoa.
    input: { approvedChangeIds: approvals.approvedChanges, approvedCommandIds: [], resolutions: approvals.resolutions },
    held: {
      conflicts: plan.changes.filter((change) => change.action === 'conflict').length,
      removals: plan.changes.filter((change) => change.action === 'remove').length,
      commands: plan.commands.length
    }
  };
}

export const fileCount = (summary: PrepareSummary): number => summary.input.approvedChangeIds.length;

export const hasHeldItems = (summary: PrepareSummary): boolean =>
  summary.held.conflicts + summary.held.removals + summary.held.commands > 0;
