import confirmFixture from '@contracts/fixtures/golden/quality-publication-confirm.json';
import listFixture from '@contracts/fixtures/golden/quality-publication-list.json';
import previewFixture from '@contracts/fixtures/golden/quality-publication-preview.json';
import targetsFixture from '@contracts/fixtures/golden/quality-publication-targets.json';
import { describe, expect, it } from 'vitest';

import {
  publicationListResultSchema,
  publicationResultEnvelopeSchema,
  publicationTargetsResultSchema
} from './quality-publication';

// As respostas vêm do motor de verdade (teste de contrato no motor): o desenho da tela não é escrito à mão.
describe('contrato do motor · publicação no Jira (fixtures golden)', () => {
  it('o destino diz o site, o projeto, se escreve e o escopo que a publicação pede', () => {
    const { targets } = publicationTargetsResultSchema.parse(targetsFixture);
    expect(targets[0]).toMatchObject({ provider: 'jira', writable: true, reason: null });
    expect(targets[0]?.requiredScopes).toContain('write:jira-work');
  });

  it('a prévia traz o texto exato de cada item, sem enviar nada', () => {
    const { publication } = publicationResultEnvelopeSchema.parse(previewFixture);
    expect(publication.state).toBe('previewed');
    expect(publication.confirmedAt).toBeNull();
    expect(publication.items.map((item) => item.kind)).toEqual(['comment', 'issue']);
    expect(publication.items.every((item) => item.state === 'pending' && item.result === null)).toBe(true);
    expect(publication.items[1]?.body.some((block) => block.kind === 'list')).toBe(true);
    expect(publication.previewHash).toMatch(/^[0-9a-f]{64}$/);
  });

  it('depois de confirmada, cada item diz a chave e o endereço que o Jira devolveu', () => {
    const { publication } = publicationResultEnvelopeSchema.parse(confirmFixture);
    expect(publication.state).toBe('published');
    expect(publication.items[1]?.result).toMatchObject({
      key: 'APP-101',
      url: expect.stringContaining('/browse/APP-101')
    });
  });

  it('o histórico é a lista de publicações da avaliação', () => {
    expect(publicationListResultSchema.parse(listFixture).publications).toHaveLength(1);
  });

  it('recusa um formato inesperado em vez de aceitar em silêncio', () => {
    expect(publicationResultEnvelopeSchema.safeParse({ publication: { id: 'x' } }).success).toBe(false);
  });
});
