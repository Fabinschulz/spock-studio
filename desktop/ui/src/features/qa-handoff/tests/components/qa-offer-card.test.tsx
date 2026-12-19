import assessmentFixture from '@contracts/fixtures/golden/quality-assessment.json';
import executionFixture from '@contracts/fixtures/golden/quality-assessment-execution.json';
import handoffFixture from '@contracts/fixtures/golden/quality-handoff.json';
import targetsFixture from '@contracts/fixtures/golden/quality-publication-targets.json';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { readUsageProfiles, saveUsageProfiles, type UsageProfileId } from '@/shared/usage-profile';
import { expectNoA11yViolations } from '@/test/a11y';

import { isProfileSuggestionDismissed } from '../../domain/offer-dismissal';
import { rememberHandoffAssessment, type QaPrefill } from '../../domain/prefill';
import { QaOfferCard } from '../../components/qa-offer-card';

// O motor respondeu estas fixtures de verdade (contratos dourados): a tela lê o formato real.
const PROJECT = handoffFixture.handoff.projectId;
const BRANCH = handoffFixture.handoff.change.branch;
const PR = { number: 12 };

type Respond = (method: string, params: Record<string, unknown>) => unknown;

function fakeEngine(respond: Respond) {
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

const withoutFrontend = () => ({
  ...handoffFixture,
  handoff: { ...handoffFixture.handoff, involvesFrontend: false, screens: [], scenarios: [] }
});

const engineWith =
  (handoff: unknown = handoffFixture): Respond =>
  (method) => {
    if (method === 'quality.handoff.prepare') return handoff;
    if (method === 'quality.publication.targets') return targetsFixture;
    if (method === 'quality.assessment.detail') return assessmentFixture;
    if (method === 'quality.assessment.execution') return executionFixture;
    if (method === 'quality.publication.list') return { publications: [] };
    throw new Error(`método inesperado: ${method}`);
  };

function setup(options: { profiles: UsageProfileId[]; pullRequest?: { number: number } | null; respond?: Respond }) {
  saveUsageProfiles(options.profiles);
  const engine = fakeEngine(options.respond ?? engineWith());
  const onOpenQa = vi.fn<(prefill: QaPrefill) => void>();
  const view = render(
    <AppProviders>
      <QaOfferCard
        client={engine.client}
        projectId={PROJECT}
        branch={BRANCH}
        pullRequest={options.pullRequest === undefined ? PR : options.pullRequest}
        onOpenQa={onOpenQa}
      />
    </AppProviders>
  );
  return { ...engine, view, onOpenQa, user: userEvent.setup() };
}

const OFFER_TITLE = /O Pull Request #12 muda a interface\. Dá para validar com testes de interface \(Playwright\)/;
const SUGGESTION_TITLE = /O Pull Request #12 muda a interface\. O perfil Qualidade ajuda a testá-la/;

beforeEach(() => window.localStorage.clear());
afterEach(cleanup);

describe('oferta de testes de interface depois do PR', () => {
  it('com Qualidade habilitada, oferece iniciar e leva o ambiente e o plano, sem credencial', async () => {
    const { user, onOpenQa } = setup({ profiles: ['engineering', 'quality'] });

    expect(await screen.findByRole('heading', { name: OFFER_TITLE })).toBeVisible();
    expect(screen.getByText(/1 tela do mapa de rotas foi tocada/)).toBeVisible();
    expect(screen.getByText(/2 cenários sugeridos/)).toBeVisible();
    expect(screen.getByText(/Nada é publicado sozinho/)).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Adicionar o perfil Qualidade' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Iniciar testes de interface' }));

    expect(onOpenQa).toHaveBeenCalledTimes(1);
    const prefill = onOpenQa.mock.calls.at(0)?.[0];
    expect(prefill).toMatchObject({ projectId: PROJECT, branch: BRANCH, kind: 'local' });
    expect(JSON.stringify(prefill)).not.toMatch(/password|senha|S3gredo/i);
  });

  it('sem Qualidade, sugere o perfil e não oferece iniciar', async () => {
    setup({ profiles: ['engineering'] });

    expect(await screen.findByRole('heading', { name: SUGGESTION_TITLE })).toBeVisible();
    expect(screen.getByText(/Seu perfil agora: Engenharia/)).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Iniciar testes de interface' })).not.toBeInTheDocument();
  });

  it('não mostra nada, e nem lê a mudança, enquanto o Pull Request não existe', async () => {
    const { calls, view } = setup({ profiles: ['quality'], pullRequest: null });

    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(calls).toEqual([]);
    expect(view.container.querySelector('section')).toBeNull();
  });

  it.each<UsageProfileId[]>([['quality'], ['engineering']])(
    'não sugere nada quando a mudança não toca a interface (perfis: %s)',
    async (...profiles) => {
      const { calls, view } = setup({ profiles: profiles.flat(), respond: engineWith(withoutFrontend()) });

      await waitFor(() => expect(calls).toHaveLength(1));
      await new Promise((resolve) => setTimeout(resolve, 20));
      expect(view.container.querySelector('section')).toBeNull();
      expect(screen.queryByRole('heading')).not.toBeInTheDocument();
    }
  );

  it('não chuta quando o motor não consegue ler a mudança (por exemplo, sem worktree)', async () => {
    const { calls, view } = setup({
      profiles: ['quality'],
      respond: () => {
        throw new EngineError('HANDOFF_NO_WORKTREE', 'A worktree desta branch não existe.');
      }
    });

    await waitFor(() => expect(calls).toHaveLength(1));
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(view.container.querySelector('section')).toBeNull();
  });

  it('o cartão de oferta é acessível', async () => {
    setup({ profiles: ['quality'] });
    await screen.findByRole('heading', { name: OFFER_TITLE });
    await expectNoA11yViolations();
  });

  it('o cartão de sugestão é acessível', async () => {
    setup({ profiles: ['engineering'] });
    await screen.findByRole('heading', { name: SUGGESTION_TITLE });
    await expectNoA11yViolations();
  });
});

