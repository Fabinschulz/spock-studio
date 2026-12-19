import { describe, expect, it } from 'vitest';

import type { LocalModel, LocalModelsStatus } from '@/shared/schema';

import {
  describeFit,
  formatBytes,
  isDownloading,
  pullPercent,
  pullText,
  visibleModels
} from '../../domain/local-model-labels';

function model(changes: Partial<LocalModel> = {}): LocalModel {
  return {
    ref: 'qwen2.5-coder:7b',
    name: 'Qwen 2.5 Coder 7B',
    category: 'coding',
    description: 'Código',
    sizeBytes: 4_700_000_000,
    ramGb: 8,
    fit: 'fits',
    recommended: false,
    state: 'available',
    pull: null,
    error: null,
    ...changes
  };
}

function status(models: LocalModel[]): LocalModelsStatus {
  return {
    totalMemoryBytes: 16_000_000_000,
    freeDiskBytes: 100_000_000_000,
    engine: { id: 'ollama', name: 'Ollama', available: true, downloadUrl: 'https://ollama.com/download' },
    models,
    active: null
  };
}

describe('formatBytes', () => {
  it('conta em GB com uma casa e em MB abaixo de 1 GB', () => {
    expect(formatBytes(4_700_000_000)).toBe('4,7 GB');
    expect(formatBytes(986_000_000)).toBe('986 MB');
  });

  it('nunca diz 0 MB para um arquivo que existe', () => {
    expect(formatBytes(10)).toBe('1 MB');
  });
});

describe('describeFit', () => {
  it('diz o quanto o modelo cabe e fica sem selo quando a máquina não foi lida', () => {
    expect(describeFit('fits')?.tone).toBe('success');
    expect(describeFit('tight')?.tone).toBe('warning');
    expect(describeFit('too-large')?.tone).toBe('danger');
    expect(describeFit('unknown')).toBeNull();
  });
});

describe('visibleModels', () => {
  it('mostra só os modelos da aba escolhida', () => {
    const all = status([model(), model({ ref: 'llama3.2:3b', category: 'general' })]);
    expect(visibleModels(all, 'coding').map((entry) => entry.ref)).toEqual(['qwen2.5-coder:7b']);
    expect(visibleModels(all, 'general').map((entry) => entry.ref)).toEqual(['llama3.2:3b']);
  });
});

describe('isDownloading', () => {
  it('é verdade só enquanto algum modelo baixa', () => {
    expect(isDownloading(null)).toBe(false);
    expect(isDownloading(status([model()]))).toBe(false);
    expect(
      isDownloading(status([model({ state: 'downloading', pull: { completed: 1, total: 2, status: 'pulling' } })]))
    ).toBe(true);
  });
});

describe('andamento do download', () => {
  it('calcula a porcentagem inteira, sem passar de 100', () => {
    expect(pullPercent({ completed: 1_175_000_000, total: 4_700_000_000, status: 'pulling' })).toBe(25);
    expect(pullPercent({ completed: 5, total: 4, status: 'pulling' })).toBe(100);
  });

  it('sem o tamanho total ainda, não inventa porcentagem', () => {
    const pull = { completed: 0, total: 0, status: 'pulling manifest' };
    expect(pullPercent(pull)).toBeNull();
    expect(pullText(pull)).toBe('Preparando o download…');
  });

  it('o texto traz o baixado, o total e a porcentagem', () => {
    expect(pullText({ completed: 2_350_000_000, total: 4_700_000_000, status: 'pulling' })).toBe(
      '2,4 GB de 4,7 GB · 50%'
    );
  });
});
