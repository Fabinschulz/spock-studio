import type { LiveFrame } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { MAX_HELD_FRAMES, appendFrames } from '../../domain/frame-history';

function frame(seq: number): LiveFrame {
  return {
    seq,
    scenarioId: 'home',
    scenarioIndex: 0,
    stepIndex: seq,
    stepKind: 'open',
    at: '2026-11-10T12:00:00+00:00',
    url: null,
    mime: 'image/jpeg',
    data: 'AAAA'
  };
}

describe('appendFrames', () => {
  it('põe os quadros novos no fim, em ordem de seq', () => {
    expect(appendFrames([frame(1)], [frame(3), frame(2)]).map((item) => item.seq)).toEqual([1, 2, 3]);
  });

  it('não repete um quadro que já está', () => {
    expect(appendFrames([frame(1), frame(2)], [frame(2), frame(3)]).map((item) => item.seq)).toEqual([1, 2, 3]);
  });

  it('solta os mais antigos acima do teto', () => {
    const many = Array.from({ length: MAX_HELD_FRAMES + 5 }, (_, index) => frame(index + 1));
    const kept = appendFrames([], many);
    expect(kept).toHaveLength(MAX_HELD_FRAMES);
    expect(kept[0]?.seq).toBe(6);
    expect(kept.at(-1)?.seq).toBe(MAX_HELD_FRAMES + 5);
  });
});
