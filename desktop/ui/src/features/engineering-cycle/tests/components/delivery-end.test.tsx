import analyzeFixture from '@contracts/fixtures/golden/pipeline-decision-analyze.json';
import lessonsFixture from '@contracts/fixtures/golden/learning-lesson-list.json';
import evaluationFixture from '@contracts/fixtures/golden/quality-delivery-evaluation.json';
import rejectFixture from '@contracts/fixtures/golden/pipeline-decision-reject.json';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it } from 'vitest';

import { AppProviders } from '@/shared/components';
import type { PipelineTask } from '@/shared/schema/pipeline';
import { expectNoA11yViolations } from '@/test/a11y';
import { baseIterations, baseReadiness, baseTask, done, fakeCycleEngine, withArtifacts } from '@/test/cycle-engine';

import { followCycle } from '../../domain/followed-cycle';
import { CycleFollow } from '../../components/cycle-follow';

afterEach(cleanup);

// O motor devolve a avaliação consolidada, mas o ciclo só ganha "fim de entrega" depois do passo de consolidação das evidências.
const evaluated: PipelineTask = {
  ...withArtifacts(done(baseTask, 'evidence_consolidation'), [
    { kind: 'change_set', basis: 'observed', facts: { committed: '3', uncommitted: '0' }, superseded: false },
    { kind: 'review_report', basis: 'observed', facts: { verdict: 'approved', findings: '0' }, superseded: false }
  ]),
  pullRequest: { number: 12, url: 'https://github.com/org/repo/pull/12' }
};

const READ_ONLY = {
  'quality.delivery.evaluate': () => evaluationFixture
};

type Options = Parameters<typeof fakeCycleEngine>[0];

function show(task: PipelineTask, options: Options = {}) {
  const engine = fakeCycleEngine({ ...options, task, handlers: { ...READ_ONLY, ...options?.handlers } });
  const view = render(
    <AppProviders>
      <MemoryRouter>
        <CycleFollow
          client={engine.client}
          projectId="p-000000000001"
          followed={followCycle([{ key: task.key, blockedBy: null }])!}
          onShow={() => {}}
          onClose={() => {}}
        />
      </MemoryRouter>
    </AppProviders>
  );
  return { ...view, engine, user: userEvent.setup() };
}

const card = () => screen.findByRole('region', { name: 'Fim da entrega' });

