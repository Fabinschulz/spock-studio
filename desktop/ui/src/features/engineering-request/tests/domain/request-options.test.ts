import { describe, expect, it } from 'vitest';

import { APPROVAL_OPTION, IMPACT_OPTION, WRITE_GUARANTEE, dataLeavingComputer } from '../../domain/request-options';

describe('opções do pedido', () => {
  it('cada opção diz a consequência de ligar e de desligar, e as duas são diferentes', () => {
    for (const option of [IMPACT_OPTION, APPROVAL_OPTION]) {
      expect(option.on.length).toBeGreaterThan(0);
      expect(option.off.length).toBeGreaterThan(0);
      expect(option.on).not.toBe(option.off);
    }
  });

  it('a garantia de gravação não depende do estado de nenhuma opção', () => {
    expect(WRITE_GUARANTEE).toBe('Nada é gravado no repositório sem a sua aprovação');
  });

  it('sem o modelo nada sai do computador; com ele, o pedido e os trechos vão ao provedor sem segredos', () => {
    expect(dataLeavingComputer(false)).toMatchObject({ leaves: false, title: 'Nada sai do seu computador' });
    const withModel = dataLeavingComputer(true);
    expect(withModel.leaves).toBe(true);
    expect(withModel.title).toMatch(/pedido e os trechos recuperados vão ao provedor/);
    expect(withModel.detail).toMatch(/segredos são removidos/i);
  });
});
