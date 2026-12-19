import analyzeFixture from '@contracts/fixtures/golden/pipeline-decision-analyze.json';
import rejectFixture from '@contracts/fixtures/golden/pipeline-decision-reject.json';
import listFixture from '@contracts/fixtures/golden/learning-lesson-list.json';
import taskFixture from '@contracts/fixtures/golden/pipeline-task-create.json';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { DeliveryDecisionPanel } from '../../components/delivery-decision-panel';

type Responder = (method: string, params: Record<string, unknown>) => unknown;

// Responde com o que o motor respondeu de verdade (fixtures geradas pelo motor), não com formatos inventados.
function fakeEngine(respond: Responder) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const client = {
    async request(method: string, params: Record<string, unknown>, schema: { parse: (value: unknown) => unknown }) {
      calls.push({ method, params });
      return schema.parse(respond(method, params));
    },
    async onEvent() {
      return () => undefined;
    }
  } as unknown as EngineClient;
  return { client, calls };
}

const lessons = (overrides: Record<string, unknown>[] = []) => ({
  ...listFixture,
  lessons:
    overrides.length > 0 ? overrides.map((item) => ({ ...listFixture.lessons[0], ...item })) : listFixture.lessons
});

function standard(extra: Responder | undefined, lessonItems: Record<string, unknown>[] = []): Responder {
  return (method, params) => {
    const custom = extra?.(method, params);
    if (custom !== undefined) return custom;
    if (method === 'pipeline.task.get') return taskFixture;
    if (method === 'pipeline.decision.get') return { iterations: rejectFixture.iterations };
    if (method === 'learning.lesson.list') return lessons(lessonItems);
    if (method === 'pipeline.decision.analyze') return analyzeFixture;
    if (method === 'pipeline.decision.approve' || method === 'pipeline.decision.reject') return rejectFixture;
    throw new Error(`Método inesperado: ${method}`);
  };
}

function setup(respond: Responder, onChanged?: () => void) {
  const engine = fakeEngine(respond);
  const view = render(
    <AppProviders>
      <DeliveryDecisionPanel
        client={engine.client}
        projectId="p-000000000000"
        taskKey="APP-123"
        onChanged={onChanged}
      />
    </AppProviders>
  );
  return { ...engine, view, user: userEvent.setup() };
}

afterEach(cleanup);

