import { describe, expect, it } from 'vitest';

import { connectionsStatusText } from '../../domain/workspace-status';

describe('connectionsStatusText', () => {
  it('conta as conexões e concorda no singular', () => {
    expect(connectionsStatusText(3)).toBe('3 conexões');
    expect(connectionsStatusText(1)).toBe('1 conexão');
  });

  it('sem nenhuma, diz isso em vez de "0 conexões"', () => {
    expect(connectionsStatusText(0)).toBe('Nenhuma conexão ainda');
  });
});
