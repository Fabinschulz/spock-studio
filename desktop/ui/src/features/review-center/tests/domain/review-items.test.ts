import modernizationFixture from '@contracts/fixtures/engineering/modernization.json';
import operationsFixture from '@contracts/fixtures/iac/operations.json';
import runListFixture from '@contracts/fixtures/runs/run-list.json';
import { describe, expect, it } from 'vitest';

import type { IacListedOperation, ProjectModernization, RunItem } from '@/shared/schema';

import type { ReviewItem } from '../../domain/review-item';
import {
  infrastructureReviewItems,
  modernizationReviewItems,
  orderItems,
  runReviewItems
} from '../../domain/review-items';

const project = { projectId: 'p-000000000001', displayName: 'Loja' };

const run = (overrides: Partial<RunItem>): RunItem => ({ ...(runListFixture.runs[0] as RunItem), ...overrides });
const modernization = (overrides: Partial<ProjectModernization> = {}): ProjectModernization => ({
  ...(modernizationFixture.modernization as ProjectModernization),
  ...overrides
});
const operation = (overrides: Partial<IacListedOperation>): IacListedOperation => ({
  ...(operationsFixture.operations[0] as IacListedOperation),
  ...overrides
});

const item = (overrides: Partial<ReviewItem>): ReviewItem => ({
  id: 'x',
  source: 'runs',
  projectId: 'p',
  projectName: 'p',
  title: 'T',
  note: '',
  since: null,
  href: '/',
  urgent: false,
  ...overrides
});

describe('execuções que esperam a pessoa', () => {
  it('normaliza a execução que espera aprovação, com o projeto, o motivo e o caminho da tela dela', () => {
    expect(
      runReviewItems([run({ runId: 'run-3', state: 'awaiting_approval', startedAt: '2026-11-12T09:00:00Z' })])
    ).toEqual([
      {
        id: 'run:run-3',
        source: 'runs',
        projectId: 'p-000000000002',
        projectName: 'app',
        title: 'Pedido de engenharia',
        note: 'Espera a sua aprovação',
        since: '2026-11-12T09:00:00Z',
        href: '/execucao/run-3',
        urgent: false
      }
    ]);
  });

  it('só entram os dois estados que esperam a pessoa, e a que travou vem marcada como urgente', () => {
    const items = runReviewItems([
      run({ runId: 'a', state: 'completed' }),
      run({ runId: 'b', state: 'failed' }),
      run({ runId: 'c', state: 'running' }),
      run({ runId: 'd', state: 'requires_intervention' }),
      run({ runId: 'e', state: 'awaiting_approval' })
    ]);

    expect(items.map((entry) => entry.id)).toEqual(['run:d', 'run:e']);
    expect(items[0]).toMatchObject({ urgent: true, note: 'Precisa de uma decisão sua para seguir' });
  });

  it('uma execução interrompida por queda não espera ninguém', () => {
    expect(runReviewItems([run({ state: 'awaiting_approval', interrupted: true })])).toEqual([]);
  });

  it('o id da execução com caracteres especiais é codificado no caminho', () => {
    expect(runReviewItems([run({ runId: 'a b/c' })])[0]?.href).toBe('/execucao/a%20b%2Fc');
  });
});

