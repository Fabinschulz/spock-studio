import { describe, expect, it } from 'vitest';

import type { PlanDocument, PlanScenario } from '@/shared/schema';

import { addScenarioForPage, canOpenPath, setScenarioMeta } from '../../domain/plan-draft';

const scenario = (id: string): PlanScenario => ({ id, title: id, steps: [], writes: [] });
const plan = (...ids: string[]): PlanDocument => ({ contract: 'quality.plan.v1', scenarios: ids.map(scenario) });

describe('campos do cenário no rascunho', () => {
  it('só uma rota literal pode virar cenário de partida', () => {
    expect(canOpenPath('/relatorios')).toBe(true);
    expect(canOpenPath('/')).toBe(true);
    expect(canOpenPath('/pedidos/:id')).toBe(false);
    expect(canOpenPath('/arquivos/*')).toBe(false);
    expect(canOpenPath('/a?b=1')).toBe(false);
    expect(canOpenPath(null)).toBe(false);
  });

  it('o cenário de partida abre a tela, espera o console limpo e leva a origem, com id que não repete', () => {
    const first = addScenarioForPage(plan('home'), '/relatorios/mensal', 'tela /relatorios/mensal, mudou no diff');
    const second = addScenarioForPage(first, '/relatorios/mensal', 'de novo');

    const created = first.scenarios[1]!;
    expect(created).toMatchObject({
      id: 'relatorios-mensal',
      title: 'Abrir /relatorios/mensal',
      origin: 'tela /relatorios/mensal, mudou no diff'
    });
    expect(created.steps.map((step) => step.kind)).toEqual(['open', 'console_clean']);
    expect(created.steps[0]?.path).toBe('/relatorios/mensal');
    expect(second.scenarios.map((item) => item.id)).toEqual(['home', 'relatorios-mensal', 'relatorios-mensal-2']);
    expect(addScenarioForPage(plan(), '/', 'x').scenarios[0]?.id).toBe('inicio');
  });

  it('texto em branco tira o campo, e critérios viram uma lista, um por linha', () => {
    const filled = setScenarioMeta(plan('a'), 'a', {
      objective: 'Provar',
      criticality: 'high',
      acceptance: 'um\n\n dois '
    });
    expect(filled.scenarios[0]).toMatchObject({
      objective: 'Provar',
      criticality: 'high',
      acceptance: ['um', ' dois ']
    });

    const cleared = setScenarioMeta(filled, 'a', { objective: '  ', criticality: '', acceptance: '\n' });
    expect(cleared.scenarios[0]).not.toHaveProperty('objective', expect.anything());
    expect(JSON.stringify(cleared)).toBe(JSON.stringify(plan('a')));
  });

  it('mexer em um campo não toca nos outros nem nos outros cenários', () => {
    const next = setScenarioMeta(setScenarioMeta(plan('a', 'b'), 'a', { risk: 'R' }), 'a', { criticality: 'low' });

    expect(next.scenarios[0]).toMatchObject({ risk: 'R', criticality: 'low' });
    expect(next.scenarios[1]).toEqual(scenario('b'));
  });
});
