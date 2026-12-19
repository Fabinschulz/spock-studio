import planFixture from '@contracts/fixtures/security/plan.json';
import scanFixture from '@contracts/fixtures/security/scan.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';
import { chooseOption } from '@/test/choose-option';

import { SecurityPage } from '../security-page';
import { ProjectSelectionProvider } from '@/features/project-selection';

const loja = { projectId: 'p-000000000001', displayName: 'Loja', displayPath: '~\\Loja' };

const fixResult = {
  runId: 'run-sec-1',
  kind: 'security',
  outcome: 'completed',
  changes: [{ path: '.gitignore', op: 'update', status: 'applied' }],
  fixed: 4,
  remaining: 3,
  error: null
};

const snapshot = (runId: string, result: object) => ({
  runId,
  projectId: loja.projectId,
  kind: 'security',
  state: 'completed',
  lastSeq: 3,
  events: [],
  result
});

/** O motor responde já com a execução terminada: a tela não depende da ordem dos eventos. */
function fakeEngine(report: object = scanFixture) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params: params as Record<string, unknown> });
      const runId = (params as { runId?: string }).runId;
      const reply: Record<string, unknown> = {
        'security.scan': report,
        'security.plan': planFixture,
        'security.fix': { runId: 'run-sec-1' },
        'harness.revert': { runId: 'run-rev-1' },
        'run.snapshot': snapshot(runId ?? '', runId === 'run-sec-1' ? fixResult : { outcome: 'completed' })
      };
      return schema.parse(reply[method]);
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return { client, calls };
}

function renderPage(client: EngineClient, project: typeof loja | null = loja) {
  return render(
    <AppProviders>
      <ProjectSelectionProvider picker={{ pick: vi.fn() }}>
        <MemoryRouter>
          <SecurityPage client={client} project={project} />
        </MemoryRouter>
      </ProjectSelectionProvider>
    </AppProviders>
  );
}

const findRow = (location: RegExp) => screen.findByRole('button', { name: location });

