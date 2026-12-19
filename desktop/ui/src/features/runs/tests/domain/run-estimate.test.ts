import type { RunDuration } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { estimateFor, formatEstimate } from '../../domain/run-estimate';

const running = { projectId: 'p-1', kind: 'apply', state: 'running', interrupted: false };
const ok: RunDuration = {
  projectId: 'p-1',
  kind: 'apply',
  samples: 8,
  status: 'ok',
  p25Ms: 60_000,
  medianMs: 120_000,
  p75Ms: 185_000
};
const few: RunDuration = { projectId: 'p-1', kind: 'validate', samples: 3, status: 'insufficient' };

describe('estimateFor', () => {
  it('execução andando com amostras suficientes recebe a faixa e a quantidade de execuções', () => {
    expect(estimateFor(running, [few, ok])).toEqual({ fromMs: 60_000, medianMs: 120_000, toMs: 185_000, samples: 8 });
  });

  it('validando também anda', () => {
    expect(estimateFor({ ...running, state: 'validating' }, [ok])).not.toBeNull();
  });

  it('com poucas amostras não devolve nada, nem número zerado', () => {
    expect(estimateFor({ ...running, kind: 'validate' }, [few, ok])).toBeNull();
  });

  it('sem o grupo do mesmo projeto e tipo não devolve nada', () => {
    expect(estimateFor({ ...running, projectId: 'p-2' }, [ok])).toBeNull();
    expect(estimateFor({ ...running, kind: 'workflow' }, [ok])).toBeNull();
    expect(estimateFor(running, [])).toBeNull();
  });

  it('só estima o que anda: esperando aprovação, concluída, falha e interrompida ficam sem', () => {
    for (const state of ['awaiting_approval', 'completed', 'failed', 'cancelled', 'requires_intervention']) {
      expect(estimateFor({ ...running, state }, [ok])).toBeNull();
    }
    expect(estimateFor({ ...running, interrupted: true }, [ok])).toBeNull();
  });

  it('status "ok" sem os números não vira estimativa', () => {
    expect(estimateFor(running, [{ projectId: 'p-1', kind: 'apply', samples: 9, status: 'ok' }])).toBeNull();
  });
});

describe('formatEstimate', () => {
  it('escreve a faixa, a mediana e a quantidade, sem previsão de término', () => {
    const text = formatEstimate({ fromMs: 60_000, medianMs: 120_000, toMs: 185_000, samples: 8 });
    expect(text).toBe(
      'Execuções parecidas costumam levar de 1 min 00 s a 3 min 05 s (mediana 2 min 00 s, 8 execuções)'
    );
    expect(text).not.toMatch(/%|termin|prev/i);
  });

  it('com a faixa de um valor só não escreve "de X a X"', () => {
    expect(formatEstimate({ fromMs: 42_000, medianMs: 42_000, toMs: 42_000, samples: 5 })).toBe(
      'Execuções parecidas costumam levar cerca de 42 s (5 execuções)'
    );
  });
});
