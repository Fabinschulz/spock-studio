import { describe, expect, it } from 'vitest';

import { inspectorShown, modeAfterSelect } from '../../../domain/brain/brain-inspector';

describe('painel do item', () => {
  it('acoplado, abre sozinho; flutuando sobre o mapa estreito, nasce recolhido', () => {
    expect(inspectorShown('auto', false)).toBe(true);
    expect(inspectorShown('auto', true)).toBe(false);
  });

  it('a escolha da pessoa vale nos dois layouts', () => {
    expect(inspectorShown('open', true)).toBe(true);
    expect(inspectorShown('closed', false)).toBe(false);
  });

  it('escolher depois de recolher volta a decidir sozinho, e com o painel aberto ele fica aberto', () => {
    expect(modeAfterSelect('closed', 'a')).toBe('auto');
    expect(modeAfterSelect('open', 'a')).toBe('open');
    expect(modeAfterSelect('auto', 'a')).toBe('auto');
  });

  it('soltar o item devolve a decisão ao layout', () => {
    expect(modeAfterSelect('open', null)).toBe('auto');
    expect(modeAfterSelect('closed', null)).toBe('auto');
  });
});
