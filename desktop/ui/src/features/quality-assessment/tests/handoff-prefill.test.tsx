import assessmentFixture from '@contracts/fixtures/golden/quality-assessment.json';
import listFixture from '@contracts/fixtures/golden/quality-assessment-list.json';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { qaPrefillState, type QaPrefill } from '@/features/qa-handoff';
import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';

import { AssessmentsPage } from '../assessments-page';

const project = { projectId: 'p-000000000001', displayName: 'Svc', displayPath: '~\\Svc' };

const prefill: QaPrefill = {
  projectId: project.projectId,
  branch: 'spock/abc-1-pedidos',
  taskKey: 'ABC-1',
  kind: 'local',
  baseUrl: 'http://localhost:5173',
  draftPlan: null,
  scenarios: [{ title: 'Abrir /pedidos', executable: true }],
  credentialNotes: []
};

function clientFor() {
  const methods: string[] = [];
  const client: EngineClient = {
    async request(method, _params, schema) {
      methods.push(method);
      switch (method) {
        case 'quality.assessment.list':
          // Já existe uma avaliação: sem o "Abrir no QA", a tela abriria nela e não no formulário.
          return schema.parse({ assessments: listFixture.assessments });
        case 'quality.assessment.detail':
          return schema.parse({ assessment: assessmentFixture.assessment, credentials: assessmentFixture.credentials });
        case 'quality.assessment.map.get':
          return schema.parse({ map: null });
        default:
          throw new Error(method);
      }
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return { client, methods };
}

function renderPage(state?: unknown) {
  const engine = clientFor();
  render(
    <AppProviders>
      <MemoryRouter initialEntries={[{ pathname: '/qualidade/avaliacoes', state }]}>
        <AssessmentsPage client={engine.client} project={project} />
      </MemoryRouter>
    </AppProviders>
  );
  return { ...engine, user: userEvent.setup() };
}

describe('Avaliações do sistema com a passagem vinda de uma tarefa', () => {
  it('abre no formulário, com a avaliação da tarefa já preenchida acima do formulário manual', async () => {
    renderPage(qaPrefillState(prefill));

    expect(await screen.findByRole('heading', { name: 'Avaliação da tarefa ABC-1' })).toBeVisible();
    expect(screen.getByRole('form', { name: 'Nova avaliação' })).toBeVisible();
    expect(screen.getAllByLabelText('Endereço da aplicação')[0]).toHaveValue('http://localhost:5173');
  });

  it('sem a passagem, abre na avaliação mais recente como sempre abriu', async () => {
    const { methods } = renderPage();

    await waitFor(() => expect(methods).toContain('quality.assessment.detail'));
    expect(screen.queryByRole('heading', { name: /Avaliação da tarefa/ })).toBeNull();
  });

  it('ignora uma passagem de outro projeto', async () => {
    const { methods } = renderPage(qaPrefillState({ ...prefill, projectId: 'p-000000000999' }));

    await waitFor(() => expect(methods).toContain('quality.assessment.detail'));
    expect(screen.queryByRole('heading', { name: /Avaliação da tarefa/ })).toBeNull();
  });
});