describe('DeliveryDecisionPanel', () => {
  it('não aparece enquanto a tarefa não foi levada ao agente', () => {
    const engine = fakeEngine(standard(undefined));
    const { container } = render(
      <AppProviders>
        <DeliveryDecisionPanel client={engine.client} projectId="p-000000000000" taskKey={null} />
      </AppProviders>
    );

    expect(container.querySelector('section')).toBeNull();
    expect(engine.calls).toHaveLength(0);
  });

  it('diz que a tarefa ainda não entrou no ciclo, sem tratar isso como erro', async () => {
    setup((method) => {
      throw new EngineError('TASK_NOT_FOUND', `sem tarefa em ${method}`);
    });

    expect(await screen.findByText(/ainda não entrou no ciclo de entrega/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Rejeitar' })).toBeNull();
  });

  it('separa aprovar a avaliação do Spock de aprovar o PR e do merge, que ficam no provedor', async () => {
    setup(standard(undefined));
    const meanings = await screen.findByRole('list', { name: 'O que cada decisão significa' });

    expect(within(meanings).getByText('Aprovar a avaliação do Spock')).toBeInTheDocument();
    expect(within(meanings).getByText('Aprovar o pull request')).toBeInTheDocument();
    expect(within(meanings).getByText('Fazer o merge')).toBeInTheDocument();
    expect(within(meanings).getAllByText('No painel do pull request, com a própria confirmação.')).toHaveLength(2);
    expect(screen.getByRole('button', { name: 'Aprovar avaliação do Spock' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Pedir alterações' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Rejeitar' })).toBeInTheDocument();
  });

  it('aprovar a avaliação pede só o motivo, é feito pela pessoa e avisa que o PR continua no provedor', async () => {
    const { user, calls } = setup(standard(undefined));
    await user.click(await screen.findByRole('button', { name: 'Aprovar avaliação do Spock' }));

    const form = screen.getByRole('form', { name: 'Aprovar a avaliação do Spock' });
    expect(within(form).getByText(/Não aprova o pull request e não faz o merge/)).toBeInTheDocument();
    const submit = within(form).getByRole('button', { name: 'Aprovar a avaliação' });
    expect(submit).toBeDisabled();

    await user.type(within(form).getByRole('textbox', { name: /Motivo/ }), 'Os indicadores batem com o que revisei.');
    await user.click(submit);

    await waitFor(() => expect(calls.some((call) => call.method === 'pipeline.decision.approve')).toBe(true));
    const sent = calls.find((call) => call.method === 'pipeline.decision.approve');
    expect(sent?.params).toMatchObject({
      projectId: 'p-000000000000',
      actor: 'person',
      reason: 'Os indicadores batem com o que revisei.'
    });
    expect(await screen.findByText(/O pull request continua no provedor/)).toBeInTheDocument();
  });

  it('avisa quem o hospeda quando uma decisão é gravada, para ele reler o resto da tela', async () => {
    const onChanged = vi.fn();
    const { user } = setup(standard(undefined), onChanged);
    await user.click(await screen.findByRole('button', { name: 'Aprovar avaliação do Spock' }));
    const form = screen.getByRole('form', { name: 'Aprovar a avaliação do Spock' });
    await user.type(within(form).getByRole('textbox', { name: /Motivo/ }), 'Os indicadores batem.');
    expect(onChanged).not.toHaveBeenCalled();

    await user.click(within(form).getByRole('button', { name: 'Aprovar a avaliação' }));

    await waitFor(() => expect(onChanged).toHaveBeenCalledTimes(1));
  });

  it('rejeitar mostra a análise (causa, regra e passos que serão refeitos) antes de confirmar e só envia com os três campos', async () => {
    const { user, calls } = setup(standard(undefined));
    await user.click(await screen.findByRole('button', { name: 'Rejeitar' }));

    const form = await screen.findByRole('form', { name: 'Rejeitar a implementação' });
    expect(await within(form).findByText(/Causa principal/)).toBeInTheDocument();
    expect(within(form).getByRole('list', { name: 'Passos que serão refeitos' })).toBeInTheDocument();
    expect(calls.map((call) => call.method)).toContain('pipeline.decision.analyze');
    expect(calls.map((call) => call.method)).not.toContain('pipeline.decision.reject');

    const submit = within(form).getByRole('button', { name: 'Rejeitar e reabrir os passos' });
    await user.type(within(form).getByRole('textbox', { name: /Motivo/ }), 'Não cumpre o critério de frete.');
    expect(submit).toBeDisabled();
    await user.type(within(form).getByRole('textbox', { name: /^Problema/ }), 'O frete grátis ignora o limite.');
    await user.type(
      within(form).getByRole('textbox', { name: /Resultado esperado/ }),
      'Frete grátis só acima do limite.'
    );
    await user.type(
      within(form).getByRole('textbox', { name: /Onde a entrega diverge/ }),
      'src/frete.ts{Enter}Critério de limite'
    );
    expect(submit).toBeEnabled();
    await user.click(submit);

    await waitFor(() => expect(calls.some((call) => call.method === 'pipeline.decision.reject')).toBe(true));
    const sent = calls.find((call) => call.method === 'pipeline.decision.reject');
    expect(sent?.params).toMatchObject({
      actor: 'person',
      problem: 'O frete grátis ignora o limite.',
      expected: 'Frete grátis só acima do limite.',
      evidence: [
        { kind: 'file', ref: 'src/frete.ts' },
        { kind: 'criterion', ref: 'Critério de limite' }
      ]
    });
    expect(await screen.findByText(/os passos afetados foram reabertos/)).toBeInTheDocument();
  });

  it('mostra o histórico das decisões sem esconder nenhuma', async () => {
    setup(standard(undefined));
    const history = await screen.findByRole('list', { name: 'Decisões já tomadas' });

    expect(within(history).getByText('Implementação rejeitada')).toBeInTheDocument();
    expect(within(history).getByText(/iteração 1/)).toBeInTheDocument();
  });

  it('só oferece "Promover" para a lição que o motor diz que é promovível, e pede a aprovação escrita', async () => {
    const { user, calls } = setup(
      standard(undefined, [
        {
          id: 'les-aaaaaaaaaaaa',
          title: 'Sem eval',
          state: 'evaluated',
          verdict: 'no_eval_available',
          eligible: false
        },
        {
          id: 'les-bbbbbbbbbbbb',
          title: 'Com prova',
          state: 'versioned',
          verdict: 'no_regression',
          version: 1,
          eligible: true
        }
      ])
    );
    const list = await screen.findByRole('list', { name: 'Lições de engenharia' });
    const [withoutEval, proven] = within(list).getAllByRole('listitem');

    expect(within(withoutEval!).queryByRole('button', { name: 'Promover' })).toBeNull();
    expect(within(withoutEval!).getByText(/Nenhum eval cobre esta camada/)).toBeInTheDocument();
    expect(within(proven!).getByRole('button', { name: 'Promover' })).toBeInTheDocument();

    await user.click(within(proven!).getByRole('button', { name: 'Promover' }));
    const approve = within(proven!).getByRole('button', { name: 'Aprovar e promover' });
    expect(approve).toBeDisabled();
    expect(calls.map((call) => call.method)).not.toContain('learning.lesson.promote');
  });

  it('a lição ainda sem versão e sem regressão registrada oferece o eval e a versão, nunca a promoção', async () => {
    setup(
      standard(undefined, [
        { id: 'les-cccccccccccc', title: 'Quase pronta', state: 'evaluated', verdict: 'no_regression', eligible: false }
      ])
    );
    const item = within(await screen.findByRole('list', { name: 'Lições de engenharia' })).getByRole('listitem');

    expect(within(item).getByRole('button', { name: 'Rodar o eval' })).toBeInTheDocument();
    expect(within(item).getByRole('button', { name: 'Registrar versão' })).toBeInTheDocument();
    expect(within(item).queryByRole('button', { name: 'Promover' })).toBeNull();
  });

  it('mostra o erro do motor e deixa tentar de novo', async () => {
    setup(() => {
      throw new EngineError('INTERNAL', 'o motor falhou');
    });

    expect(await screen.findByText('o motor falhou')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Tentar de novo/i })).toBeInTheDocument();
  });

  it('não tem violações de acessibilidade com o formulário aberto', async () => {
    const { user, view } = setup(standard(undefined));
    await user.click(await screen.findByRole('button', { name: 'Pedir alterações' }));
    await screen.findByRole('form', { name: 'Pedir alterações' });

    await expectNoA11yViolations(view.container);
  });
});
