import { describe, expect, it } from 'vitest';

import {
  breakdownKinds,
  cellSample,
  hasAnyRun,
  qualityLabel,
  sizeLabel,
  stateText,
  verdictText,
  type BreakdownCell
} from '../../domain/delivery-breakdown';

const cell = (
  parts: Partial<Omit<BreakdownCell, 'verdicts'>> & { verdicts?: BreakdownCell['verdicts'] } = {}
): BreakdownCell => ({
  runs: 0,
  completed: 0,
  completedWithLimitations: 0,
  failed: 0,
  open: 0,
  verdicts: [],
  ...parts
});

describe('cellSample', () => {
  it('conta como terminadas só concluídas, com ressalvas e com falha, e diz quantas faltam', () => {
    expect(cellSample(cell({ runs: 5, completed: 1, completedWithLimitations: 1, failed: 1, open: 2 }), 5)).toEqual({
      closed: 3,
      missing: 2,
      enough: false
    });
  });

  it('com o mínimo não falta nada', () => {
    expect(cellSample(cell({ runs: 5, completedWithLimitations: 5 }), 5)).toEqual({
      closed: 5,
      missing: 0,
      enough: true
    });
  });
});

describe('verdictText', () => {
  it('escreve as contagens com o nome da régua da fonte, sem proporção', () => {
    const text = verdictText(
      'judge',
      cell({
        verdicts: [
          { status: 'passed', count: 2 },
          { status: 'below_minimum', count: 1 },
          { status: 'none', count: 1 }
        ]
      })
    );
    expect(text).toBe('Atingiu o mínimo: 2; Abaixo do mínimo: 1; Sem veredito: 1');
    expect(text).not.toContain('%');
  });

  it('a revisão de código usa a régua dela, e um status novo do motor aparece como veio', () => {
    expect(
      verdictText(
        'code_review',
        cell({
          verdicts: [
            { status: 'rejected', count: 1 },
            { status: 'novo_status', count: 2 }
          ]
        })
      )
    ).toBe('Reprovada: 1; novo_status: 2');
  });

  it('tipo sem veredito não inventa um, e célula sem veredito é sem dado', () => {
    expect(verdictText(null, cell({ runs: 2, completed: 2 }))).toBe('Não se aplica');
    expect(verdictText('judge', cell())).toBe('Sem dado');
  });
});

describe('stateText', () => {
  it('escreve só o que existe e, sem execução, diz sem dado', () => {
    expect(stateText(cell({ completedWithLimitations: 2, failed: 1, open: 1 }))).toBe(
      '2 com ressalvas, 1 com falha, 1 em aberto'
    );
    expect(stateText(cell({ completed: 1 }))).toBe('1 concluída');
    expect(stateText(cell())).toBe('Sem dado');
  });
});

describe('rótulos dos eixos', () => {
  it('a faixa de tamanho diz o corte do motor e nunca fala em dificuldade', () => {
    expect(sizeLabel('few', 4)).toBe('Poucos arquivos (1 a 3)');
    expect(sizeLabel('many', 4)).toBe('Muitos arquivos (4 ou mais)');
    expect(sizeLabel('few', 2)).toBe('Poucos arquivos (1)');
    expect(sizeLabel('unknown', 4)).toBe('Sem dado');
    expect(sizeLabel('few', 4)).not.toMatch(/difícil|fácil|dificuldade/i);
  });

  it('a qualidade tem dois grupos e o resto é sem dado; um valor novo aparece como veio', () => {
    expect(qualityLabel('complete')).toBe('Entrega completa e atual');
    expect(qualityLabel('degraded')).toBe('Entrega com omissão ou fonte velha');
    expect(qualityLabel('unknown')).toBe('Sem dado');
    expect(qualityLabel('nova')).toBe('nova');
  });
});

describe('breakdownKinds', () => {
  const effect = {
    projectId: 'p-000000000001',
    since: null,
    minimumClosedRuns: 5,
    kinds: [],
    withContext: { runs: 0, completed: 0, completedWithLimitations: 0, failed: 0, open: 0 },
    withoutContext: { runs: 0, completed: 0, completedWithLimitations: 0, failed: 0, open: 0 },
    runs: []
  };

  it('motor anterior ao detalhamento: nenhum tipo', () => {
    expect(breakdownKinds(effect)).toEqual([]);
    expect(hasAnyRun([])).toBe(false);
  });

  it('traz a fonte de veredito de cada tipo e sabe se há alguma execução', () => {
    const empty = { quality: 'complete', cell: cell() };
    const kinds = breakdownKinds({
      ...effect,
      breakdown: {
        deliveriesRead: 1,
        retentionLimit: 300,
        impactManyFilesFrom: 4,
        kinds: [
          {
            kind: 'workflow',
            verdictSource: 'judge',
            byQuality: [{ quality: 'complete', cell: cell({ runs: 1, completed: 1 }) }],
            bySize: [],
            byQualityAndSize: []
          },
          { kind: 'investigation', verdictSource: null, byQuality: [empty], bySize: [], byQualityAndSize: [] }
        ]
      }
    });

    expect(kinds.map((entry) => [entry.kind, entry.source])).toEqual([
      ['workflow', 'judge'],
      ['investigation', null]
    ]);
    expect(hasAnyRun(kinds)).toBe(true);
    expect(hasAnyRun(kinds.slice(1))).toBe(false);
  });
});