describe('Segurança', () => {
  it('resume, agrupa por regra com a orientação uma vez só e não mostra valores', async () => {
    const { container } = renderPage(fakeEngine().client);

    const summary = await screen.findByRole('list', { name: 'Resumo da varredura' });
    expect(within(summary).getByRole('button', { name: 'Mostrar só os graves' })).toHaveTextContent('4');
    expect(within(summary).getByRole('button', { name: 'Mostrar só os de atenção' })).toHaveTextContent('3');
    expect(summary).toHaveTextContent(/Arquivos afetados\s*5\s*de 6 lidos/);
    expect(screen.getByText('7 achados')).toBeInTheDocument();

    const unprotected = screen.getByRole('list', { name: /Arquivo sensível fora do \.gitignore/ });
    expect(
      within(unprotected)
        .getAllByRole('button')
        .map((row) => row.textContent)
    ).toEqual([expect.stringContaining('.env'), expect.stringContaining('certs/ca.pem')]);
    expect(screen.getAllByText(/acrescenta o caminho ao \.gitignore/)).toHaveLength(1);
    expect(await findRow(/src\/config\.ts:2/)).toHaveTextContent('Precisa de você');
    expect(container).not.toHaveTextContent(/ghp_/);
    await expectNoA11yViolations(container);
  });

  it('os números de gravidade filtram, e o filtro em vigor sai pelo chip', async () => {
    renderPage(fakeEngine().client);

    await userEvent.click(await screen.findByRole('button', { name: 'Mostrar só os graves' }));
    expect(screen.getByRole('button', { name: 'Voltar a mostrar todos' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByText('4 de 7 achados')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /certs\/ca\.pem/ })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Remover filtro: Gravidade: Grave' }));
    expect(screen.getByText('7 achados')).toBeInTheDocument();
  });

  it('busca e filtros se somam; sem resultado, oferece limpar', async () => {
    renderPage(fakeEngine().client);

    await chooseOption(await screen.findByRole('combobox', { name: 'Quem resolve' }), /Precisa de você \(3\)/);
    expect(screen.getByText('3 de 7 achados')).toBeInTheDocument();
    await userEvent.type(screen.getByRole('searchbox', { name: 'Buscar nos achados' }), 'gitignore');

    expect(screen.getByText('Nenhum achado com esses filtros')).toBeInTheDocument();
    const active = screen.getByRole('list', { name: 'Filtros em vigor' });
    expect(within(active).getByText('Busca: gitignore')).toBeInTheDocument();
    expect(within(active).getByText('Quem resolve: Precisa de você')).toBeInTheDocument();

    // Os dois "Limpar filtros" fazem o mesmo: o da barra e o do estado vazio.
    await userEvent.click(screen.getAllByRole('button', { name: 'Limpar filtros' }).at(-1) as HTMLElement);
    expect(screen.getByText('7 achados')).toBeInTheDocument();
  });

  it('o detalhe abre ao lado, navega entre os achados e o Esc devolve o foco à linha', async () => {
    const { container } = renderPage(fakeEngine().client);

    const row = await findRow(/src\/config\.ts:2/);
    await userEvent.click(row);
    const panel = screen.getByRole('complementary', { name: 'Detalhes do achado' });
    expect(row).toHaveAttribute('aria-current', 'true');
    expect(within(panel).getByRole('heading', { name: 'Possível credencial: token do GitHub' })).toBeInTheDocument();
    expect(within(panel).getByText('src/config.ts:2')).toBeInTheDocument();
    expect(within(panel).getByText('github-token')).toBeInTheDocument();
    expect(within(panel).getByText(/Troque a credencial no serviço de origem/)).toBeInTheDocument();
    expect(within(panel).getByText('5 de 7')).toBeInTheDocument();
    await expectNoA11yViolations(container);

    await userEvent.click(within(panel).getByRole('button', { name: 'Próximo item' }));
    expect(
      within(panel).getByRole('heading', { name: 'O Claude Code pode rodar qualquer comando sem perguntar' })
    ).toBeInTheDocument();

    within(panel).getByRole('button', { name: 'Item anterior' }).focus();
    await userEvent.keyboard('{Escape}');
    expect(screen.queryByRole('complementary', { name: 'Detalhes do achado' })).not.toBeInTheDocument();
    expect(await findRow(/^Atenção.*\.claude\/settings\.json/)).toHaveFocus();
  });

  it('a ação principal revisa a correção; aplica só depois de confirmar e varre de novo', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);

    await userEvent.click(await screen.findByRole('button', { name: 'Revisar correção (4)' }));
    const review = await screen.findByRole('region', { name: 'Revisar a correção' });
    expect(within(review).getByLabelText('Diferenças em .gitignore')).toHaveTextContent('+/.env');
    expect(review).toHaveTextContent('Corrige 4 achados mudando 2 arquivos');
    expect(engine.calls.some((call) => call.method === 'security.fix')).toBe(false);

    await userEvent.click(within(review).getByRole('button', { name: 'Aplicar correção' }));
    await userEvent.click(screen.getByRole('button', { name: 'Aplicar' }));

    expect(await screen.findByText('Correção aplicada')).toBeInTheDocument();
    expect(screen.getByText(/4 achados resolvidos; 3 continuam/)).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'security.fix')?.params).toEqual({
      projectId: loja.projectId,
      planId: planFixture.planId
    });
    expect(engine.calls.filter((call) => call.method === 'security.scan')).toHaveLength(2);
  });

  it('a correção pode ser desfeita, também com confirmação', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);

    await userEvent.click(await screen.findByRole('button', { name: 'Revisar correção (4)' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Aplicar correção' }));
    await userEvent.click(screen.getByRole('button', { name: 'Aplicar' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Desfazer correção' }));
    await userEvent.click(screen.getByRole('button', { name: 'Desfazer' }));

    expect(await screen.findByText('Correção desfeita')).toBeInTheDocument();
    expect(engine.calls.find((call) => call.method === 'harness.revert')?.params).toEqual({
      projectId: loja.projectId,
      runId: 'run-sec-1'
    });
  });

  it('sem achados, diz o que isso não garante e varrer de novo vira a ação principal', async () => {
    renderPage(fakeEngine({ ...scanFixture, findings: [] }).client);

    expect(await screen.findByText('Nenhum problema encontrado')).toBeInTheDocument();
    expect(screen.getByText(/Nada encontrado em 6 arquivos lidos/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Revisar correção/ })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Varrer de novo' })).toHaveClass('MuiButton-contained');
  });

  it('sem projeto aberto, pede para escolher um', async () => {
    const engine = fakeEngine();
    renderPage(engine.client, null);

    expect(await screen.findByRole('heading', { name: 'Segurança' })).toBeInTheDocument();
    expect(screen.getByText('Engenharia')).toBeVisible();
    expect(engine.calls).toHaveLength(0);
  });
});
