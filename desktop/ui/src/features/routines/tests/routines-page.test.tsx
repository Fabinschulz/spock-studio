import { ProjectSelectionProvider } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import type { RunEvent } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';

import { RoutinesPage } from '../routines-page';

const loja = { projectId: 'p-1', displayName: 'Loja', displayPath: '~\\Loja' };

const TEMPLATES = {
  templates: [
    {
      id: 'tpl-project-overview',
      name: 'Resumo do projeto',
      description: 'Perfil e Harness',
      steps: [
        { id: 'step-1', capabilityId: 'engineering.project_overview', input: {}, onFailure: 'stop', retryLimit: 0 },
        { id: 'step-2', capabilityId: 'engineering.harness_status', input: {}, onFailure: 'stop', retryLimit: 0 }
      ]
    },
    {
      id: 'tpl-project-report',
      name: 'Relatório do projeto',
      description: 'Relatório do período',
      steps: [{ id: 'step-1', capabilityId: 'management.report', input: {}, onFailure: 'stop', retryLimit: 0 }]
    }
  ]
};

const STEPS = {
  steps: [
    {
      capabilityId: 'engineering.project_overview',
      name: 'Resumo do projeto',
      description: '',
      domain: 'engineering',
      method: 'engineering.profile',
      operation: 'read'
    },
    {
      capabilityId: 'engineering.harness_status',
      name: 'Estado do Harness',
      description: '',
      domain: 'engineering',
      method: 'engineering.harness',
      operation: 'read'
    },
    {
      capabilityId: 'management.report',
      name: 'Relatório do projeto',
      description: '',
      domain: 'management',
      method: 'management.report',
      operation: 'read'
    }
  ]
};

const ROUTINE = {
  id: 'rtn-1',
  projectId: loja.projectId,
  name: 'Resumo do projeto',
  description: 'Perfil e Harness',
  trigger: 'manual' as const,
  enabled: true,
  version: 1,
  steps: TEMPLATES.templates[0]!.steps,
  createdAt: '2026-12-01T00:00:00Z',
  updatedAt: '2026-12-01T00:00:00Z'
};

function fakeEngine() {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const finished = false;
  const seq = 1;

  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params: params as Record<string, unknown> });
      const reply: Record<string, unknown> = {
        'routine.list': { routines: [] },
        'routine.templates': TEMPLATES,
        'routine.steps.catalog': STEPS,
        'routine.fromTemplate': { routine: ROUTINE },
        'routine.save': { routine: ROUTINE },
        'routine.run': { runId: 'run-routine-1' },
        'run.list': {
          runs: [],
          nextCursor: null,
          summary: { total: 0, running: 0, awaitingApproval: 0, completed: 0, failed: 0 }
        },
        'run.snapshot': {
          runId: 'run-routine-1',
          projectId: loja.projectId,
          kind: 'routine',
          state: finished ? 'completed' : 'running',
          lastSeq: seq,
          events: [],
          result: null
        }
      };
      return schema.parse(reply[method]);
    },
    async onEvent(_handler: (event: RunEvent) => void) {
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
          <RoutinesPage client={client} project={project} />
        </MemoryRouter>
      </ProjectSelectionProvider>
    </AppProviders>
  );
}

describe('RoutinesPage', () => {
  it('mostra modelos agrupados e passa no a11y', async () => {
    renderPage(fakeEngine().client);
    expect(await screen.findByRole('tab', { name: /Modelos/i })).toBeInTheDocument();
    expect(screen.getByText('Inteligência (Loja)')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Engenharia' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Gestão' })).toBeInTheDocument();
    expect(screen.getByRole('article', { name: 'Resumo do projeto' })).toHaveTextContent('Estado do Harness');
    await expectNoA11yViolations(document.body);
  });

  it('usa um modelo e abre a aba Minhas rotinas com o rascunho', async () => {
    const engine = fakeEngine();
    renderPage(engine.client);
    const card = await screen.findByRole('article', { name: 'Resumo do projeto' });
    await userEvent.click(within(card).getByRole('button', { name: 'Usar modelo' }));
    expect(await screen.findByRole('tab', { name: /Minhas rotinas/i })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('form', { name: 'Editar rotina' })).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: /Nome da rotina/i })).toHaveValue('Resumo do projeto');
    expect(engine.calls.some((call) => call.method === 'routine.fromTemplate')).toBe(true);
  });

  it('pede um projeto quando nenhum está aberto', () => {
    renderPage(fakeEngine().client, null);
    expect(screen.getByRole('heading', { name: 'Rotinas' })).toBeInTheDocument();
  });
});
