import { plural, type RememberedRequest } from '@/shared/utils';

import type { Facts, RequestCheck, RunResult } from './run-guide-types';

export function changesOf(result: RunResult): string {
  if (!result) return 'Nada até agora. Enquanto analisa, o Spock só lê o projeto.';
  const actions = result.actions ?? [];
  const executed = actions.filter((action) => action.status === 'executed').length;
  if (executed > 0) return `${plural(executed, 'ação executada', 'ações executadas')}; veja Ações abaixo.`;
  if (actions.length > 0) return 'Nada foi gravado: as ações propostas não foram executadas.';
  return 'Nada foi alterado no seu projeto.';
}

export function checksOf(facts: Facts, result: RunResult, request: RememberedRequest | null): RequestCheck[] {
  const checks: RequestCheck[] = [];
  const settled = facts.terminal;

  if (request) {
    if (request.useModel) {
      if (facts.modelSeen) checks.push({ id: 'model', state: 'ok', text: 'Usou o modelo, como você pediu.' });
      else if (settled)
        checks.push({
          id: 'model',
          state: 'warning',
          text: 'Você pediu o modelo, mas esta execução não registrou chamadas a ele. O plano e o impacto vieram das regras do Spock.'
        });
    } else {
      checks.push({
        id: 'model',
        state: 'info',
        text: 'Sem modelo, como você escolheu: o plano e o impacto vêm das regras do Spock. Para uma análise com modelo, marque “Usar modelo” ao iniciar o pedido.'
      });
    }
    if (request.impact && settled) {
      checks.push(
        result?.impact
          ? { id: 'impact', state: 'ok', text: 'O impacto técnico foi avaliado, como você pediu.' }
          : { id: 'impact', state: 'warning', text: 'Você pediu o impacto técnico, mas ele não foi gerado.' }
      );
    }
    if (request.requiresApproval) {
      if (facts.approvalSeen)
        checks.push({ id: 'approval', state: 'ok', text: 'Pausou para a sua aprovação, como você pediu.' });
      else if (settled)
        checks.push({
          id: 'approval',
          state: 'warning',
          text: 'Você pediu aprovação, mas a execução terminou sem pausar.'
        });
    }
  } else if (settled && !facts.modelSeen) {
    checks.push({
      id: 'model',
      state: 'info',
      text: 'Esta execução rodou sem modelo: o plano e o impacto vieram das regras do Spock.'
    });
  }
  return checks;
}
