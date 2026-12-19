import { describe, expect, it } from 'vitest';

import { toggleConfirmed } from '../../domain/approval';

describe('Qualidade · confirmação dos cenários que escrevem', () => {
  it('marcar acrescenta o cenário e desmarcar o tira, sem mexer nos outros', () => {
    expect(toggleConfirmed(['a'], 'b', true)).toEqual(['a', 'b']);
    expect(toggleConfirmed(['a', 'b'], 'a', false)).toEqual(['b']);
  });

  it('não altera a lista recebida', () => {
    const confirmed = ['a'];
    toggleConfirmed(confirmed, 'b', true);
    toggleConfirmed(confirmed, 'a', false);
    expect(confirmed).toEqual(['a']);
  });
});
