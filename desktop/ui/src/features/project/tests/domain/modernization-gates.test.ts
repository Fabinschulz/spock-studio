import gatesFixture from '@contracts/fixtures/engineering/modernization-gates.json';
import { describe, expect, it } from 'vitest';

import { modernizationGatesSchema, type ModernizationStep } from '@/shared/schema';

import {
  GATE_STATUS,
  gateTally,
  planHasCapability,
  stepCapabilityName,
  stepCapabilityState
} from '../../domain/modernization-gates';

const { gates } = modernizationGatesSchema.parse(gatesFixture);
const [unlinked, linked] = gates.steps;
const step = (capability: string | null) => ({ id: 'S2', capability }) as ModernizationStep;

describe('portões do plano de modernização', () => {
  it('"Sem dado" não é reprovação nem aprovação: tom neutro e o texto da regra do produto', () => {
    expect(GATE_STATUS.no_data).toEqual({ label: 'Sem dado', tone: 'neutral' });
    expect(GATE_STATUS.failed.tone).toBe('danger');
    expect(GATE_STATUS.passed.tone).toBe('success');
  });

  it('a funcionalidade sai como a área Paridade a escreve, ou pelo id do plano, ou "Sem dado"', () => {
    expect(stepCapabilityName(step('capability:x'), linked)).toBe('/entrar');
    expect(stepCapabilityName(step('capability:x'), undefined)).toBe('capability:x');
    expect(stepCapabilityName(step(null), unlinked)).toBe('Sem dado');
  });

  it('o estado de paridade leva o qualificador de validação só quando a paridade foi lida', () => {
    expect(stepCapabilityState(linked)).toBe('Implementado, validado');
    expect(stepCapabilityState(unlinked)).toBeNull();
    expect(stepCapabilityState(undefined)).toBeNull();
  });

  it('conta os portões que passam e só pede a leitura quando algum passo entrega uma funcionalidade', () => {
    expect(gateTally(linked!)).toBe('4 de 4 portões passam');
    expect(planHasCapability([step(null)])).toBe(false);
    expect(planHasCapability([step(null), step('capability:x')])).toBe(true);
  });
});
