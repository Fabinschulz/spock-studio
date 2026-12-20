import { describe, expect, it } from 'vitest';

import type { Projected } from '../../../../components/brain/render/brain-camera';
import type { BrainSceneModel } from '../../../../components/brain/render/brain-renderer';
import { depthFade, easeOut, focusOf, nodeAlpha, VIEW } from '../../../../components/brain/render/canvas-view';

const at = (z: number): Projected => ({ off: false, x: 0, y: 0, z, zc: 1, f: 1 });

const model = (overrides: Partial<BrainSceneModel> = {}) =>
  ({ visible: new Set(['a']), selectedId: null, depths: null, ...overrides }) as unknown as BrainSceneModel;

describe('números do desenho', () => {
  it('a entrada começa parada, termina inteira e desacelera no fim', () => {
    expect(easeOut(0)).toBe(0);
    expect(easeOut(1)).toBe(1);
    expect(easeOut(0.5)).toBeGreaterThan(0.5);
  });

  it('o fundo apaga, mas nunca some', () => {
    expect(depthFade(at(-1))).toBe(1);
    expect(depthFade(at(0))).toBeCloseTo(0.95);
    expect(depthFade(at(5))).toBe(0.35);
  });

  it('sem seleção tudo tem foco pleno; com ela, o vizinho direto fica pleno e o resto recua em degraus', () => {
    expect(focusOf(model(), 'a')).toBe(1);

    const depths = new Map([
      ['self', 0],
      ['next', 1],
      ['second', 2],
      ['third', 3]
    ]);
    const selected = model({ depths });
    expect(focusOf(selected, 'self')).toBe(1);
    expect(focusOf(selected, 'next')).toBe(1);
    expect(focusOf(selected, 'second')).toBe(VIEW.focusSecond);
    expect(focusOf(selected, 'third')).toBe(VIEW.focusFar);
    expect(focusOf(selected, 'unreachable')).toBe(VIEW.focusFar);
  });

  it('a opacidade do nó junta profundidade, foco e o que os filtros e o período esmaecem', () => {
    const front = at(-1);

    expect(nodeAlpha(model(), 'a', front)).toBe(1);
    expect(nodeAlpha(model({ faded: new Set(['a']) }), 'a', front)).toBe(VIEW.faded);
    expect(nodeAlpha(model(), 'hidden', front)).toBe(VIEW.dimmed);
    // O fundo e o que está longe do item escolhido apagam, mas não abaixo do piso de contraste.
    expect(nodeAlpha(model(), 'a', at(5))).toBe(VIEW.graphicFloor);
    const far = model({ depths: new Map([['a', 5]]) });
    expect(nodeAlpha(far, 'a', at(5))).toBe(VIEW.graphicFloor);
  });

  it('com contraste alto nada ativo é translúcido, mas o que os filtros escondem continua sombra', () => {
    const far = model({ depths: new Map([['a', 5]]) });

    expect(nodeAlpha(far, 'a', at(5), VIEW.graphicFloorStrong)).toBe(1);
    expect(nodeAlpha(model(), 'hidden', at(0), VIEW.graphicFloorStrong)).toBe(VIEW.dimmed);
  });
});