describe('habilitar o perfil de Qualidade sem sair da execução', () => {
  it('abre ao lado, explica que o perfil não dá permissão e, ao adicionar, guarda o perfil e troca a sugestão pela oferta', async () => {
    const { user, onOpenQa, calls } = setup({ profiles: ['engineering'] });

    await user.click(await screen.findByRole('button', { name: 'Ver o perfil Qualidade' }));
    const drawer = await screen.findByRole('dialog', { name: 'Perfil Qualidade' });
    expect(within(drawer).getByText(/não dá nem tira nenhuma permissão/)).toBeVisible();
    expect(within(drawer).getByText('Playwright')).toBeVisible();
    expect(within(drawer).getByText(/Com a adição: Engenharia e Qualidade/)).toBeVisible();
    await expectNoA11yViolations(drawer);

    await user.click(within(drawer).getByRole('button', { name: 'Adicionar o perfil Qualidade' }));

    expect(readUsageProfiles().profiles).toEqual(['engineering', 'quality']);
    expect(
      await within(drawer).findByText(/Perfil Qualidade adicionado\. Seus perfis agora: Engenharia e Qualidade/)
    ).toBeVisible();
    // Sem navegar e sem falar com o motor além da leitura da mudança.
    expect(onOpenQa).not.toHaveBeenCalled();
    expect(calls.map((call) => call.method)).toEqual(['quality.handoff.prepare']);
    // Com o painel aberto o fundo fica oculto para leitores de tela (modal): o cartão já virou oferta por trás.
    expect(screen.getByRole('heading', { name: OFFER_TITLE, hidden: true })).toBeInTheDocument();
    await expectNoA11yViolations(drawer);

    await user.click(within(drawer).getByRole('button', { name: 'Voltar à execução' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(screen.getByRole('button', { name: 'Iniciar testes de interface' })).toBeVisible();
  });

  it('fecha pelo teclado (Esc) sem alterar o perfil', async () => {
    const { user } = setup({ profiles: ['engineering'] });

    await user.click(await screen.findByRole('button', { name: 'Ver o perfil Qualidade' }));
    await screen.findByRole('dialog', { name: 'Perfil Qualidade' });
    await user.keyboard('{Escape}');

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(readUsageProfiles().profiles).toEqual(['engineering']);
  });

  it('"Agora não" some com a sugestão desta tarefa e lembra disso, sem mexer no perfil', async () => {
    const { user, view } = setup({ profiles: ['engineering'] });

    await user.click(await screen.findByRole('button', { name: 'Agora não' }));

    expect(view.container.querySelector('section')).toBeNull();
    expect(isProfileSuggestionDismissed(PROJECT, BRANCH)).toBe(true);
    expect(readUsageProfiles().profiles).toEqual(['engineering']);

    cleanup();
    const again = setup({ profiles: ['engineering'] });
    await waitFor(() => expect(again.calls).toHaveLength(1));
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(again.view.container.querySelector('section')).toBeNull();
  });
});

describe('etapas dos testes de interface', () => {
  it('sem avaliação, mostra só a leitura da worktree como feita e o resto como não iniciado, mais o que o Spock não faz', async () => {
    const { user } = setup({ profiles: ['quality'] });

    await user.click(await screen.findByRole('button', { name: 'Ver as etapas' }));
    const drawer = await screen.findByRole('dialog', { name: 'Testes de interface (Playwright)' });
    const steps = await within(drawer).findByRole('list', { name: 'Etapas dos testes de interface' });

    const items = within(steps).getAllByRole('listitem');
    expect(items.map((item) => item.textContent)).toEqual([
      expect.stringMatching(/^1\. Preparação.*Concluída/),
      expect.stringMatching(/^2\. Fluxo alterado.*Concluída/),
      expect.stringMatching(/^3\. Cenários.*Concluída/),
      expect.stringMatching(/^4\. Execução dos testes.*Ainda não iniciada/),
      expect.stringMatching(/^5\. Evidências.*Ainda não iniciada/),
      expect.stringMatching(/^6\. Consolidação do resultado.*Ainda não iniciada/),
      expect.stringMatching(/^7\. Publicação no Jira.*Ainda não iniciada/)
    ]);
    expect(within(drawer).getByText(/só envia depois da sua confirmação/)).toBeVisible();
    // Limite dito como limite, não como etapa.
    const limits = within(drawer).getByRole('region', { name: 'O que o Spock não faz' });
    expect(within(limits).getByText(/não sobe a aplicação nem instala dependências/)).toBeVisible();
    expect(within(steps).queryByText(/Subir a aplicação/i)).not.toBeInTheDocument();
    await expectNoA11yViolations(drawer);
  });

  it('com a avaliação da tarefa, lê o estado gravado pelo motor: execução, evidências e relatório', async () => {
    rememberHandoffAssessment(PROJECT, BRANCH, assessmentFixture.assessment.id);
    const finished = {
      assessment: {
        ...assessmentFixture.assessment,
        stages: assessmentFixture.assessment.stages.map((stage) =>
          ['execution', 'report'].includes(stage.name) ? { ...stage, state: 'done' } : stage
        )
      },
      credentials: assessmentFixture.credentials
    };
    const respond: Respond = (method, params) =>
      method === 'quality.assessment.detail' ? finished : engineWith()(method, params);
    const { user, calls } = setup({ profiles: ['quality'], respond });

    await user.click(await screen.findByRole('button', { name: 'Ver as etapas' }));
    const drawer = await screen.findByRole('dialog', { name: 'Testes de interface (Playwright)' });
    const steps = await within(drawer).findByRole('list', { name: 'Etapas dos testes de interface' });

    const [, , , execution, evidence, report, jira] = within(steps).getAllByRole('listitem');
    expect(execution).toHaveTextContent(/Concluída.*1 cenário passou, 0 falharam, 0 bloqueados/);
    expect(evidence).toHaveTextContent(/Concluída.*1 evidência gravada/);
    expect(report).toHaveTextContent(/Concluída.*O relatório da última execução está pronto/);
    expect(jira).toHaveTextContent(/Ainda não iniciada.*Disponível/);
    expect(calls.map((call) => call.method)).toEqual(
      expect.arrayContaining([
        'quality.assessment.detail',
        'quality.assessment.execution',
        'quality.publication.targets',
        'quality.publication.list'
      ])
    );
  });

  it('sem Jira conectado com escrita, o Jira aparece como indisponível, e nada é publicado', async () => {
    const respond: Respond = (method, params) =>
      method === 'quality.publication.targets'
        ? {
            targets: targetsFixture.targets.map((target) => ({
              ...target,
              writable: false,
              reason: 'O token é só de leitura.'
            }))
          }
        : engineWith()(method, params);
    const { user, calls } = setup({ profiles: ['quality'], respond });

    await user.click(await screen.findByRole('button', { name: 'Ver as etapas' }));
    const drawer = await screen.findByRole('dialog', { name: 'Testes de interface (Playwright)' });
    const steps = await within(drawer).findByRole('list', { name: 'Etapas dos testes de interface' });

    expect(within(steps).getAllByRole('listitem').at(-1)).toHaveTextContent(/Indisponível.*O token é só de leitura\./);
    expect(
      calls.some(
        (call) => call.method.startsWith('quality.publication.') && call.method !== 'quality.publication.targets'
      )
    ).toBe(false);
  });

  it('se a conexão com o Jira não puder ser consultada, diz que não deu para conferir', async () => {
    const respond: Respond = (method, params) => {
      if (method === 'quality.publication.targets') throw new EngineError('JIRA_DOWN', 'sem resposta');
      return engineWith()(method, params);
    };
    const { user } = setup({ profiles: ['quality'], respond });

    await user.click(await screen.findByRole('button', { name: 'Ver as etapas' }));
    const steps = await screen.findByRole('list', { name: 'Etapas dos testes de interface' });

    expect(within(steps).getAllByRole('listitem').at(-1)).toHaveTextContent(/Não deu para conferir/);
  });
});