describe('Fim da entrega na Home', () => {
  it('antes da avaliação da entrega o cartão é o resultado de sempre e não oferece decisão', async () => {
    const started = withArtifacts(baseTask, [
      { kind: 'change_set', basis: 'observed', facts: { committed: '1', uncommitted: '0' }, superseded: false }
    ]);
    show(started);

    expect(await screen.findByRole('region', { name: 'Resultado da tarefa' })).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Fim da entrega' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Nova análise' })).not.toBeInTheDocument();
  });

  it('é um cartão só: resumo, arquivos, qualidade, riscos e pull request junto do estado e das ações', async () => {
    const { container } = show(evaluated);
    const end = within(await card());

    expect(screen.queryByRole('region', { name: 'Resultado da tarefa' })).not.toBeInTheDocument();
    expect(end.getByText('Espera sua decisão')).toBeInTheDocument();
    expect(end.getByText(/Espera a sua decisão sobre a avaliação\./)).toBeInTheDocument();
    expect(end.getByText('O que foi feito').nextElementSibling).toHaveTextContent(
      /3 arquivos alterados em commits; pull request #12 ligado/
    );
    for (const name of ['Alterações', 'Qualidade', 'Riscos', 'Pull request']) {
      expect(end.getByRole('heading', { level: 4, name })).toBeInTheDocument();
    }
    expect(end.getByRole('button', { name: 'Nova análise' })).toBeInTheDocument();
    expect(end.getByRole('button', { name: 'Pedir alterações' })).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('não oferece aprovar o pull request nem fazer o merge, e diz que isso é do provedor', async () => {
    show(evaluated);
    const end = within(await card());

    expect(
      end.queryByRole('button', { name: /aprovar o pull request|fazer o merge|mesclar/i })
    ).not.toBeInTheDocument();
    expect(end.getByText(/Aprovar o pull request e fazer o merge ficam no provedor/)).toBeInTheDocument();
  });

  it('traz as três decisões da pessoa num lugar só, e a etapa de Entrega não as repete', async () => {
    const { user } = show(evaluated, {
      // O painel da etapa de Entrega lê a tarefa pela chave e as lições dela, como na tela de verdade.
      handlers: {
        'pipeline.task.get': () => ({ task: evaluated, readiness: baseReadiness }),
        'learning.lesson.list': () => lessonsFixture
      }
    });
    const end = within(await card());

    for (const name of ['Aprovar avaliação do Spock', 'Pedir alterações', 'Rejeitar', 'Nova análise']) {
      expect(end.getByRole('button', { name })).toBeInTheDocument();
    }

    // Com "Detalhes de cada etapa" aberto, a etapa de Entrega aponta para o cartão em vez de repetir os botões.
    await user.click(screen.getByText('Detalhes de cada etapa'));
    const stages = within(screen.getByRole('list', { name: 'Detalhe de cada etapa' }));
    await user.click(stages.getByRole('button', { name: /Entrega/ }));
    expect(await stages.findByText(/A sua decisão sobre esta entrega fica no cartão/)).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: 'Aprovar avaliação do Spock' })).toHaveLength(1);
    expect(screen.getAllByRole('button', { name: 'Pedir alterações' })).toHaveLength(1);
    expect(screen.getAllByRole('button', { name: 'Rejeitar' })).toHaveLength(1);
  });

  it('"Aprovar avaliação" pede só o motivo, não lê análise e só registra no envio', async () => {
    let decided = false;
    const approved = {
      ...baseIterations,
      decisions: [{ ...baseIterations.decisions[0]!, kind: 'approve_evaluation' as const }]
    };
    const { engine, user } = show(evaluated, {
      handlers: {
        'pipeline.decision.approve': () => {
          decided = true;
          return rejectFixture;
        },
        'pipeline.decision.get': () => ({ iterations: decided ? approved : { ...baseIterations, decisions: [] } })
      }
    });
    const end = within(await card());

    await user.click(end.getByRole('button', { name: 'Aprovar avaliação do Spock' }));
    const form = await end.findByRole('form', { name: 'Aprovar a avaliação do Spock' });
    expect(within(form).getByText(/Não aprova o pull request e não faz o merge/)).toBeInTheDocument();
    expect(engine.methods()).not.toContain('pipeline.decision.analyze');
    expect(engine.methods()).not.toContain('pipeline.decision.approve');
    const submit = within(form).getByRole('button', { name: 'Aprovar a avaliação' });
    expect(submit).toBeDisabled();

    await user.type(within(form).getByLabelText(/Motivo/), 'Os números batem com o que vi.');
    await user.click(submit);

    await waitFor(() => expect(engine.methods()).toContain('pipeline.decision.approve'));
    expect(engine.calls.find((item) => item.method === 'pipeline.decision.approve')!.params).toMatchObject({
      taskId: evaluated.taskId,
      actor: 'person',
      reason: 'Os números batem com o que vi.'
    });
    // Registrada a decisão, o ciclo é relido e o cartão passa a dizer que a avaliação foi aprovada, sem oferecer decidir de novo.
    expect(await end.findByText('Avaliação aprovada por você')).toBeInTheDocument();
    expect(end.queryByRole('button', { name: 'Aprovar avaliação do Spock' })).not.toBeInTheDocument();
  });

  it('"Rejeitar" mostra a análise, exige o problema e o resultado esperado e só registra no envio', async () => {
    let decided = false;
    const { engine, user } = show(evaluated, {
      handlers: {
        'pipeline.decision.analyze': () => analyzeFixture,
        'pipeline.decision.reject': () => {
          decided = true;
          return rejectFixture;
        },
        'pipeline.decision.get': () => ({ iterations: decided ? baseIterations : { ...baseIterations, decisions: [] } })
      }
    });
    const end = within(await card());

    await user.click(end.getByRole('button', { name: 'Rejeitar' }));
    const form = await end.findByRole('form', { name: 'Rejeitar a implementação' });
    expect(await within(form).findByText(/Causa principal/)).toBeInTheDocument();
    expect(engine.methods()).not.toContain('pipeline.decision.reject');
    const submit = within(form).getByRole('button', { name: 'Rejeitar e reabrir os passos' });
    expect(submit).toBeDisabled();

    await user.type(within(form).getByLabelText(/Motivo/), 'A implementação não serve.');
    await user.type(within(form).getByLabelText(/Problema/), 'O frete sai sem o desconto.');
    await user.type(within(form).getByLabelText(/Resultado esperado/), 'O frete sai com o desconto.');
    await user.click(submit);

    await waitFor(() => expect(engine.methods()).toContain('pipeline.decision.reject'));
    expect(engine.calls.find((item) => item.method === 'pipeline.decision.reject')!.params).toMatchObject({
      taskId: evaluated.taskId,
      actor: 'person',
      reason: 'A implementação não serve.'
    });
  });

  it('"Nova análise" só lê: calcula, mostra a análise e não grava nem reabre nada', async () => {
    const { engine, user, container } = show(evaluated, {
      handlers: { 'pipeline.decision.analyze': () => analyzeFixture }
    });
    const end = within(await card());
    const syncsBefore = engine.methods().filter((method) => method === 'pipeline.task.sync').length;

    await user.click(end.getByRole('button', { name: 'Nova análise' }));

    const analysis = await end.findByRole('region', { name: 'Nova análise da entrega' });
    expect(within(analysis).getByText(/Calculada agora, só lendo os registros/)).toBeInTheDocument();
    expect(within(analysis).getByText(/Causa principal/)).toBeInTheDocument();
    expect(engine.methods()).toContain('pipeline.decision.analyze');
    expect(
      engine
        .methods()
        .filter(
          (method) =>
            method.startsWith('pipeline.decision.') &&
            method !== 'pipeline.decision.get' &&
            method !== 'pipeline.decision.analyze'
        )
    ).toEqual([]);
    // Só leu: o ciclo não precisou ser relido por causa da análise.
    expect(engine.methods().filter((method) => method === 'pipeline.task.sync')).toHaveLength(syncsBefore);
    await expectNoA11yViolations(container);

    await user.click(within(analysis).getByRole('button', { name: 'Fechar a análise' }));
    expect(end.queryByRole('region', { name: 'Nova análise da entrega' })).not.toBeInTheDocument();
  });

  it('"Pedir alterações" mostra a análise, exige a justificativa e só registra no envio', async () => {
    let decided = false;
    const { engine, user } = show(evaluated, {
      handlers: {
        'pipeline.decision.analyze': () => analyzeFixture,
        'pipeline.decision.requestChanges': () => {
          decided = true;
          return rejectFixture;
        },
        'pipeline.decision.get': () => ({ iterations: decided ? baseIterations : { ...baseIterations, decisions: [] } })
      }
    });
    const end = within(await card());

    await user.click(end.getByRole('button', { name: 'Pedir alterações' }));
    const form = await end.findByRole('form', { name: 'Pedir alterações' });
    expect(await within(form).findByText(/Causa principal/)).toBeInTheDocument();
    // Nada foi decidido só por abrir o formulário.
    expect(engine.methods()).not.toContain('pipeline.decision.requestChanges');
    const submit = within(form).getByRole('button', { name: 'Pedir alterações' });
    expect(submit).toBeDisabled();

    await user.type(within(form).getByLabelText(/Motivo/), 'A entrega não cobre o pedido.');
    await user.type(within(form).getByLabelText(/Problema/), 'O frete sai sem o desconto.');
    await user.type(within(form).getByLabelText(/Resultado esperado/), 'O frete sai com o desconto.');
    expect(submit).toBeEnabled();
    await user.click(submit);

    await waitFor(() => expect(engine.methods()).toContain('pipeline.decision.requestChanges'));
    const call = engine.calls.find((item) => item.method === 'pipeline.decision.requestChanges')!;
    expect(call.params).toMatchObject({
      taskId: evaluated.taskId,
      actor: 'person',
      reason: 'A entrega não cobre o pedido.',
      problem: 'O frete sai sem o desconto.',
      expected: 'O frete sai com o desconto.'
    });
    // Depois da decisão o ciclo é relido e o cartão passa a dizer que os passos foram reabertos, sem oferecer pedir de novo.
    expect(await end.findByText('Alterações pedidas')).toBeInTheDocument();
    expect(end.getByText(/os passos afetados foram reabertos/)).toBeInTheDocument();
    expect(end.queryByRole('button', { name: 'Nova análise' })).not.toBeInTheDocument();
  });

  it('cancelar o formulário não registra nada', async () => {
    const { engine, user } = show(evaluated, { handlers: { 'pipeline.decision.analyze': () => analyzeFixture } });
    const end = within(await card());

    await user.click(end.getByRole('button', { name: 'Pedir alterações' }));
    const form = await end.findByRole('form', { name: 'Pedir alterações' });
    await user.click(within(form).getByRole('button', { name: 'Cancelar' }));

    expect(end.getByRole('button', { name: 'Nova análise' })).toBeInTheDocument();
    expect(
      engine.methods().some((method) => method.startsWith('pipeline.decision.') && method.endsWith('equestChanges'))
    ).toBe(false);
  });

  it('se a análise falha, diz que não conseguiu e não finge um resultado', async () => {
    const { user } = show(evaluated, {
      handlers: {
        'pipeline.decision.analyze': () => {
          throw new Error('indisponível');
        }
      }
    });
    const end = within(await card());

    await user.click(end.getByRole('button', { name: 'Nova análise' }));

    expect(await end.findByText(/indisponível|Não consegui analisar a entrega agora/)).toBeInTheDocument();
    expect(end.queryByText(/Causa principal/)).not.toBeInTheDocument();
  });

  it('com a avaliação aprovada pela pessoa, o cartão diz isso, mantém o resultado e não oferece ações', async () => {
    const approved = {
      ...baseIterations,
      decisions: [{ ...baseIterations.decisions[0]!, kind: 'approve_evaluation' as const }]
    };
    show(evaluated, { iterations: approved });
    const end = within(await card());

    expect(end.getByText('Avaliação aprovada por você')).toBeInTheDocument();
    expect(end.getByText(/O pull request e o merge seguem no provedor/)).toBeInTheDocument();
    expect(end.getByRole('heading', { level: 4, name: 'Pull request' })).toBeInTheDocument();
    expect(end.queryByRole('button', { name: 'Nova análise' })).not.toBeInTheDocument();
    expect(end.queryByRole('button', { name: 'Pedir alterações' })).not.toBeInTheDocument();
    expect(end.queryByRole('button', { name: 'Aprovar avaliação do Spock' })).not.toBeInTheDocument();
    expect(end.queryByRole('button', { name: 'Rejeitar' })).not.toBeInTheDocument();
  });

  it('sem a leitura das decisões não afirma fim de entrega nem oferece decidir', async () => {
    show(evaluated, {
      iterations: () => {
        throw new Error('sem decisões');
      }
    });

    expect(await screen.findByRole('region', { name: 'Resultado da tarefa' })).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Fim da entrega' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Pedir alterações' })).not.toBeInTheDocument();
  });
});
