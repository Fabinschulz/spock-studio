import { describe, expect, it } from 'vitest';

import { catalogs, format, lookup } from './catalog';

describe('catálogo i18n', () => {
  it('traduz chaves conhecidas e cai no pt-BR', () => {
    expect(lookup(catalogs.en, 'routines.title')).toBe('Routines');
    expect(lookup(catalogs['pt-BR'], 'routines.title')).toBe('Rotinas');
    expect(lookup(catalogs.en, 'about.title')).toBe('About');
    expect(lookup(catalogs['pt-BR'], 'diagnostics.title')).toBe('Diagnóstico');
    expect(lookup(catalogs.en, 'errorReporting.title')).toBe('Error reporting');
    expect(format('Hello {name}', { name: 'Spock' })).toBe('Hello Spock');
  });
});
