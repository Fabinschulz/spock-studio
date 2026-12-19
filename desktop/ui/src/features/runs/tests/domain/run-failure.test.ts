import runDetailFixture from '@contracts/fixtures/runs/run-detail.json';
import runListFixture from '@contracts/fixtures/runs/run-list.json';
import { describe, expect, it } from 'vitest';

import { paths } from '@/shared/routing';
import type { RunDetail, RunItem } from '@/shared/schema';

import { failedStep, formatRunReport, isTroubled, matchesRun, retryTarget } from '../../domain/run-failure';

const [awaiting, failed, completed] = runListFixture.runs as RunItem[];
const detailOf = (overrides: Partial<RunDetail>): RunDetail => ({ ...(runDetailFixture as RunDetail), ...overrides });

describe('tentar de novo', () => {
  it('uma execução que falhou leva à tela que começa esse tipo de execução', () => {
    expect(retryTarget(failed!)).toEqual({ label: 'Pedidos', to: paths.engineeringRequest });
    expect(retryTarget({ ...failed!, kind: 'assistant' })).toEqual({ label: 'Assistente', to: paths.assistant });
  });

  it('uma interrompida também, mesmo sem ter falhado', () => {
    expect(retryTarget({ ...completed!, state: 'running', interrupted: true })?.label).toBe('Configurar');
  });

  it('o que terminou bem, ou ainda espera, não tem o que tentar de novo, nem um tipo que a tela não conhece', () => {
    expect(retryTarget(completed!)).toBeNull();
    expect(retryTarget(awaiting!)).toBeNull();
    expect(retryTarget({ ...failed!, kind: 'tipo-novo' })).toBeNull();
  });
});

describe('onde falhou', () => {
  it('é o primeiro passo com falha, e nenhum quando todos passaram', () => {
    const steps = [
      { id: 'a', title: 'Ler', status: 'completed', detail: null },
      { id: 'b', title: 'Gerar plano', status: 'failed', detail: 'sem resposta' },
      { id: 'c', title: 'Aplicar', status: 'failed', detail: null }
    ];

    expect(failedStep({ steps })?.title).toBe('Gerar plano');
    expect(failedStep({ steps: [steps[0]!] })).toBeNull();
  });

  it('uma execução com problema é a que falhou, foi interrompida, tem motivo ou pede decisão', () => {
    expect(isTroubled(failed!)).toBe(true);
    expect(isTroubled({ ...completed!, interrupted: true })).toBe(true);
    expect(isTroubled({ ...completed!, state: 'requires_intervention' })).toBe(true);
    expect(isTroubled(completed!)).toBe(false);
  });
});

describe('busca no histórico', () => {
  it('acha pelo tipo, pelo estado e pelo motivo, sem se importar com acento ou caixa', () => {
    expect(matchesRun(failed!, 'falhou')).toBe(true);
    expect(matchesRun(failed!, 'RUNTIME de ia')).toBe(true);
    expect(matchesRun(failed!, 'pedido engenharia')).toBe(true);
    expect(matchesRun(completed!, 'runtime')).toBe(false);
    expect(matchesRun(failed!, '')).toBe(true);
  });
});

describe('relatório para o suporte', () => {
  it('traz tipo, estado, motivo, passo que falhou e as contagens, sem o projeto', () => {
    // O item da lista traz `operations` como contagem; no detalhe é a lista. Só o que importa ao relatório muda.
    const detail = detailOf({
      state: failed!.state,
      error: failed!.error,
      steps: [{ id: 'b', title: 'Gerar plano', status: 'failed', detail: 'sem resposta' }]
    });

    const report = formatRunReport(failed!, detail);

    expect(report).toContain('Execução: Pedido de engenharia');
    expect(report).toContain('Estado: Falhou');
    expect(report).toContain('Identificador: run-2');
    expect(report).toContain('Motivo: O runtime de IA não respondeu.');
    expect(report).toContain('Passo que falhou: Gerar plano (sem resposta)');
    expect(report).toContain('- Gerar plano: failed');
    expect(report).toContain('Eventos registrados:');
    expect(report).not.toContain(failed!.projectName);
  });

  it('sem o detalhe, o relatório ainda tem o que a lista sabe', () => {
    const report = formatRunReport(failed!, null);

    expect(report).toContain('Motivo: O runtime de IA não respondeu.');
    expect(report).not.toContain('Passos:');
  });
});
