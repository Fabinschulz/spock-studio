import profileFixture from '@contracts/fixtures/engineering/profile.json';
import { describe, expect, it } from 'vitest';

import { compatibilitySchema, technologyProfileSchema, type Compatibility } from '@/shared/schema';

import { technologyChips } from '../../domain/technology-chips';

const profile = technologyProfileSchema.parse(profileFixture.profile);
const compatibility = compatibilitySchema.parse(profileFixture.compatibility);
const first = profile.technologies[0]!;
const moduleOf = (status: Compatibility['modules'][number]['status'], statusLabel: string) => ({
  ...compatibility.modules[0]!,
  technologyId: first.id,
  status,
  statusLabel
});

describe('chips de tecnologia', () => {
  it('traz o nome e a primeira versão declarada', () => {
    const [chip] = technologyChips(profile, null);
    expect(chip).toMatchObject({ id: first.id, name: first.name, version: first.versions[0] ?? null, support: null });
  });

  it('sem catálogo para a tecnologia, não há situação de suporte', () => {
    const noMatch = { ...compatibility, modules: [{ ...compatibility.modules[0]!, technologyId: 'outra' }] };
    expect(technologyChips(profile, noMatch)[0]!.support).toBeNull();
  });

  it('mostra a situação do catálogo, com o rótulo do motor e o tom', () => {
    const chips = technologyChips(profile, { ...compatibility, modules: [moduleOf('supported', 'Com suporte')] });
    expect(chips[0]!.support).toEqual({ label: 'Com suporte', tone: 'success' });
  });

  it('em mais de uma pasta, vale a pior situação', () => {
    const chips = technologyChips(profile, {
      ...compatibility,
      modules: [
        moduleOf('current', 'Atual'),
        moduleOf('end-of-life', 'Legado sem suporte'),
        moduleOf('supported', 'Com suporte')
      ]
    });
    expect(chips[0]!.support).toEqual({ label: 'Legado sem suporte', tone: 'danger' });
  });
});
