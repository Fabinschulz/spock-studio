import { describe, expect, it } from 'vitest';

import type { AssessmentPlanVersion } from '@/shared/schema';

import { changeSummary, versionOf } from '../../domain/plan-versions';

const scenario = (id: string, title: string) => ({ id, title, hash: `h-${id}` });

const v1: AssessmentPlanVersion = {
  number: 1,
  hash: 'a'.repeat(64),
  approvedAt: '2026-11-10T12:00:00+00:00',
  scenarios: [scenario('home', 'Abrir o painel'), scenario('sobre', 'Abrir a página sobre')],
  changes: null
};
const v2: AssessmentPlanVersion = {
  number: 2,
  hash: 'b'.repeat(64),
  approvedAt: '2026-11-11T12:00:00+00:00',
  scenarios: [scenario('home', 'Abrir o painel inicial'), scenario('pagar', 'Pagar')],
  changes: { added: ['pagar'], removed: ['sobre'], changed: ['home'] }
};
const v3: AssessmentPlanVersion = { ...v1, number: 3, changes: { added: [], removed: [], changed: [] } };

describe('versões do plano', () => {
  it('a primeira versão não tem anterior', () => {
    expect(changeSummary(v1, undefined)).toBe('Primeira versão aprovada.');
  });

  it('diz o que entrou, o que mudou e o que saiu, com o título de cada cenário', () => {
    expect(changeSummary(v2, v1)).toBe(
      'Mudou em relação à versão 1: 1 cenário novo (Pagar); 1 cenário alterado (Abrir o painel inicial); 1 cenário removido (Abrir a página sobre).'
    );
  });

  it('uma aprovação sem nenhuma mudança de cenário diz isso, em vez de ficar muda', () => {
    expect(changeSummary(v3, v2)).toBe('Nenhum cenário mudou em relação à versão 2.');
  });

  it('a versão de uma impressão é a mais nova que a tem: voltar a um plano antigo vale a versão nova', () => {
    expect(versionOf([v1, v2, v3], v1.hash)?.number).toBe(3);
    expect(versionOf([v1, v2], v2.hash)?.number).toBe(2);
    expect(versionOf([v1, v2], 'x')).toBeNull();
    expect(versionOf([v1, v2], null)).toBeNull();
  });
});
