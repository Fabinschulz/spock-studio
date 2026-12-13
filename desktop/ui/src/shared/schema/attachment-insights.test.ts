import getFixture from '@contracts/fixtures/golden/integration-attachment-get.json';
import failedFixture from '@contracts/fixtures/golden/integration-attachment-interpret-failed.json';
import textFixture from '@contracts/fixtures/golden/integration-attachment-interpret-text.json';
import visionFixture from '@contracts/fixtures/golden/integration-attachment-interpret-vision.json';
import listFixture from '@contracts/fixtures/golden/integration-attachment-list.json';
import { describe, expect, it } from 'vitest';

import { attachmentGetSchema, attachmentInterpretSchema, attachmentListSchema } from './attachment-insights';

// As fixtures são o que o motor respondeu de verdade (modelo de visão falso), geradas por AttachmentInsightProtocolTests.
describe('contrato da leitura de anexos (fixtures do motor)', () => {
  it('a lista diz quem lê cada anexo e se há modelo com visão', () => {
    const list = attachmentListSchema.parse(listFixture);
    expect(list.vision).toMatchObject({ available: true, provider: 'openai' });
    expect(list.attachments.map((row) => row.reader)).toEqual(['text', 'vision', 'text', null]);
    expect(list.attachments.find((row) => row.reader === 'vision')?.insight?.label).toMatch(/não é fato verificado/);
  });

  it('a leitura de imagem sempre vem rotulada como interpretação de modelo e traz o modelo e a data', () => {
    const { insight } = attachmentGetSchema.parse(getFixture);
    expect(insight).toMatchObject({
      kind: 'vision',
      basis: 'model_interpretation',
      provider: 'openai',
      model: 'gpt-4o-mini'
    });
    expect(insight?.label).toMatch(/não é fato verificado/);
    expect(insight?.vision?.uncertainties.length).toBeGreaterThan(0);
  });

  it('o texto extraído não passa por modelo', () => {
    const result = attachmentInterpretSchema.parse(textFixture);
    expect(result.insight).toMatchObject({
      kind: 'text',
      basis: 'deterministic_extraction',
      provider: null,
      model: null
    });
  });

  it('a falha do provedor vem só como código e motivo, sem leitura', () => {
    const result = attachmentInterpretSchema.parse(failedFixture);
    expect(result).toMatchObject({ status: 'failed', code: 'provider_rate_limited', insight: null });
    expect(attachmentInterpretSchema.parse(visionFixture).status).toBe('ready');
  });

  it('nenhuma fixture carrega a imagem, caminho local ou credencial', () => {
    const text = JSON.stringify([listFixture, getFixture, textFixture, visionFixture, failedFixture]);
    expect(text).not.toMatch(/base64|localPath|mariliz-data|sk-|Bearer /);
  });
});