describe('passos do plano de modernização', () => {
  it('lista só o que ninguém decidiu e o que mudou depois da decisão, e deixa de fora o aprovado e o recusado', () => {
    const base = modernization();
    const plan = base.plan!;
    const steps = [
      { stepId: 'S1', status: 'approved' as const, decisionId: 'd1', recordedAt: '2026-11-24T12:00:00+00:00' },
      { stepId: 'S2', status: 'pending' as const, decisionId: null, recordedAt: null },
      { stepId: 'S3', status: 'rejected' as const, decisionId: 'd3', recordedAt: '2026-11-25T12:00:00+00:00' },
      { stepId: 'S4', status: 'changed' as const, decisionId: 'd4', recordedAt: '2026-11-20T12:00:00+00:00' }
    ];
    const withSteps = modernization({
      steps,
      plan: {
        ...plan,
        steps: ['S1', 'S2', 'S3', 'S4'].map((id) => ({ ...plan.steps[0]!, id, title: `Passo ${id}` }))
      }
    });

    const items = modernizationReviewItems(withSteps, project);

    expect(items.map((entry) => entry.title)).toEqual(['S4 · Passo S4', 'S2 · Passo S2']);
    expect(items[0]).toMatchObject({
      id: 'modernization:p-000000000001:S4',
      source: 'modernization',
      projectName: 'Loja',
      note: 'O passo mudou depois da sua decisão',
      since: '2026-11-20T12:00:00+00:00',
      href: '/projeto/arquitetura'
    });
    expect(items[1]).toMatchObject({ note: 'Espera a sua decisão', since: null });
  });

  it('o passo sem registro de decisão conta como esperando', () => {
    const base = modernization();

    expect(modernizationReviewItems({ ...base, steps: [] }, project).map((entry) => entry.title)).toEqual([
      'S1 · Prender o comportamento de hoje',
      'S2 · Interface do repositório'
    ]);
  });

  it('o fixture do contrato tem um passo esperando', () => {
    expect(modernizationReviewItems(modernization(), project).map((entry) => entry.title)).toEqual([
      'S2 · Interface do repositório'
    ]);
  });

  it('sem plano, ou com plano que o Spock não conferiu, não há o que decidir', () => {
    const base = modernization();

    expect(modernizationReviewItems({ ...base, plan: null }, project)).toEqual([]);
    expect(modernizationReviewItems({ ...base, plan: { ...base.plan!, valid: false } }, project)).toEqual([]);
  });
});

describe('planos de infraestrutura', () => {
  it('lista só o plano que o motor aceita aplicar agora, com a pasta, o ambiente e a data', () => {
    const items = infrastructureReviewItems(operationsFixture.operations as IacListedOperation[], project);

    expect(items).toHaveLength(1);
    expect(items[0]).toMatchObject({
      id: 'infrastructure:iac-387b6636eaeb',
      source: 'infrastructure',
      projectName: 'Loja',
      title: 'Plano de infraestrutura · pasta infra · ambiente default',
      since: '2026-11-15T15:43:57.5777563+00:00',
      href: '/infraestrutura',
      urgent: false
    });
  });

  it('o plano que destrói recursos diz quantos', () => {
    const requirements = operationsFixture.operations[0]!.applyRequirements!;
    const [entry] = infrastructureReviewItems(
      [operation({ applyRequirements: { ...requirements, destructive: 1 } })],
      project
    );
    const [many] = infrastructureReviewItems(
      [operation({ applyRequirements: { ...requirements, destructive: 3 } })],
      project
    );
    const [none] = infrastructureReviewItems(
      [operation({ applyRequirements: { ...requirements, destructive: 0 } })],
      project
    );

    expect(entry?.note).toBe('Espera a sua aprovação para aplicar · destrói 1 recurso');
    expect(many?.note).toBe('Espera a sua aprovação para aplicar · destrói 3 recursos');
    expect(none?.note).toBe('Espera a sua aprovação para aplicar');
  });

  it('a raiz do projeto é "raiz", e sem pasta nem ambiente o título é só o nome', () => {
    expect(infrastructureReviewItems([operation({ folder: '' })], project)[0]?.title).toContain('pasta raiz');
    expect(infrastructureReviewItems([operation({ folder: null, workspace: null })], project)[0]?.title).toBe(
      'Plano de infraestrutura'
    );
  });
});

describe('ordem', () => {
  it('o urgente vem primeiro; depois, o mais antigo; o sem data vai para o fim', () => {
    const ordered = orderItems([
      item({ id: 'novo', since: '2026-11-20T10:00:00Z' }),
      item({ id: 'sem-data', since: null }),
      item({ id: 'urgente-novo', since: '2026-11-21T10:00:00Z', urgent: true }),
      item({ id: 'antigo', since: '2026-11-01T10:00:00Z' }),
      item({ id: 'urgente-antigo', since: '2026-11-05T10:00:00Z', urgent: true })
    ]);

    expect(ordered.map((entry) => entry.id)).toEqual(['urgente-antigo', 'urgente-novo', 'antigo', 'novo', 'sem-data']);
  });

  it('com a mesma idade, desempata pelo título, sempre do mesmo jeito', () => {
    const ordered = orderItems([item({ id: 'b', title: 'Bravo' }), item({ id: 'a', title: 'Alfa' })]);

    expect(ordered.map((entry) => entry.id)).toEqual(['a', 'b']);
  });

  it('não muda a lista de quem chamou', () => {
    const input = [item({ id: 'b', title: 'B' }), item({ id: 'a', title: 'A' })];

    orderItems(input);

    expect(input.map((entry) => entry.id)).toEqual(['b', 'a']);
  });
});
