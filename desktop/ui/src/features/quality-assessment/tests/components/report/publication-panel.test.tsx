import confirmFixture from '@contracts/fixtures/golden/quality-publication-confirm.json';
import previewFixture from '@contracts/fixtures/golden/quality-publication-preview.json';
import targetsFixture from '@contracts/fixtures/golden/quality-publication-targets.json';
import executionFixture from '@contracts/fixtures/golden/quality-assessment-execution.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { PublicationPanel } from '../../../components/report/publication-panel';

type Call = { method: string; params: Record<string, unknown> };

const SHOT = 'evidence/login/03-screenshot.png';

/** O resultado de uma avaliação com um cenário que passou e outro que falhou, com uma imagem da tela. */
function executionWithFailure() {
  const execution = structuredClone(executionFixture.execution);
  const home = execution.scenarios[0]!;
  const scenarios: unknown[] = execution.scenarios;
  scenarios.push({
    ...structuredClone(home),
    scenarioId: 'login',
    title: 'Entrar',
    state: 'failed',
    code: 'ASSESSMENT_EXPECTATION_NOT_MET',
    reason: 'O texto não apareceu.',
    evidence: [{ ...home.evidence[0]!, id: 'login-03', kind: 'screenshot', file: SHOT, stepIndex: 2 }]
  });
  return execution;
}

interface Fake {
  targets?: unknown[];
  confirm?: unknown;
  confirmFails?: EngineError;
  history?: unknown[];
}

/** Um motor de mentira só no transporte: as respostas são as que o motor de verdade devolveu no teste de contrato. */
function clientFor({
  targets = targetsFixture.targets,
  confirm = confirmFixture,
  confirmFails,
  history = []
}: Fake = {}) {
  const calls: Call[] = [];
  const state = { history: [...history] };
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      switch (method) {
        case 'quality.publication.targets':
          return schema.parse({ targets });
        case 'quality.assessment.execution':
          return schema.parse({ execution: executionWithFailure(), paused: false });
        case 'quality.publication.list':
          return schema.parse({ publications: state.history });
        case 'quality.publication.preview':
          return schema.parse(previewFixture);
        case 'quality.publication.confirm':
          if (confirmFails) throw confirmFails;
          state.history = [(confirm as { publication: unknown }).publication];
          return schema.parse(confirm);
        default:
          throw new Error(method);
      }
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return { client, calls };
}

const renderPanel = (client: EngineClient) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <PublicationPanel client={client} projectId="p-000000000001" assessmentId="asm-000000000000" />
      </MemoryRouter>
    </AppProviders>
  );

async function fillAndPreview(user: ReturnType<typeof userEvent.setup>) {
  await user.type(await screen.findByLabelText('Tarefa que recebe o comentário'), 'APP-12');
  await user.click(screen.getByRole('checkbox', { name: /Entrar \(Falhou\)/ }));
  await user.click(screen.getByRole('button', { name: 'Ver a prévia' }));
  return screen.findByRole('region', { name: 'Prévia do que será enviado' });
}

