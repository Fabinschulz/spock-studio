import { describe, expect, it } from 'vitest';

import { permissionRuleCreatedLabel } from '../../domain/permission-labels';

describe('permissionRuleCreatedLabel', () => {
  it('com a data, abre a linha com "Criada" e nunca com um separador', () => {
    const label = permissionRuleCreatedLabel('2026-12-11T06:00:00+00:00');
    expect(label).toMatch(/^Criada /);
    expect(label).not.toMatch(/^\s*[·•]/);
  });

  it('sem a data, não há linha', () => {
    expect(permissionRuleCreatedLabel('')).toBeNull();
    expect(permissionRuleCreatedLabel('   ')).toBeNull();
    expect(permissionRuleCreatedLabel(null)).toBeNull();
    expect(permissionRuleCreatedLabel(undefined)).toBeNull();
  });

  it('um valor que não é data aparece como veio', () => {
    expect(permissionRuleCreatedLabel('ontem à noite')).toBe('Criada ontem à noite');
  });
});
