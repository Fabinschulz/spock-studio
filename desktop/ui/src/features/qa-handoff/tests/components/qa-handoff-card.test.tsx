import assessmentFixture from '@contracts/fixtures/golden/quality-assessment.json';
import fixture from '@contracts/fixtures/golden/quality-handoff.json';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { rememberHandoffAssessment, type QaPrefill } from '../../domain/prefill';
import { HandoffPrefillPanel } from '../../components/handoff-prefill-panel';
import { QaHandoffCard } from '../../components/qa-handoff-card';

// O motor respondeu esta fixture de verdade (git, worktree e leitor de rotas reais, gerada por QaHandoffTests): a tela lê o formato real.
const PROJECT = fixture.handoff.projectId;
const BRANCH = fixture.handoff.change.branch;

type Call = { method: string; params: Record<string, unknown> };

function fakeEngine(respond: (method: string, params: Record<string, unknown>) => unknown) {
  const calls: Call[] = [];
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

function withoutFrontend() {
  return { ...fixture, handoff: { ...fixture.handoff, involvesFrontend: false, screens: [], scenarios: [] } };
}

beforeEach(() => window.localStorage.clear());
afterEach(cleanup);

function setupCard(respond: (method: string, params: Record<string, unknown>) => unknown) {
  const engine = fakeEngine(respond);
  const onOpenQa = vi.fn<(prefill: QaPrefill) => void>();
  const view = render(
    <AppProviders>
      <QaHandoffCard client={engine.client} projectId={PROJECT} branch={BRANCH} onOpenQa={onOpenQa} />
    </AppProviders>
  );
  return { ...engine, view, onOpenQa, user: userEvent.setup() };
}

describe('cartão da passagem para o QA', () => {
  it('mostra o que mudou, de onde vem cada cenário e o que o ambiente precisa, sem valor de variável', async () => {
    const { calls } = setupCard(() => fixture);

    expect(
      await screen.findByRole('heading', {
        name: 'Implementação concluída. A alteração envolve fluxos de interface que precisam de validação'
      })
    ).toBeVisible();
    expect(calls[0]).toEqual({ method: 'quality.handoff.prepare', params: { projectId: PROJECT, branch: BRANCH } });

    const screens = screen.getByRole('region', { name: 'Telas afetadas' });
    expect(within(screens).getByText('/pedidos')).toBeVisible();
    expect(within(screens).getByText('Alterada')).toBeVisible();

    const scenarios = screen.getByRole('region', { name: 'Cenários sugeridos' });
    expect(within(scenarios).getByText('Mostrar o frete na lista de pedidos')).toBeVisible();
    expect(within(scenarios).getByText(/Critério do ticket · texto para você transformar em passos/)).toBeVisible();
    expect(within(scenarios).getByText(/Abrir a tela \(detectado pela rota\)/)).toBeVisible();

    expect(screen.getByRole('region', { name: 'Ambiente recomendado' })).toHaveTextContent(/Local/);
    const variables = screen.getByRole('list', { name: 'Variáveis de ambiente' });
    expect(within(variables).getByText('API_TOKEN')).toBeVisible();
    expect(within(variables).getByText('VITE_API_URL')).toBeVisible();
    expect(within(variables).getAllByText('segredo').length).toBeGreaterThan(0);
    expect(document.body.textContent).not.toMatch(/S3gredo|valor-comum-do-modelo/);

    const readiness = screen.getByRole('region', { name: 'Prontidão do ambiente local' });
    expect(within(readiness).getAllByText('Falta').length).toBeGreaterThan(0);
    expect(within(readiness).getByText(/Servi.o externo declarado: db/)).toBeVisible();
    // O que o Spock não provou aparece dito, não escondido.
    expect(screen.getByText(/O que o Spock não provou/)).toBeVisible();
  });

  it('"Abrir no QA" leva o ambiente recomendado e o rascunho do plano, sem credencial', async () => {
    const { user, onOpenQa } = setupCard(() => fixture);

    await user.click(await screen.findByRole('button', { name: 'Abrir no QA' }));

    expect(onOpenQa).toHaveBeenCalledTimes(1);
    const prefill = onOpenQa.mock.calls.at(0)?.[0];
    expect(prefill).toMatchObject({
      projectId: PROJECT,
      branch: BRANCH,
      taskKey: fixture.handoff.key,
      kind: 'local',
      baseUrl: 'http://localhost:5173'
    });
    expect(prefill?.draftPlan?.scenarios.map((scenario) => scenario.id)).toEqual(['rota-1']);
    expect(JSON.stringify(prefill)).not.toMatch(/password|senha|S3gredo/i);
  });

  it('não aparece quando a mudança não toca interface', async () => {
    const { calls, view } = setupCard(() => withoutFrontend());

    await waitFor(() => expect(calls).toHaveLength(1));
    await waitFor(() => expect(view.container.querySelector('section')).toBeNull());
  });

  it('espera em silêncio enquanto não há worktree e mostra o erro (com tentar de novo) nos outros casos', async () => {
    const quiet = setupCard(() => {
      throw new EngineError('HANDOFF_NO_WORKTREE', 'A worktree desta branch não existe.');
    });
    await waitFor(() => expect(quiet.calls).toHaveLength(1));
    await waitFor(() => expect(quiet.view.container.querySelector('section')).toBeNull());
    cleanup();

    let attempts = 0;
    const loud = setupCard(() => {
      attempts += 1;
      if (attempts === 1) throw new EngineError('GIT_FAILED', 'O git não respondeu.');
      return fixture;
    });
    expect(await screen.findByText(/O git não respondeu\./)).toBeVisible();
    await loud.user.click(screen.getByRole('button', { name: /tentar de novo/i }));
    expect(await screen.findByRole('button', { name: 'Abrir no QA' })).toBeVisible();
  });

  it('com a worktree sem tela do mapa, diz o motivo em vez de inventar tela', async () => {
    setupCard(() => ({
      ...fixture,
      handoff: {
        ...fixture.handoff,
        screens: [],
        journeys: [],
        scenarios: [],
        draftPlan: null,
        routeMap: {
          available: false,
          reason: 'O leitor de rotas não respondeu.',
          pages: 0,
          endpoints: 0,
          lineAccurate: false
        }
      }
    }));

    const screens = await screen.findByRole('region', { name: 'Telas afetadas' });
    expect(within(screens).getByText('O leitor de rotas não respondeu.')).toBeVisible();
    expect(screen.getByRole('region', { name: 'Cenários sugeridos' })).toHaveTextContent(/Nada é inventado por modelo/);
  });

  it('liga o relatório do QA à tarefa só quando a avaliação nasceu deste cartão', async () => {
    const link = {
      link: {
        taskId: 'tsk-a2ff15d82119',
        artifactId: 'a3',
        hash: 'f'.repeat(64),
        assessmentId: 'qa-1',
        runId: 'run-1',
        pullRequest: null,
        changed: true
      }
    };
    const first = setupCard((method) => (method === 'quality.handoff.report' ? link : fixture));
    await screen.findByRole('button', { name: 'Abrir no QA' });
    expect(screen.queryByRole('button', { name: /Ligar o relatório/ })).toBeNull();
    first.view.unmount();

    rememberHandoffAssessment(PROJECT, BRANCH, 'qa-1');
    const { user, calls } = setupCard((method) => (method === 'quality.handoff.report' ? link : fixture));
    await user.click(await screen.findByRole('button', { name: 'Ligar o relatório do QA à tarefa' }));

    expect(await screen.findByText(/Relatório ligado à tarefa/)).toBeVisible();
    expect(calls.at(-1)).toEqual({
      method: 'quality.handoff.report',
      params: { projectId: PROJECT, assessmentId: 'qa-1', taskId: fixture.handoff.taskId }
    });
  });

  it('é acessível', async () => {
    const { view } = setupCard(() => fixture);
    await screen.findByRole('button', { name: 'Abrir no QA' });
    await expectNoA11yViolations(view.container);
  });
});

describe('avaliação criada a partir da tarefa', () => {
  const prefill: QaPrefill = {
    projectId: PROJECT,
    branch: BRANCH,
    taskKey: 'ABC-1',
    kind: 'local',
    baseUrl: 'http://localhost:5173',
    draftPlan: fixture.handoff.draftPlan as QaPrefill['draftPlan'],
    scenarios: [
      { title: 'Mostrar o frete na lista de pedidos', executable: false },
      { title: 'Abrir /pedidos', executable: true }
    ],
    credentialNotes: []
  };

  function setupPanel(plan: { accepted: boolean; problems: { code: string; where: string; message: string }[] }) {
    const engine = fakeEngine((method) => {
      if (method === 'quality.assessment.create')
        return { assessment: assessmentFixture.assessment, credentials: assessmentFixture.credentials };
      return { accepted: plan.accepted, plan: null, problems: plan.problems };
    });
    const onCreated = vi.fn();
    render(
      <AppProviders>
        <HandoffPrefillPanel client={engine.client} projectId={PROJECT} prefill={prefill} onCreated={onCreated} />
      </AppProviders>
    );
    return { ...engine, onCreated, user: userEvent.setup() };
  }

  it('cria a avaliação no ambiente sugerido e guarda o rascunho do plano para a pessoa revisar', async () => {
    const { user, calls, onCreated } = setupPanel({ accepted: true, problems: [] });

    expect(screen.getByLabelText('Endereço da aplicação')).toHaveValue('http://localhost:5173');
    await user.click(screen.getByRole('button', { name: 'Criar avaliação com o rascunho' }));

    await waitFor(() => expect(onCreated).toHaveBeenCalledTimes(1));
    expect(calls.map((call) => call.method)).toEqual(['quality.assessment.create', 'quality.assessment.plan.set']);
    expect(calls[0]?.params).toMatchObject({
      projectId: PROJECT,
      environment: { kind: 'local', baseUrl: 'http://localhost:5173' }
    });
    expect(calls[1]?.params).toMatchObject({ assessmentId: assessmentFixture.assessment.id, plan: prefill.draftPlan });
    // Criar não executa nada: nenhuma chamada de execução.
    expect(calls.some((call) => call.method.includes('.run'))).toBe(false);
    expect(window.localStorage.getItem('spock.qa-handoff-assessments.v1')).toContain(assessmentFixture.assessment.id);
  });

  it('se o motor recusar o rascunho, diz o motivo e deixa abrir a avaliação criada', async () => {
    const { user, onCreated } = setupPanel({
      accepted: false,
      problems: [{ code: 'PLAN_STEP_INVALID', where: 'scenarios[0]', message: 'O passo 1 não é válido.' }]
    });

    await user.click(screen.getByRole('button', { name: 'Criar avaliação com o rascunho' }));

    expect(await screen.findByText(/O motor recusou o rascunho do plano: O passo 1 não é válido\./)).toBeVisible();
    expect(onCreated).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Abrir a avaliação criada' }));
    expect(onCreated).toHaveBeenCalledTimes(1);
  });

  it('pede o endereço quando ele ficou vazio e não chama o motor', async () => {
    const { user, calls } = setupPanel({ accepted: true, problems: [] });

    await user.clear(screen.getByLabelText('Endereço da aplicação'));
    await user.click(screen.getByRole('button', { name: 'Criar avaliação com o rascunho' }));

    expect(await screen.findByText('Informe o endereço, como http://localhost:3000.')).toBeVisible();
    expect(calls).toHaveLength(0);
  });
});

describe('cartão da passagem para o QA hospedado', () => {
  function host(
    respond: (method: string, params: Record<string, unknown>) => unknown,
    extra: { fallback?: string; onRead?: () => void }
  ) {
    const engine = fakeEngine(respond);
    render(
      <AppProviders>
        <QaHandoffCard
          client={engine.client}
          projectId={PROJECT}
          branch={BRANCH}
          onOpenQa={vi.fn()}
          fallback={extra.fallback ? <p>{extra.fallback}</p> : undefined}
          onRead={extra.onRead}
        />
      </AppProviders>
    );
    return engine;
  }

  it('sem interface a validar, mostra o que o hospedeiro pediu no lugar do cartão', async () => {
    host(() => withoutFrontend(), { fallback: 'Nada a validar na interface.' });

    expect(await screen.findByText('Nada a validar na interface.')).toBeInTheDocument();
    expect(screen.queryByRole('region')).not.toBeInTheDocument();
  });

  it('sem worktree ainda, também cai no que o hospedeiro pediu, e não vira erro', async () => {
    host(
      () => {
        throw new EngineError('HANDOFF_NO_WORKTREE', 'Sem worktree.');
      },
      { fallback: 'Ainda não há worktree.' }
    );

    expect(await screen.findByText('Ainda não há worktree.')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('sem fallback, o cartão some como antes', async () => {
    const onRead = vi.fn();
    const { container } = render(
      <AppProviders>
        <QaHandoffCard
          client={fakeEngine(() => withoutFrontend()).client}
          projectId={PROJECT}
          branch={BRANCH}
          onOpenQa={vi.fn()}
          onRead={onRead}
        />
      </AppProviders>
    );

    await waitFor(() => expect(onRead).toHaveBeenCalledTimes(1));
    expect(container.querySelector('section')).toBeNull();
  });

  it('avisa que leu a passagem uma vez por leitura, para o hospedeiro reler a tarefa', async () => {
    const onRead = vi.fn();
    host(() => fixture, { onRead });

    await waitFor(() => expect(onRead).toHaveBeenCalledTimes(1));
    expect(await screen.findByText(/arquivos? alterados?/)).toBeInTheDocument();
    expect(onRead).toHaveBeenCalledTimes(1);
  });

  it('não avisa nada quando a leitura falha', async () => {
    const onRead = vi.fn();
    host(
      () => {
        throw new EngineError('INTERNAL', 'Falhou.');
      },
      { onRead }
    );

    await screen.findByRole('alert');
    expect(onRead).not.toHaveBeenCalled();
  });
});
