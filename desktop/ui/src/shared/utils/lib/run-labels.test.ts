import { describe, expect, it } from 'vitest';

import { actionStatusLabel, approvalOriginLabel, evalStatusLabel, runEffectLabel, runKindLabel } from './run-labels';

describe('rótulos das execuções', () => {
  it('tipo desconhecido aparece como veio', () => {
    expect(runKindLabel('apply')).toBe('Configuração aplicada');
    expect(runKindLabel('novo-tipo')).toBe('novo-tipo');
    expect(runKindLabel('workflow')).toBe('Pedido de engenharia');
    expect(runKindLabel('assistant')).toBe('Pergunta ao assistente');
    expect(runKindLabel('investigation')).toBe('Investigação de gestão');
    expect(runKindLabel('routine')).toBe('Rotina');
  });

  it('a verificação aparece em português, venha o status do motor com que caixa vier', () => {
    expect(evalStatusLabel('Passed')).toBe('aprovada');
    expect(evalStatusLabel('NotRun')).toBe('não executada');
    expect(evalStatusLabel('failed')).toBe('reprovada');
    expect(evalStatusLabel('Novo')).toBe('Novo');
  });

  it('a ação proposta por agente aparece em português', () => {
    expect(actionStatusLabel('executed')).toBe('executada');
    expect(actionStatusLabel('desconhecido')).toBe('desconhecido');
  });

  it('diz quem aprovou a ação e, quando foi uma regra, qual', () => {
    expect(approvalOriginLabel('person', null)).toBe('aprovada por você');
    expect(approvalOriginLabel('rule', 'rul-0123456789ab')).toBe(
      'aprovada pela regra "sempre permitir" rul-0123456789ab'
    );
    expect(approvalOriginLabel('rule', null)).toBe('aprovada por uma regra "sempre permitir"');
    expect(approvalOriginLabel(null, null)).toBeNull();
    expect(approvalOriginLabel('outro', null)).toBeNull();
  });

  it('só diz o que a execução deixou no projeto quando é verdade', () => {
    expect(runEffectLabel({ kind: 'apply', changesApplied: true, reverted: false })).toBe('alterações aplicadas');
    expect(runEffectLabel({ kind: 'apply', changesApplied: true, reverted: true })).toBe('revertida depois');
    expect(runEffectLabel({ kind: 'validate', changesApplied: false, reverted: false })).toBe('');
  });
});