describe('Qualidade · Publicar no Jira', () => {
  it('só monta a prévia ao pedir, mostra o texto exato e nada sai antes da confirmação', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderPanel(client);

    const preview = await fillAndPreview(user);

    expect(within(preview).getByText('Prévia, nada foi enviado')).toBeVisible();
    expect(within(preview).getByText('[QA] Entrar')).toBeVisible();
    expect(within(preview).getByText(/Resultado: 1 passaram, 1 falharam/)).toBeVisible();
    expect(calls.find((call) => call.method === 'quality.publication.preview')?.params).toMatchObject({
      integrationId: targetsFixture.targets[0]!.integrationId,
      taskKey: 'APP-12',
      summary: true,
      defectScenarioIds: ['login'],
      issueType: 'Bug',
      imageFiles: []
    });
    expect(calls.map((call) => call.method)).not.toContain('quality.publication.confirm');
    await expectNoA11yViolations(document.body);
  });

  it('confirmar envia a impressão da prévia vista e mostra a chave que o Jira devolveu', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderPanel(client);
    await fillAndPreview(user);

    await user.click(screen.getByRole('button', { name: 'Confirmar e publicar no Jira' }));

    const result = await screen.findByRole('region', { name: 'Resultado da publicação' });
    expect(within(result).getByText('Publicada')).toBeVisible();
    expect(within(result).getByText('APP-101')).toBeVisible();
    expect(calls.filter((call) => call.method === 'quality.publication.confirm')).toHaveLength(1);
    expect(calls.find((call) => call.method === 'quality.publication.confirm')?.params).toMatchObject({
      publicationId: previewFixture.publication.id,
      previewHash: previewFixture.publication.previewHash,
      confirm: true
    });
    expect(screen.queryByRole('button', { name: 'Confirmar e publicar no Jira' })).not.toBeInTheDocument();
    expect(await screen.findByText('Nenhuma publicação anterior desta avaliação.')).toBeVisible();
  });

  it('mexer na escolha depois da prévia a descarta: o que se vê é sempre o que seria enviado', async () => {
    const user = userEvent.setup();
    const { client } = clientFor();
    renderPanel(client);
    await fillAndPreview(user);

    await user.click(screen.getByRole('checkbox', { name: /Entrar \(Falhou\)/ }));

    expect(screen.queryByRole('region', { name: 'Prévia do que será enviado' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Confirmar e publicar no Jira' })).not.toBeInTheDocument();
  });

  it('descartar a prévia não envia nada', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderPanel(client);
    await fillAndPreview(user);

    await user.click(screen.getByRole('button', { name: 'Descartar a prévia' }));

    expect(screen.queryByRole('region', { name: 'Prévia do que será enviado' })).not.toBeInTheDocument();
    expect(calls.map((call) => call.method)).not.toContain('quality.publication.confirm');
  });

  it('imagem só vai se a pessoa marcar, e só entre as que o resultado registrou', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderPanel(client);

    const image = await screen.findByRole('checkbox', { name: /Entrar, depois do passo 3/ });
    expect(image).not.toBeChecked();
    await user.click(image);
    await user.type(screen.getByLabelText('Tarefa que recebe o comentário'), 'APP-12');
    await user.click(screen.getByRole('button', { name: 'Ver a prévia' }));

    await screen.findByRole('region', { name: 'Prévia do que será enviado' });
    expect(calls.find((call) => call.method === 'quality.publication.preview')?.params).toMatchObject({
      imageFiles: [SHOT]
    });
  });

  it('sem a chave da tarefa não pede a prévia e diz o que falta', async () => {
    const { client } = clientFor();
    renderPanel(client);

    expect(await screen.findByText(/Informe a chave da tarefa/)).toBeVisible();
    expect(screen.getByRole('button', { name: 'Ver a prévia' })).toBeDisabled();
  });

  it('um Jira que não escreve diz o motivo e não deixa pedir a prévia', async () => {
    const reason = 'O login pela conta Atlassian só lê. Para publicar, use um token com o escopo write:jira-work.';
    const targets = [{ ...targetsFixture.targets[0]!, writable: false, reason, accessMode: 'oauth' }];
    const { client, calls } = clientFor({ targets });
    renderPanel(client);

    expect(await screen.findByText(reason)).toBeVisible();
    expect(screen.getByRole('button', { name: 'Ver a prévia' })).toBeDisabled();
    expect(screen.getByRole('checkbox', { name: /Entrar \(Falhou\)/ })).toBeDisabled();
    expect(calls.map((call) => call.method)).not.toContain('quality.publication.preview');
    await expectNoA11yViolations(document.body);
  });

  it('sem Jira vinculado, manda vincular em Serviços e não finge que publica', async () => {
    const { client } = clientFor({ targets: [] });
    renderPanel(client);

    expect(await screen.findByText('Nenhum Jira vinculado')).toBeVisible();
    expect(screen.getByRole('link', { name: 'Abrir Conexões › Serviços' })).toHaveAttribute('href', '/integracoes');
    expect(screen.queryByRole('button', { name: 'Ver a prévia' })).not.toBeInTheDocument();
  });

  it('quando o Jira recusa, a publicação volta com o motivo e o texto que ia sair continua na tela', async () => {
    const failed = structuredClone(confirmFixture) as unknown as {
      publication: { state: string; code: string; message: string; items: { state: string }[] };
    };
    failed.publication.state = 'failed';
    failed.publication.code = 'INTEGRATION_FORBIDDEN';
    failed.publication.message = 'O Jira não deixou escrever. Confira se o token tem o escopo write:jira-work.';
    failed.publication.items[0]!.state = 'failed';
    failed.publication.items[1]!.state = 'not_sent';
    const user = userEvent.setup();
    const { client } = clientFor({ confirm: failed });
    renderPanel(client);
    await fillAndPreview(user);

    await user.click(screen.getByRole('button', { name: 'Confirmar e publicar no Jira' }));

    const result = await screen.findByRole('region', { name: 'Resultado da publicação' });
    expect(within(result).getByText('Não publicada')).toBeVisible();
    expect(within(result).getByText(/escopo write:jira-work/)).toBeVisible();
    expect(within(result).getByText('[QA] Entrar')).toBeVisible();
    expect(within(result).getByText('Não foi enviado')).toBeVisible();
  });

  it('se o motor recusa a confirmação, diz o motivo, descarta a prévia e exige outra', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({
      confirmFails: new EngineError(
        'PUBLICATION_PREVIEW_CHANGED',
        'O resultado mudou depois da prévia. Nada foi enviado.'
      )
    });
    renderPanel(client);
    await fillAndPreview(user);

    await user.click(screen.getByRole('button', { name: 'Confirmar e publicar no Jira' }));

    expect(await screen.findByText('O resultado mudou depois da prévia. Nada foi enviado.')).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Confirmar e publicar no Jira' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Ver a prévia' })).toBeEnabled();
  });

  it('o histórico lista o que foi publicado, com a chave e o endereço', async () => {
    const { client } = clientFor({ history: [confirmFixture.publication] });
    renderPanel(client);

    const history = await screen.findByRole('region', { name: 'Histórico de publicações' });
    expect(within(history).getByText('Publicada')).toBeVisible();
    expect(within(history).getByText('APP-101')).toBeVisible();
    expect(within(history).getAllByRole('button', { name: 'Abrir APP-101 no Jira' })).toHaveLength(1);
  });
});
