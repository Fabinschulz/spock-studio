import type { ConfigurationPlan, Discovery, HarnessStatus } from '@/shared/schema';

import type { JourneyState, JourneyStepId } from '../types/journey';
import { stepProgress } from './run-progress';

export interface ConfigureGlanceCounts {
  step: JourneyStepId;
  environments: number;
  inventory: number | null;
  gitChanges: number | null;
  warnings: number | null;
  planFiles: number | null;
  planCommands: number | null;
  approvals: number | null;
  runDone: number | null;
  runTotal: number | null;
  validationPassed: number | null;
  validationTotal: number | null;
  components: number | null;
  modified: number | null;
}

const inventoryTotal = (inventory: Discovery['inventory']) =>
  Object.values(inventory).reduce((sum, items) => sum + items.length, 0);

/** Contagens reais da etapa atual; null = Sem dado (ainda nao leu ou nao se aplica). */
export function glanceFromJourney(
  state: JourneyState,
  approvalCount: number,
  configured: HarnessStatus | null
): ConfigureGlanceCounts {
  const discovery = state.discovery.status === 'ready' ? state.discovery.data : null;
  const plan = state.plan.status === 'ready' ? state.plan.data : null;
  const validationReport =
    state.results.validate?.validation ?? state.results.apply?.validation ?? state.results.revert?.validation ?? null;

  const base: ConfigureGlanceCounts = {
    step: state.step,
    environments: state.aiEnvironments.length,
    inventory: discovery ? inventoryTotal(discovery.inventory) : null,
    gitChanges: discovery?.git.isRepository ? discovery.git.changedPaths.length : discovery ? 0 : null,
    warnings: discovery ? discovery.warnings.length : null,
    planFiles: plan ? plan.changes.filter((change) => change.action !== 'preserve').length : null,
    planCommands: plan ? plan.commands.length : null,
    approvals: ['review', 'run', 'result'].includes(state.step) ? approvalCount : null,
    runDone: null,
    runTotal: null,
    validationPassed: null,
    validationTotal: null,
    components: configured ? configured.components.length : null,
    modified: configured ? configured.modified : null
  };

  if (state.run) {
    const progress = stepProgress(state.run);
    base.runDone = progress.done;
    base.runTotal = progress.total;
  }

  if (validationReport) {
    base.validationTotal = validationReport.results.length;
    base.validationPassed = validationReport.results.filter((item) => item.status === 'passed').length;
  }

  return base;
}

export function configureGlanceSummary(counts: ConfigureGlanceCounts): string {
  switch (counts.step) {
    case 'project':
      if (counts.components !== null) {
        return `${counts.components} componentes no harness; ${counts.modified ?? 0} modificados a mao.`;
      }
      if (counts.inventory === null) return 'Ainda sem analise do projeto.';
      return `${counts.inventory} itens no inventario; ${counts.warnings ?? 0} avisos; ${counts.gitChanges ?? 0} alteracoes git.`;
    case 'model':
      return `${counts.environments} ambiente(s) escolhido(s); plano ${counts.planFiles === null ? 'ainda nao gerado' : 'pronto'}.`;
    case 'review':
      return counts.planFiles === null
        ? 'Plano ainda nao gerado.'
        : `${counts.planFiles} arquivos e ${counts.planCommands ?? 0} comandos no plano; ${counts.approvals ?? 0} aprovados.`;
    case 'run':
      return counts.runTotal === null
        ? 'Aplicacao ainda nao iniciada.'
        : `${counts.runDone}/${counts.runTotal} passos da aplicacao.`;
    case 'result':
      return counts.validationTotal === null
        ? 'Sem validacao nesta visita.'
        : `${counts.validationPassed} de ${counts.validationTotal} validacoes passaram.`;
  }
}

/** Helpers exportados para testes unitarios de contagem de plano. */
export function planFileCount(plan: ConfigurationPlan): number {
  return plan.changes.filter((change) => change.action !== 'preserve').length;
}
