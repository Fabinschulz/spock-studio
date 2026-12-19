import { describe, expect, it } from 'vitest';

import { modelName, modelProvider, providerName, purposesLabel, UNRECORDED_MODEL } from '../../domain/usage-labels';

describe('rótulos do uso de modelos', () => {
  it('dá nome aos provedores conhecidos e deixa o identificador de um desconhecido', () => {
    expect(providerName('openai')).toBe('OpenAI');
    expect(providerName('anthropic')).toBe('Anthropic');
    expect(providerName('google')).toBe('Google');
    expect(providerName('novo-provedor')).toBe('novo-provedor');
  });

  it('o uso sem modelo gravado é "Modelo não registrado", sem provedor', () => {
    expect(modelName({ model: null })).toBe(UNRECORDED_MODEL);
    expect(modelName({ model: 'gpt-4o-mini' })).toBe('gpt-4o-mini');
    expect(modelProvider({ provider: null })).toBeNull();
    expect(modelProvider({ provider: 'openai' })).toBe('OpenAI');
  });

  it('traduz as finalidades, mantém uma nova pelo identificador e diz quando não há nenhuma', () => {
    expect(purposesLabel(['assistant', 'workflow'])).toBe('Assistente gerencial, Fluxos de engenharia');
    expect(purposesLabel(['judge'])).toBe('Juiz');
    expect(purposesLabel(['futura'])).toBe('futura');
    expect(purposesLabel([])).toBe('Não registrada');
  });
});
