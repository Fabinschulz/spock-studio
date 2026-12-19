import assessmentFixture from '@contracts/fixtures/golden/quality-assessment.json';
import listFixture from '@contracts/fixtures/golden/quality-assessment-list.json';
import accessibilityFixture from '@contracts/fixtures/golden/quality-assessment-accessibility.json';
import frameFixture from '@contracts/fixtures/golden/quality-assessment-frame.json';
import executionFixture from '@contracts/fixtures/golden/quality-assessment-execution.json';
import proposalRejectedFixture from '@contracts/fixtures/golden/quality-assessment-plan-proposal-rejected.json';
import proposalFixture from '@contracts/fixtures/golden/quality-assessment-plan-proposal.json';
import planRejectedFixture from '@contracts/fixtures/golden/quality-assessment-plan-rejected.json';
import planFixture from '@contracts/fixtures/golden/quality-assessment-plan.json';
import regressionFixture from '@contracts/fixtures/golden/quality-assessment-regression.json';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import type { StoredPlan } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { AssessmentsPage } from '../assessments-page';

const project = { projectId: 'p-000000000001', displayName: 'Svc', displayPath: '~\\Svc' };
const ID = assessmentFixture.assessment.id;
const HASH = planFixture.plan.hash;

type Call = { method: string; params: Record<string, unknown> };
type Stored = StoredPlan | null;

interface Fake {
  stored?: Stored;
  proposal?: unknown;
  /** O que o motor responde ao salvar; sem isso, aceita e devolve uma impressão nova. */
  submit?: unknown;
  runFails?: { code: string; message: string };
  regressionFails?: { code: string; message: string };
  /** A sugestão de regressão que o motor devolve; sem isso, a do teste de contrato. */
  regression?: unknown;
  /** A execução que a aba Execução lê; sem isso, a gravada pelo teste de execução. */
  execution?: unknown;
  /** O quadro que o motor tem na memória; sem isso, nenhum. */
  frame?: unknown;
  /** Os quadros que o motor guarda, do mais antigo ao mais novo; o pedido com `afterSeq` devolve o próximo. Tem precedência sobre `frame`. */
  frames?: { seq: number; [key: string]: unknown }[];
  /** A pessoa pausou a execução em curso. */
  paused?: boolean;
  credentials?: boolean;
  /** As versões que o motor já guardou do plano aprovado; sem isso, nenhuma. */
  versions?: unknown[];
  /** O motor não entrega a imagem de evidência (apagada ou alterada no disco). */
  evidenceImageFails?: boolean;
  /** O motor cobre o texto "SEGREDO" no comentário, como faria com o valor da credencial de teste. */
  commentsRedact?: boolean;
  /** O ambiente da avaliação não é local: o pacote exige o aviso confirmado. */
  packageNonLocal?: boolean;
  /** Arquivos que o motor deixaria fora do pacote. */
  packageOmitted?: { file: string; reason: string }[];
  packageFails?: boolean;
}

const withWrites = (): StoredPlan => ({
  ...planFixture.plan,
  plan: {
    ...planFixture.plan.plan,
    scenarios: [{ ...planFixture.plan.plan.scenarios[0]!, writes: [{ method: 'POST', path: '/api/pedidos' }] }]
  }
});

const withSecret = (): StoredPlan => ({
  ...planFixture.plan,
  plan: {
    ...planFixture.plan.plan,
    scenarios: [
      {
        ...planFixture.plan.plan.scenarios[0]!,
        steps: [
          ...planFixture.plan.plan.scenarios[0]!.steps,
          {
            kind: 'fill',
            target: { by: 'label', value: 'Senha' },
            text: null,
            secret: 'password',
            path: null,
            method: null,
            status: null
          }
        ]
      }
    ]
  }
});

/** Cenário de API: chamada com a credencial no corpo e forma esperada, mais um passo de espera para poder editar. */
const withApiStep = (): StoredPlan => ({
  ...planFixture.plan,
  plan: {
    ...planFixture.plan.plan,
    scenarios: [
      {
        ...planFixture.plan.plan.scenarios[0]!,
        writes: [{ method: 'POST', path: '/api/entrar' }],
        steps: [
          {
            kind: 'request',
            target: null,
            text: null,
            secret: null,
            path: '/api/entrar',
            method: 'POST',
            status: 200,
            body: '{"usuario":"{{username}}","senha":"{{password}}"}',
            shape: [{ path: 'token', type: 'string' }]
          },
          { kind: 'wait_text', target: null, text: 'ok', secret: null, path: null, method: null, status: null }
        ]
      }
    ]
  }
});

/** Um motor de mentira só no transporte: as respostas são as que o motor de verdade devolveu no teste de contrato. */
function clientFor({
  stored = null,
  proposal = null,
  submit,
  runFails,
  regressionFails,
  regression = regressionFixture,
  execution,
  frame = null,
  frames,
  paused = false,
  credentials = false,
  versions = [],
  evidenceImageFails = false,
  commentsRedact = false,
  packageNonLocal = false,
  packageOmitted = [],
  packageFails = false
}: Fake = {}) {
  const calls: Call[] = [];
  const state = {
    stored,
    ran: false,
    version: 0,
    paused,
    savedAt: 0,
    comments: [] as { scenarioId: string; stepIndex: number; text: string; at: string }[]
  };
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      switch (method) {
        case 'quality.assessment.list':
          return schema.parse({ assessments: listFixture.assessments });
        case 'quality.assessment.detail':
          return schema.parse({
            assessment: assessmentFixture.assessment,
            credentials: credentials ? assessmentFixture.credentials : { provided: false, expiresAt: null }
          });
        case 'quality.assessment.map.get':
          return schema.parse({ map: null });
        case 'quality.assessment.plan.get':
          return schema.parse({ plan: state.stored, versions });
        case 'quality.assessment.plan.proposal':
          return schema.parse({ proposal });
        case 'quality.assessment.plan.set': {
          if (submit) return schema.parse(submit);
          state.version += 1;
          state.stored = {
            hash: `${state.version}`.padStart(64, 'f'),
            at: planFixture.plan.at,
            plan: params.plan as StoredPlan['plan']
          };
          return schema.parse({ accepted: true, plan: state.stored, problems: [] });
        }
        case 'quality.assessment.regression':
          if (regressionFails) throw new EngineError(regressionFails.code, regressionFails.message);
          return schema.parse(regression);
        case 'quality.assessment.run':
          if (runFails) throw new EngineError(runFails.code, runFails.message);
          state.ran = true;
          return schema.parse({ runId: 'run-1' });
        case 'quality.assessment.execution':
          return schema.parse({
            execution: execution ?? (state.ran ? executionFixture.execution : null),
            paused: state.paused
          });
        case 'quality.assessment.evidence.image':
          if (evidenceImageFails)
            throw new EngineError('ASSESSMENT_EVIDENCE_NOT_FOUND', 'A imagem não está mais no disco.');
          return schema.parse({ mime: 'image/png', sha256: 'a'.repeat(64), data: 'iVBORw0KGgo=' });
        case 'quality.assessment.evidence.comments':
          return schema.parse({ comments: state.comments });
        case 'quality.assessment.evidence.comment.set': {
          const text = String(params.text ?? '').trim();
          const redacted = commentsRedact && text.includes('SEGREDO');
          const kept = state.comments.filter(
            (item) => item.scenarioId !== params.scenarioId || item.stepIndex !== params.stepIndex
          );
          state.savedAt += 1;
          state.comments = text
            ? [
                ...kept,
                {
                  scenarioId: String(params.scenarioId),
                  stepIndex: Number(params.stepIndex),
                  text: text.replace('SEGREDO', '[segredo omitido]'),
                  at: `2026-12-13T10:00:0${state.savedAt}+00:00`
                }
              ]
            : kept;
          return schema.parse({ comments: state.comments, redacted });
        }
        case 'quality.assessment.package.preview':
          return schema.parse({
            package: {
              environmentKind: packageNonLocal ? 'staging' : 'local',
              nonLocal: packageNonLocal,
              files: 5,
              images: 1,
              comments: state.comments.length,
              bytes: 4200,
              folder: 'C:\\Users\\pessoa\\Downloads',
              omitted: packageOmitted
            }
          });
        case 'quality.assessment.package.export':
          if (packageFails) throw new EngineError('PACKAGE_DOWNLOADS_UNAVAILABLE', 'Não achei a pasta Downloads.');
          if (packageNonLocal && params.acknowledgeNonLocal !== true)
            throw new EngineError('PACKAGE_NEEDS_ACKNOWLEDGEMENT', 'Confirme o aviso.');
          return schema.parse({
            package: {
              fileName: 'spock-avaliacao-asm-1-20261213-1000.zip',
              path: 'C:\\Users\\pessoa\\Downloads\\spock-avaliacao-asm-1-20261213-1000.zip',
              bytes: 4300,
              sha256: 'b'.repeat(64),
              files: 5,
              nonLocal: packageNonLocal,
              omitted: []
            }
          });
        case 'quality.assessment.pause':
          state.paused = params.paused === true;
          return schema.parse({ paused: state.paused });
        case 'quality.assessment.frame': {
          // Como o motor: o próximo quadro depois de `afterSeq`, ou o mais novo quando não há `afterSeq`.
          const held = frames ?? (frame ? [frame as { seq: number }] : []);
          const after = typeof params.afterSeq === 'number' ? params.afterSeq : null;
          const next = after === null ? held.at(-1) : held.find((item) => item.seq > after);
          return schema.parse({ frame: next ?? null });
        }
        case 'run.snapshot':
          return schema.parse({
            runId: 'run-1',
            projectId: project.projectId,
            kind: 'assessment',
            state: 'completed',
            lastSeq: 0,
            events: [],
            result: null
          });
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

const renderPage = (client: EngineClient) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <AssessmentsPage client={client} project={project} />
      </MemoryRouter>
    </AppProviders>
  );

const methods = (calls: Call[]) => calls.map((call) => call.method);

async function openPlanTab(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole('tab', { name: 'Plano' }));
  return screen.findByRole('tabpanel');
}

describe('Qualidade · Plano de testes', () => {
  it('sem plano guardado nem gravado pelo agente, diz como o agente grava e que gravar não executa nada', async () => {
    const user = userEvent.setup();
    const { client } = clientFor();
    renderPage(client);

    const panel = await openPlanTab(user);

    expect(await within(panel).findByText(/Nenhum plano gravado no projeto/)).toBeVisible();
    expect(within(panel).getAllByText('spock_assessment_plan_prepare').length).toBeGreaterThan(0);
    expect(within(panel).getByText(/Gravar o plano não executa nada/)).toBeVisible();
    expect(within(panel).queryByRole('region', { name: 'Aprovar e executar' })).not.toBeInTheDocument();
  });

  it('o acompanhamento ao vivo vem marcado no ambiente local e sai do pedido quando a pessoa desmarca', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ stored: planFixture.plan });
    renderPage(client);

    const panel = await openPlanTab(user);
    const approval = await within(panel).findByRole('region', { name: 'Aprovar e executar' });
    const live = within(approval).getByRole('checkbox', { name: /Acompanhar a página ao vivo/ });
    expect(live).toBeChecked();
    expect(within(approval).getByText(/Só na memória/)).toBeVisible();

    await user.click(live);
    await user.click(within(approval).getByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    await user.click(within(approval).getByRole('button', { name: 'Executar o plano aprovado' }));

    await screen.findByRole('region', { name: 'Resultado' });
    expect(calls.find((call) => call.method === 'quality.assessment.run')?.params).not.toHaveProperty('liveView');
  });

  it('na execução ao vivo mostra o quadro da página e, na falta dele, que está esperando o primeiro', async () => {
    const user = userEvent.setup();
    const running = { ...executionFixture.execution, state: 'running', finishedAt: null };
    const { client } = clientFor({ stored: planFixture.plan, execution: running });
    renderPage(client);

    const panel = await openPlanTab(user);
    const approval = await within(panel).findByRole('region', { name: 'Aprovar e executar' });
    await user.click(within(approval).getByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    await user.click(within(approval).getByRole('button', { name: 'Executar o plano aprovado' }));

    const live = await screen.findByRole('region', { name: 'Navegador ao vivo' });
    expect(within(live).getByText('Aguardando o primeiro quadro da página…')).toBeVisible();
    expect(within(live).getByText('Ao vivo')).toBeVisible();
  });

  it('mostra o último quadro depois que a execução terminou, com o passo e a garantia de que não é gravado', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ stored: planFixture.plan, frame: frameFixture.frame });
    renderPage(client);

    const panel = await openPlanTab(user);
    const approval = await within(panel).findByRole('region', { name: 'Aprovar e executar' });
    await user.click(within(approval).getByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    await user.click(within(approval).getByRole('button', { name: 'Executar o plano aprovado' }));

    const live = await screen.findByRole('region', { name: 'Navegador ao vivo' });
    const image = await within(live).findByRole('img', { name: /depois do passo 3 do cenário home/ });
    expect(image).toHaveAttribute('src', expect.stringMatching(/^data:image\/jpeg;base64,/));
    expect(within(live).getByText('Último quadro')).toBeVisible();
    expect(within(live).getByText(/nada disso é gravado nem entra no relatório/)).toBeVisible();
    await expectNoA11yViolations(document.body);
  });

  const withScreenshot = () => {
    const scenario = executionFixture.execution.scenarios[0]!;
    return {
      ...executionFixture.execution,
      scenarios: [
        {
          ...scenario,
          evidence: [
            ...scenario.evidence,
            {
              id: 'home-01-img',
              kind: 'screenshot',
              file: 'evidence/home/01-screenshot.png',
              sha256: 'a'.repeat(64),
              bytes: 1200,
              stepIndex: 0,
              at: scenario.evidence[0]!.at
            }
          ]
        }
      ]
    };
  };

  async function runPlan(user: ReturnType<typeof userEvent.setup>) {
    const panel = await openPlanTab(user);
    const approval = await within(panel).findByRole('region', { name: 'Aprovar e executar' });
    await user.click(within(approval).getByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    await user.click(within(approval).getByRole('button', { name: 'Executar o plano aprovado' }));
  }

  it('a central de evidências mostra a imagem do passo ao lado do registro do passo a passo', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ stored: planFixture.plan, execution: withScreenshot() });
    renderPage(client);

    await runPlan(user);

    const center = await screen.findByRole('region', { name: 'Evidências' });
    const image = await within(center).findByRole('img', { name: /A página depois do passo 1 do cenário/ });
    expect(image).toHaveAttribute('src', expect.stringMatching(/^data:image\/png;base64,/));
    expect(calls.filter((call) => call.method === 'quality.assessment.evidence.image').at(-1)?.params).toEqual(
      expect.objectContaining({ file: 'evidence/home/01-screenshot.png' })
    );
    const log = within(center).getByRole('complementary', { name: 'Registro do passo a passo' });
    expect(within(log).getAllByRole('listitem')).toHaveLength(2);
    expect(within(log).getByRole('button', { name: /2\. Esperar ver um elemento/ })).toBeVisible();
    await expectNoA11yViolations(document.body);
  });

  it('um passo sem imagem própria mostra a tela do passo anterior e diz isso', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ stored: planFixture.plan, execution: withScreenshot() });
    renderPage(client);
    await runPlan(user);

    const center = await screen.findByRole('region', { name: 'Evidências' });
    // Tudo deu certo: abre no último passo, que não mudou a tela, e o anterior é o que tem a imagem própria.
    expect(await within(center).findByText(/Mesma tela do passo 1: o passo 2 não a mudou/)).toBeVisible();
    expect(within(center).getByText('Passo 2 de 2')).toBeVisible();

    await user.click(within(center).getByRole('button', { name: 'Passo anterior' }));

    expect(await within(center).findByText(/^Passo 1 · impressão/)).toBeVisible();
    expect(within(center).getByText('Passo 1 de 2')).toBeVisible();
  });

  it('cenário sem imagem diz por que e mantém o registro', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ stored: planFixture.plan });
    renderPage(client);
    await runPlan(user);

    const center = await screen.findByRole('region', { name: 'Evidências' });
    expect(within(center).getByText(/não deixou imagem da tela/)).toBeVisible();
    expect(within(center).getByRole('complementary', { name: 'Registro do passo a passo' })).toBeVisible();
  });

  it('uma imagem que o motor não entrega vira aviso, sem derrubar a tela', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ stored: planFixture.plan, execution: withScreenshot(), evidenceImageFails: true });
    renderPage(client);
    await runPlan(user);

    const center = await screen.findByRole('region', { name: 'Evidências' });
    expect(await within(center).findByText(/não confere com a impressão registrada/)).toBeVisible();
    expect(within(center).getByRole('complementary', { name: 'Registro do passo a passo' })).toBeVisible();
  });

  it('o comentário de um passo grava, mostra o que foi gravado e sai com Remover', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ stored: planFixture.plan, execution: withScreenshot() });
    renderPage(client);
    await runPlan(user);
    const center = await screen.findByRole('region', { name: 'Evidências' });

    await user.type(
      await within(center).findByRole('textbox', { name: 'Comentário sobre o passo 2' }),
      'O título veio certo.'
    );
    await user.click(within(center).getByRole('button', { name: 'Salvar comentário' }));

    expect(await within(center).findByText('Comentário gravado.')).toBeVisible();
    expect(calls.filter((call) => call.method === 'quality.assessment.evidence.comment.set').at(-1)?.params).toEqual(
      expect.objectContaining({ stepIndex: 1, text: 'O título veio certo.' })
    );
    expect(within(center).getByRole('textbox', { name: 'Comentário sobre o passo 2' })).toHaveValue(
      'O título veio certo.'
    );

    // Cada passo tem o seu: o passo 1 não herda o texto do passo 2.
    await user.click(within(center).getByRole('button', { name: 'Passo anterior' }));
    expect(await within(center).findByRole('textbox', { name: 'Comentário sobre o passo 1' })).toHaveValue('');
    await user.click(within(center).getByRole('button', { name: 'Próximo passo' }));
    await user.click(await within(center).findByRole('button', { name: 'Remover comentário' }));

    expect(await within(center).findByText('Comentário removido.')).toBeVisible();
    expect(within(center).getByRole('textbox', { name: 'Comentário sobre o passo 2' })).toHaveValue('');
    expect(within(center).queryByRole('button', { name: 'Remover comentário' })).toBeNull();
  });

  it('um comentário com o valor da credencial volta coberto, e a tela diz isso', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ stored: planFixture.plan, execution: withScreenshot(), commentsRedact: true });
    renderPage(client);
    await runPlan(user);
    const center = await screen.findByRole('region', { name: 'Evidências' });

    await user.type(
      await within(center).findByRole('textbox', { name: 'Comentário sobre o passo 2' }),
      'Entrei com SEGREDO'
    );
    await user.click(within(center).getByRole('button', { name: 'Salvar comentário' }));

    expect(await within(center).findByText(/foi coberto/)).toBeVisible();
    expect(within(center).getByRole('textbox', { name: 'Comentário sobre o passo 2' })).toHaveValue(
      'Entrei com [segredo omitido]'
    );
  });

  it('um comentário grande demais não pode ser salvo', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ stored: planFixture.plan, execution: withScreenshot() });
    renderPage(client);
    await runPlan(user);
    const center = await screen.findByRole('region', { name: 'Evidências' });

    fireEvent.change(await within(center).findByRole('textbox', { name: 'Comentário sobre o passo 2' }), {
      target: { value: 'a'.repeat(1001) }
    });

    expect(within(center).getByText(/passa de 1000 caracteres/)).toBeVisible();
    expect(within(center).getByRole('button', { name: 'Salvar comentário' })).toBeDisabled();
  });

  it('o pacote diz o que leva e para onde vai, e salva em Downloads', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ stored: planFixture.plan, execution: withScreenshot() });
    renderPage(client);
    await runPlan(user);

    const card = await screen.findByRole('region', { name: 'Pacote para levar' });
    expect(
      await within(card).findByText(/Vai para C:\\Users\\pessoa\\Downloads; nada é enviado a lugar nenhum/)
    ).toBeVisible();
    expect(within(card).queryByRole('checkbox')).toBeNull();
    await user.click(within(card).getByRole('button', { name: 'Salvar pacote em Downloads' }));

    expect(await within(card).findByText(/Pacote salvo: spock-avaliacao-asm-1-20261213-1000\.zip/)).toBeVisible();
    expect(within(card).getByText(/Downloads\\spock-avaliacao-asm-1-20261213-1000\.zip/)).toBeVisible();
    expect(calls.filter((call) => call.method === 'quality.assessment.package.export').at(-1)?.params).toEqual(
      expect.objectContaining({ acknowledgeNonLocal: false })
    );
    await expectNoA11yViolations(document.body);
  });

  it('o pacote de um ambiente que não é local só sai com o aviso confirmado', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({
      stored: planFixture.plan,
      execution: withScreenshot(),
      packageNonLocal: true
    });
    renderPage(client);
    await runPlan(user);

    const card = await screen.findByRole('region', { name: 'Pacote para levar' });
    expect(await within(card).findByText(/podem ter dados pessoais de verdade/)).toBeVisible();
    const save = within(card).getByRole('button', { name: 'Salvar pacote em Downloads' });
    expect(save).toBeDisabled();

    await user.click(within(card).getByRole('checkbox', { name: /Sei que as imagens podem mostrar dados pessoais/ }));
    await user.click(save);

    expect(await within(card).findByText(/Pacote salvo/)).toBeVisible();
    expect(calls.filter((call) => call.method === 'quality.assessment.package.export').at(-1)?.params).toEqual(
      expect.objectContaining({ acknowledgeNonLocal: true })
    );
  });

  it('o pacote diz o que ficaria de fora e por quê, e uma falha ao salvar aparece sem derrubar a tela', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({
      stored: planFixture.plan,
      execution: withScreenshot(),
      packageOmitted: [{ file: 'evidence/home/01-screenshot.png', reason: 'hash_mismatch' }],
      packageFails: true
    });
    renderPage(client);
    await runPlan(user);

    const card = await screen.findByRole('region', { name: 'Pacote para levar' });
    expect(await within(card).findByText(/o arquivo mudou depois de gravado/)).toBeVisible();
    await user.click(within(card).getByRole('button', { name: 'Salvar pacote em Downloads' }));

    expect(await within(card).findByText('Não achei a pasta Downloads.')).toBeVisible();
    expect(within(card).queryByText(/Pacote salvo/)).toBeNull();
    expect(screen.getByRole('region', { name: 'Evidências' })).toBeVisible();
  });

  it('gravar um comentário atualiza a contagem do pacote', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ stored: planFixture.plan, execution: withScreenshot() });
    renderPage(client);
    await runPlan(user);
    const center = await screen.findByRole('region', { name: 'Evidências' });
    await within(await screen.findByRole('region', { name: 'Pacote para levar' })).findByText(/0 comentários/);

    await user.type(await within(center).findByRole('textbox', { name: 'Comentário sobre o passo 2' }), 'Ok.');
    await user.click(within(center).getByRole('button', { name: 'Salvar comentário' }));

    expect(
      await within(await screen.findByRole('region', { name: 'Pacote para levar' })).findByText(/1 comentário\b/)
    ).toBeVisible();
    expect(calls.filter((call) => call.method === 'quality.assessment.package.preview').length).toBeGreaterThan(1);
  });

  it('a execução mostra as métricas medidas pelo motor, por cenário', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ stored: planFixture.plan });
    renderPage(client);

    const panel = await openPlanTab(user);
    const approval = await within(panel).findByRole('region', { name: 'Aprovar e executar' });
    await user.click(within(approval).getByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    await user.click(within(approval).getByRole('button', { name: 'Executar o plano aprovado' }));

    const metrics = (await screen.findByRole('heading', { name: 'Métricas' })).closest('section')!;
    const summary = within(metrics).getByRole('list', { name: 'Tempos da execução' });
    expect(within(summary).getByText('Passos').nextSibling).toHaveTextContent('2');
    expect(within(metrics).getByRole('columnheader', { name: 'Tempo' })).toBeVisible();
    expect(within(metrics).getByRole('cell', { name: 'Abrir o painel' })).toBeVisible();
  });

  it('um plano do agente que o motor recusa mostra cada problema e não oferece usá-lo', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ proposal: proposalRejectedFixture.proposal });
    renderPage(client);

    const panel = await openPlanTab(user);

    expect(await within(panel).findByText(/não passa na conferência/)).toBeVisible();
    expect(within(panel).getByText('scenarios[0]')).toBeVisible();
    expect(within(panel).getByText(/O cenário não afirma nada/)).toBeVisible();
    expect(within(panel).queryByRole('button', { name: 'Usar este plano' })).not.toBeInTheDocument();
  });

  it('usa o plano do agente no editor, lê os passos em frases e marca os que afirmam algo', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ proposal: proposalFixture.proposal });
    renderPage(client);

    const panel = await openPlanTab(user);
    await user.click(await within(panel).findByRole('button', { name: 'Usar este plano' }));

    const scenario = await within(panel).findByRole('region', { name: 'Cenário Abrir o painel' });
    expect(within(scenario).getByText('Abrir /')).toBeVisible();
    expect(within(scenario).getByText('Esperar ver heading "Painel"')).toBeVisible();
    expect(within(scenario).getAllByText('Afirma')).toHaveLength(1);
    // Usar a proposta não guarda nada nem executa: só a pessoa salva, e só ela aprova.
    expect(methods(calls)).not.toContain('quality.assessment.plan.set');
    expect(methods(calls)).not.toContain('quality.assessment.run');
    expect(within(panel).queryByRole('region', { name: 'Aprovar e executar' })).not.toBeInTheDocument();
    expect(within(panel).getByRole('button', { name: 'Salvar plano' })).toBeEnabled();
    await expectNoA11yViolations(document.body);
  });

  it('edita o plano (tira, move e acrescenta passos) e manda ao motor o plano editado', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ stored: planFixture.plan });
    renderPage(client);

    const panel = await openPlanTab(user);
    const scenario = await within(panel).findByRole('region', { name: 'Cenário Abrir o painel' });
    expect(within(panel).getByRole('button', { name: 'Salvar plano' })).toBeDisabled();

    await user.click(within(scenario).getByRole('button', { name: 'Descer o passo 1 de Abrir o painel' }));
    const steps = within(scenario).getAllByRole('listitem');
    expect(steps[0]).toHaveTextContent('Esperar ver heading "Painel"');
    expect(steps[1]).toHaveTextContent('Abrir /');

    await user.click(within(scenario).getByRole('button', { name: 'Acrescentar passo em Abrir o painel' }));
    const form = screen.getByRole('form', { name: 'Novo passo em Abrir o painel' });
    await user.click(within(form).getByRole('combobox', { name: 'Tipo de passo' }));
    await user.click(await screen.findByRole('option', { name: 'Esperar um texto' }));
    await user.type(within(form).getByLabelText('Texto'), 'Bem-vindo');
    await user.click(within(form).getByRole('button', { name: 'Acrescentar passo' }));
    expect(await within(scenario).findByText('Esperar o texto "Bem-vindo"')).toBeVisible();

    await user.click(within(scenario).getByRole('button', { name: 'Remover o passo 2 de Abrir o painel' }));
    await user.click(within(panel).getByRole('button', { name: 'Salvar plano' }));

    await waitFor(() => expect(methods(calls)).toContain('quality.assessment.plan.set'));
    const sent = calls.find((call) => call.method === 'quality.assessment.plan.set')?.params as {
      plan: { scenarios: { steps: { kind: string; text: string | null }[] }[] };
    };
    expect(sent.plan.scenarios[0]?.steps.map((step) => step.kind)).toEqual(['wait_visible', 'wait_text']);
    expect(sent.plan.scenarios[0]?.steps[1]?.text).toBe('Bem-vindo');
    expect(await within(panel).findByText(/Plano salvo\. Revise e aprove/)).toBeVisible();
  });

  it('um plano que o motor recusa volta com todos os problemas e o rascunho continua como a pessoa o deixou', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({
      stored: planFixture.plan,
      submit: {
        accepted: false,
        plan: null,
        problems: [
          { code: 'SCENARIO_WITHOUT_EXPECTATION', where: 'scenarios[0]', message: 'O cenário não afirma nada.' },
          { code: 'PATH_INVALID', where: 'scenarios[0].steps[0]', message: 'O caminho começa com uma barra.' }
        ]
      }
    });
    renderPage(client);

    const panel = await openPlanTab(user);
    const scenario = await within(panel).findByRole('region', { name: 'Cenário Abrir o painel' });
    await user.click(within(scenario).getByRole('button', { name: 'Remover o passo 2 de Abrir o painel' }));
    await user.click(within(panel).getByRole('button', { name: 'Salvar plano' }));

    const alert = await within(panel).findByRole('alert');
    expect(within(alert).getByText('2 problemas no plano:')).toBeVisible();
    expect(within(alert).getByText('scenarios[0].steps[0]')).toBeVisible();
    expect(within(scenario).getAllByRole('listitem')).toHaveLength(1);
    expect(within(panel).getByRole('button', { name: 'Salvar plano' })).toBeEnabled();
    expect(planRejectedFixture.accepted).toBe(false);
  });

  it('o plano só roda depois da aprovação, presa à impressão do plano salvo', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ stored: planFixture.plan });
    renderPage(client);

    const panel = await openPlanTab(user);
    const approval = await within(panel).findByRole('region', { name: 'Aprovar e executar' });
    const run = within(approval).getByRole('button', { name: 'Executar o plano aprovado' });
    expect(run).toBeDisabled();
    expect(within(approval).getAllByText(new RegExp(HASH.slice(0, 12))).length).toBeGreaterThan(0);

    await user.click(within(approval).getByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    await user.click(run);

    // A execução segue na aba Execução, com o resultado que o motor gravou.
    const result = await screen.findByRole('region', { name: 'Resultado' });
    expect(within(result).getByText('Terminou')).toBeVisible();
    expect(within(result).getByText('1 passou')).toBeVisible();
    const scenario = screen.getByRole('group', { name: 'Abrir o painel' });
    expect(within(scenario).getByText('Passou')).toBeVisible();
    expect(calls.find((call) => call.method === 'quality.assessment.run')?.params).toEqual({
      projectId: project.projectId,
      assessmentId: ID,
      planHash: HASH,
      confirmedScenarios: [],
      liveView: true
    });
    await expectNoA11yViolations(document.body);
  });

  it('o cenário que falhou diz de onde veio o problema, e a linha do tempo mostra a pausa da pessoa', async () => {
    const user = userEvent.setup();
    const [scenario] = executionFixture.execution.scenarios;
    const failed = {
      ...executionFixture.execution,
      scenarios: [
        {
          ...scenario!,
          state: 'failed',
          code: 'EXPECTATION_NOT_MET',
          reason: 'Uma expectativa do cenário não se cumpriu dentro do prazo.',
          failureClass: 'functional'
        }
      ],
      totals: { passed: 0, failed: 1, blocked: 0, inconclusive: 0, notRun: 0 },
      timeline: [
        { at: '2026-11-10T12:00:00+00:00', kind: 'run_started' },
        { at: '2026-11-10T12:00:03+00:00', kind: 'paused' },
        { at: '2026-11-10T12:00:33+00:00', kind: 'resumed' },
        { at: '2026-11-10T12:00:34+00:00', kind: 'run_finished', state: 'finished' }
      ]
    };
    const { client } = clientFor({ stored: planFixture.plan, execution: failed });
    renderPage(client);

    const panel = await openPlanTab(user);
    const approval = await within(panel).findByRole('region', { name: 'Aprovar e executar' });
    await user.click(within(approval).getByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    await user.click(within(approval).getByRole('button', { name: 'Executar o plano aprovado' }));

    const result = await screen.findByRole('region', { name: 'Resultado' });
    expect(within(result).getByText('Por tipo de problema: funcional 1.')).toBeVisible();
    const group = screen.getByRole('group', { name: 'Abrir o painel' });
    expect(within(group).getByText('Funcional')).toBeVisible();
    expect(within(group).getByText(/A aplicação se comportou diferente do esperado/)).toBeVisible();
    const timeline = screen.getByRole('list', { name: 'Linha do tempo da execução' });
    expect(
      within(timeline)
        .getAllByRole('listitem')
        .map((item) => item.textContent)
    ).toEqual([
      expect.stringContaining('A execução começou.'),
      expect.stringContaining('A pessoa pausou a execução.'),
      expect.stringContaining('A pessoa retomou a execução.'),
      expect.stringContaining('A execução terminou.')
    ]);
    await expectNoA11yViolations(document.body);
  });

  it('a aprovação não some quando a pessoa troca de aba e volta, e a faixa no alto diz em que pé está', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ stored: planFixture.plan });
    renderPage(client);

    const panel = await openPlanTab(user);
    const strip = within(panel).getByRole('region', { name: 'Aprovação do plano' });
    expect(within(strip).getByText('Sem aprovação')).toBeVisible();
    await user.click(within(panel).getByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    expect(within(strip).getByText('Aprovado nesta tela')).toBeVisible();

    await user.click(screen.getByRole('tab', { name: 'Resumo' }));
    const back = await openPlanTab(user);

    expect(within(back).getByRole('checkbox', { name: /Li o plano acima e aprovo/ })).toBeChecked();
    expect(within(back).getByText('Aprovado nesta tela')).toBeVisible();
    expect(within(back).getByRole('button', { name: 'Executar o plano aprovado' })).toBeEnabled();
  });

  it('lista as versões já aprovadas, da mais nova para a mais antiga, com o que mudou, e a faixa diz a versão do plano salvo', async () => {
    const user = userEvent.setup();
    const hash = planFixture.plan.hash;
    const versions = [
      {
        number: 1,
        hash: 'a'.repeat(64),
        approvedAt: '2026-11-10T12:00:00+00:00',
        scenarios: [{ id: 'home', title: 'Abrir o painel', hash: 'aaaaaaaaaaaa' }],
        changes: null
      },
      {
        number: 2,
        hash,
        approvedAt: '2026-11-11T12:00:00+00:00',
        scenarios: [
          { id: 'home', title: 'Abrir o painel inicial', hash: 'bbbbbbbbbbbb' },
          { id: 'sobre', title: 'Abrir a página sobre', hash: 'cccccccccccc' }
        ],
        changes: { added: ['sobre'], removed: [], changed: ['home'] }
      }
    ];
    const { client } = clientFor({ stored: planFixture.plan, versions });
    renderPage(client);

    const panel = await openPlanTab(user);

    const list = await within(panel).findByRole('list', { name: 'Versões aprovadas do plano' });
    const items = within(list).getAllByRole('listitem');
    expect(items).toHaveLength(2);
    expect(items[0]).toHaveTextContent('Versão 2');
    expect(items[0]).toHaveTextContent(
      'Mudou em relação à versão 1: 1 cenário novo (Abrir a página sobre); 1 cenário alterado (Abrir o painel inicial).'
    );
    expect(items[1]).toHaveTextContent('Primeira versão aprovada.');
    expect(within(panel).getByText(/versão 2 já aprovada antes/)).toBeVisible();
    await expectNoA11yViolations(document.body);
  });

  it('sem nenhuma versão aprovada, diz como ela nasce e que a faixa ainda não tem versão', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ stored: planFixture.plan });
    renderPage(client);

    const panel = await openPlanTab(user);

    expect(await within(panel).findByText(/Nenhuma versão aprovada ainda/)).toBeVisible();
    expect(within(panel).getByText(/ainda sem versão aprovada/)).toBeVisible();
  });

  it('mudar o plano depois de aprovar tira a aprovação: é preciso salvar e aprovar de novo', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ stored: planFixture.plan });
    renderPage(client);

    const panel = await openPlanTab(user);
    await user.click(await within(panel).findByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    expect(within(panel).getByRole('button', { name: 'Executar o plano aprovado' })).toBeEnabled();

    const scenario = within(panel).getByRole('region', { name: 'Cenário Abrir o painel' });
    await user.click(within(scenario).getByRole('button', { name: 'Remover o passo 1 de Abrir o painel' }));
    expect(await within(panel).findByText(/Há alterações que ainda não foram salvas/)).toBeVisible();
    expect(within(panel).queryByRole('button', { name: 'Executar o plano aprovado' })).not.toBeInTheDocument();

    await user.click(within(panel).getByRole('button', { name: 'Salvar plano' }));
    const approval = await within(panel).findByRole('region', { name: 'Aprovar e executar' });
    // Outra impressão: a aprovação anterior não vale para este plano.
    expect(within(approval).getByRole('checkbox', { name: /Li o plano acima e aprovo/ })).not.toBeChecked();
    expect(within(approval).getByRole('button', { name: 'Executar o plano aprovado' })).toBeDisabled();
    expect(methods(calls)).not.toContain('quality.assessment.run');
  });

  it('se o motor recusa por o plano ter mudado depois da aprovação, diz o motivo e relê o plano', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({
      stored: planFixture.plan,
      runFails: {
        code: 'ASSESSMENT_PLAN_CHANGED',
        message: 'O plano mudou depois da aprovação. Revise e aprove de novo.'
      }
    });
    renderPage(client);

    const panel = await openPlanTab(user);
    await user.click(await within(panel).findByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    const readsBefore = methods(calls).filter((method) => method === 'quality.assessment.plan.get').length;
    await user.click(within(panel).getByRole('button', { name: 'Executar o plano aprovado' }));

    expect(await within(panel).findByText('O plano mudou depois da aprovação. Revise e aprove de novo.')).toBeVisible();
    await waitFor(() =>
      expect(methods(calls).filter((method) => method === 'quality.assessment.plan.get').length).toBeGreaterThan(
        readsBefore
      )
    );
    expect(screen.getByRole('tab', { name: 'Plano' })).toHaveAttribute('aria-selected', 'true');
  });

  it('cenário que escreve na aplicação só vai à execução confirmado, e a confirmação é por cenário', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ stored: withWrites() });
    renderPage(client);

    const panel = await openPlanTab(user);
    const approval = await within(panel).findByRole('region', { name: 'Aprovar e executar' });
    expect(within(approval).getByText('Cenários que escrevem na aplicação')).toBeVisible();
    await user.click(within(approval).getByRole('checkbox', { name: /Confirmo Abrir o painel: POST \/api\/pedidos/ }));
    await user.click(within(approval).getByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    await user.click(within(approval).getByRole('button', { name: 'Executar o plano aprovado' }));

    await screen.findByRole('region', { name: 'Resultado' });
    expect(calls.find((call) => call.method === 'quality.assessment.run')?.params).toMatchObject({
      confirmedScenarios: ['home']
    });
  });

  it('avisa que o plano usa a senha de teste quando ela não foi informada', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ stored: withSecret() });
    renderPage(client);

    const panel = await openPlanTab(user);

    expect(
      await within(panel).findByText(/usa o usuário ou a senha de teste e elas não foram informadas/)
    ).toBeVisible();
    expect(within(panel).getByText('Digitar a senha de teste em campo com o rótulo "Senha"')).toBeVisible();
  });

  it('lê o passo de API em frase, avisa da credencial no corpo e não perde corpo nem forma ao salvar', async () => {
    const user = userEvent.setup();
    const stored = withApiStep();
    const { client, calls } = clientFor({ stored });
    renderPage(client);

    const panel = await openPlanTab(user);
    const scenario = await within(panel).findByRole('region', { name: 'Cenário Abrir o painel' });

    expect(
      within(scenario).getByText(
        'Chamar a API POST /api/entrar esperando 200, com a credencial de teste no corpo, conferindo a forma de 1 caminho(s) da resposta'
      )
    ).toBeVisible();
    expect(
      await within(panel).findByText(/usa o usuário ou a senha de teste e elas não foram informadas/)
    ).toBeVisible();

    // Edita outra coisa (remove o passo de espera) para que o plano seja enviado de volta ao motor.
    await user.click(within(scenario).getByRole('button', { name: 'Remover o passo 2 de Abrir o painel' }));
    await user.click(within(panel).getByRole('button', { name: 'Salvar plano' }));

    await waitFor(() => expect(methods(calls)).toContain('quality.assessment.plan.set'));
    const sent = calls.find((call) => call.method === 'quality.assessment.plan.set')?.params as {
      plan: { scenarios: { steps: { kind: string; body?: string; shape?: unknown; method: string | null }[] }[] };
    };
    const request = sent.plan.scenarios[0]?.steps[0];
    expect(request?.kind).toBe('request');
    expect(request?.body).toBe('{"usuario":"{{username}}","senha":"{{password}}"}');
    expect(request?.shape).toEqual([{ path: 'token', type: 'string' }]);
  });

  it('sugere o que rodar de novo pelo diff, com o motivo de cada cenário, sem executar nada', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ stored: planFixture.plan });
    renderPage(client);

    const panel = await openPlanTab(user);
    await user.type(within(panel).getByLabelText('Comparar com (branch, tag ou commit)'), ' main ');
    await user.click(within(panel).getByRole('button', { name: 'Sugerir o que rodar de novo' }));

    const scenarios = await within(panel).findByRole('region', { name: 'Cenários a rodar de novo' });
    expect(within(scenarios).getByText('Pedidos abre')).toBeVisible();
    expect(within(scenarios).getByText('Direto')).toBeVisible();
    expect(
      within(scenarios).getByText('tela /pedidos (web/src/routes.tsx:14): o arquivo do componente foi alterado')
    ).toBeVisible();
    expect(within(scenarios).getByText(/5 cenários sem relação com a mudança: home, detalhe/)).toBeVisible();
    expect(within(panel).getByText(/Toda tela ou endpoint que mudou no próprio código tem cenário/)).toBeVisible();
    // A base digitada vai sem os espaços; nada é salvo nem executado.
    expect(calls.find((call) => call.method === 'quality.assessment.regression')?.params).toMatchObject({
      assessmentId: ID,
      baseRef: 'main'
    });
    expect(methods(calls)).not.toContain('quality.assessment.run');
    expect(methods(calls)).not.toContain('quality.assessment.plan.set');
  });

  it('mostra cada item afetado com a natureza, a confiança e a fonte, e a dedução não fala como certeza', async () => {
    const user = userEvent.setup();
    const base = regressionFixture.regression;
    const related = {
      ...base.impact[0]!,
      reason: 'file',
      nature: 'inference',
      confidence: 'medium',
      scenarioIds: ['pedidos']
    };
    const unknown = { kind: 'page', path: null, method: null, file: 'web/src/dinamica.tsx', line: 8 };
    const { client } = clientFor({
      stored: planFixture.plan,
      regression: { regression: { ...base, impact: [base.impact[0], related], unknown: [unknown] } }
    });
    renderPage(client);

    const panel = await openPlanTab(user);
    await user.click(within(panel).getByRole('button', { name: 'Sugerir o que rodar de novo' }));

    const items = await within(panel).findByRole('list', { name: 'Itens afetados pela mudança' });
    const [fact, inference] = within(items).getAllByRole('listitem');
    expect(fact).toHaveTextContent('Fato');
    expect(fact).toHaveTextContent('Confiança alta');
    expect(fact).toHaveTextContent('Fonte: arquivo alterado no git e mapa de rotas do código.');
    expect(fact).not.toHaveTextContent('Dedução');
    expect(inference).toHaveTextContent('Inferência');
    expect(inference).toHaveTextContent('Confiança média');
    expect(inference).toHaveTextContent('Dedução: o motor não sabe se a mudança afeta este item.');
    const questions = within(panel).getByRole('region', { name: 'Perguntas em aberto' });
    expect(
      within(questions).getByText(
        /tela caminho montado em execução \(web\/src\/dinamica.tsx:8\): qual cenário cobre isto\?/
      )
    ).toBeVisible();
    await expectNoA11yViolations(document.body);
  });

  it('uma tela que mudou sem cenário vira cenário de partida no rascunho, com a origem, e nada é salvo', async () => {
    const user = userEvent.setup();
    const base = regressionFixture.regression;
    const gap = { ...base.impact[0]!, item: { ...base.impact[0]!.item, path: '/relatorios' }, scenarioIds: [] };
    const { client, calls } = clientFor({
      stored: planFixture.plan,
      regression: { regression: { ...base, impact: [gap] } }
    });
    renderPage(client);

    const panel = await openPlanTab(user);
    await user.click(within(panel).getByRole('button', { name: 'Sugerir o que rodar de novo' }));
    expect(await within(panel).findByText(/Lacuna de cobertura: nada no plano percorre este item/)).toBeVisible();
    await user.click(within(panel).getByRole('button', { name: 'Criar cenário para tela /relatorios' }));

    const created = await within(panel).findByRole('region', { name: 'Cenário Abrir /relatorios' });
    expect(within(created).getByText(/Origem: tela \/relatorios, mudou no diff/)).toBeVisible();
    expect(within(panel).getByRole('button', { name: 'Salvar plano' })).toBeEnabled();
    expect(methods(calls)).not.toContain('quality.assessment.plan.set');
  });

  it('uma tela com parâmetro na rota não ganha botão de criar cenário, porque o motor não a abriria como está', async () => {
    const user = userEvent.setup();
    const base = regressionFixture.regression;
    const gap = { ...base.impact[0]!, item: { ...base.impact[0]!.item, path: '/pedidos/:id' }, scenarioIds: [] };
    const { client } = clientFor({ stored: planFixture.plan, regression: { regression: { ...base, impact: [gap] } } });
    renderPage(client);

    const panel = await openPlanTab(user);
    await user.click(within(panel).getByRole('button', { name: 'Sugerir o que rodar de novo' }));

    expect(await within(panel).findByText(/Lacuna de cobertura/)).toBeVisible();
    expect(within(panel).queryByRole('button', { name: /Criar cenário para/ })).not.toBeInTheDocument();
  });

  it('diz a criticidade, o objetivo, o risco e os critérios do cenário, e o que se escreve vai no plano salvo', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ stored: planFixture.plan });
    renderPage(client);

    const panel = await openPlanTab(user);
    const scenario = await within(panel).findByRole('region', { name: 'Cenário Abrir o painel' });
    await user.click(within(scenario).getByText(/Dizer por que Abrir o painel existe/));
    await user.click(within(scenario).getByRole('combobox', { name: 'Criticidade de Abrir o painel' }));
    await user.click(await screen.findByRole('option', { name: 'Crítico' }));
    await user.type(within(scenario).getByLabelText('Objetivo de Abrir o painel'), 'Provar que o painel abre');
    await user.type(
      within(scenario).getByLabelText('Critérios de aceite de Abrir o painel'),
      'Mostra o título{Enter}Sem erro no console'
    );

    expect(within(scenario).getByText('Criticidade crítico')).toBeVisible();
    await user.click(within(panel).getByRole('button', { name: 'Salvar plano' }));

    await waitFor(() => expect(methods(calls)).toContain('quality.assessment.plan.set'));
    const sent = calls.find((call) => call.method === 'quality.assessment.plan.set')?.params as {
      plan: { scenarios: { criticality?: string; objective?: string; acceptance?: string[]; risk?: string }[] };
    };
    expect(sent.plan.scenarios[0]).toMatchObject({
      criticality: 'critical',
      objective: 'Provar que o painel abre',
      acceptance: ['Mostra o título', 'Sem erro no console']
    });
    expect(sent.plan.scenarios[0]).not.toHaveProperty('risk');
  });

  it('sem o mapa de rotas, a sugestão diz o motivo que o motor deu', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({
      stored: planFixture.plan,
      regressionFails: { code: 'REGRESSION_NO_MAP', message: 'Leia as rotas do código desta avaliação antes.' }
    });
    renderPage(client);

    const panel = await openPlanTab(user);
    await user.click(within(panel).getByRole('button', { name: 'Sugerir o que rodar de novo' }));

    expect(await within(panel).findByText(/Leia as rotas do código desta avaliação antes/)).toBeVisible();
  });

  it('no formulário, o passo de API só oferece métodos de leitura e a autenticação básica', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ stored: planFixture.plan });
    renderPage(client);

    const panel = await openPlanTab(user);
    const scenario = await within(panel).findByRole('region', { name: 'Cenário Abrir o painel' });
    await user.click(within(scenario).getByRole('button', { name: 'Acrescentar passo em Abrir o painel' }));
    const form = screen.getByRole('form', { name: 'Novo passo em Abrir o painel' });
    await user.click(within(form).getByRole('combobox', { name: 'Tipo de passo' }));
    await user.click(await screen.findByRole('option', { name: 'Chamar a API' }));

    expect(within(form).getByText(/vêm do plano do agente, com a escrita declarada/)).toBeVisible();
    await user.click(within(form).getByRole('combobox', { name: 'Método' }));
    expect(screen.getByRole('option', { name: 'GET' })).toBeVisible();
    expect(screen.queryByRole('option', { name: 'POST' })).not.toBeInTheDocument();
  });

  it('acrescenta um passo de acessibilidade com uma regra escolhida, lido em frase', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ stored: planFixture.plan });
    renderPage(client);

    const panel = await openPlanTab(user);
    const scenario = await within(panel).findByRole('region', { name: 'Cenário Abrir o painel' });
    await user.click(within(scenario).getByRole('button', { name: 'Acrescentar passo em Abrir o painel' }));
    const form = screen.getByRole('form', { name: 'Novo passo em Abrir o painel' });
    await user.click(within(form).getByRole('combobox', { name: 'Tipo de passo' }));
    await user.click(await screen.findByRole('option', { name: 'Conferir a acessibilidade' }));
    await user.click(within(form).getByRole('combobox', { name: 'Regra de acessibilidade' }));
    await user.click(await screen.findByRole('option', { name: 'Botão com nome' }));
    await user.click(within(form).getByRole('button', { name: 'Acrescentar passo' }));

    expect(await within(scenario).findByText('Conferir a regra de acessibilidade "Botão com nome"')).toBeVisible();
    await user.click(within(panel).getByRole('button', { name: 'Salvar plano' }));
    await waitFor(() => expect(methods(calls)).toContain('quality.assessment.plan.set'));
    const sent = calls.find((call) => call.method === 'quality.assessment.plan.set')?.params as {
      plan: { scenarios: { steps: { kind: string; text: string | null }[] }[] };
    };
    expect(sent.plan.scenarios[0]?.steps.at(-1)).toMatchObject({ kind: 'a11y', text: 'button-name' });
  });
});

describe('Qualidade · Navegador ao vivo', () => {
  const running = { ...executionFixture.execution, state: 'running', finishedAt: null };
  const frameAt = (seq: number) => ({ ...frameFixture.frame, seq, stepIndex: seq - 1 });

  async function startRun(user: ReturnType<typeof userEvent.setup>) {
    const panel = await openPlanTab(user);
    const approval = await within(panel).findByRole('region', { name: 'Aprovar e executar' });
    await user.click(within(approval).getByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    await user.click(within(approval).getByRole('button', { name: 'Executar o plano aprovado' }));
    return screen.findByRole('region', { name: 'Navegador ao vivo' });
  }

  it('mostra o endereço da página na barra e o tamanho da janela quando a imagem carrega', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ stored: planFixture.plan, execution: running, frames: [frameAt(1)] });
    renderPage(client);

    const live = await startRun(user);

    expect(await within(live).findByText('http://localhost:3000/entrar')).toBeVisible();
    expect(within(live).getByRole('toolbar', { name: /Controles do navegador/ })).toBeVisible();
  });

  it('guarda os quadros que chegam, volta a um anterior e volta ao vivo', async () => {
    const user = userEvent.setup();
    const frames = [frameAt(1)];
    const { client } = clientFor({ stored: planFixture.plan, execution: running, frames });
    renderPage(client);

    const live = await startRun(user);
    await within(live).findByText('1 de 1');
    frames.push(frameAt(2), frameAt(3));
    await waitFor(() => expect(within(live).getByText('3 de 3')).toBeVisible(), { timeout: 4000 });

    await user.click(within(live).getByRole('button', { name: 'Quadro anterior' }));
    expect(within(live).getByText('2 de 3')).toBeVisible();
    expect(within(live).getByRole('img', { name: /depois do passo 2 do cenário home/ })).toBeVisible();
    expect(within(live).getByText(/quadro anterior$/)).toBeVisible();

    await user.click(within(live).getByRole('button', { name: 'Voltar ao vivo' }));
    expect(within(live).getByText('3 de 3')).toBeVisible();
    expect(within(live).getByRole('img', { name: /depois do passo 3 do cenário home/ })).toBeVisible();
    expect(within(live).getByRole('button', { name: 'Próximo quadro' })).toHaveAttribute('aria-disabled', 'true');
  });

  it('as setas na barra voltam e avançam os quadros', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({
      stored: planFixture.plan,
      execution: running,
      frames: [frameAt(1), frameAt(2)]
    });
    renderPage(client);

    const live = await startRun(user);
    await waitFor(() => expect(within(live).getByText('2 de 2')).toBeVisible(), { timeout: 4000 });
    within(live).getByRole('button', { name: 'Quadro anterior' }).focus();

    await user.keyboard('{ArrowLeft}');
    expect(within(live).getByText('1 de 2')).toBeVisible();
    await user.keyboard('{End}');
    expect(within(live).getByText('2 de 2')).toBeVisible();
  });

  it('pausa e retoma a execução, e diz que está pausada', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ stored: planFixture.plan, execution: running, frames: [frameAt(1)] });
    renderPage(client);

    const live = await startRun(user);
    await user.click(await within(live).findByRole('button', { name: 'Pausar' }));

    expect(calls.filter((call) => call.method === 'quality.assessment.pause').at(-1)?.params).toMatchObject({
      assessmentId: ID,
      paused: true
    });
    expect(await within(live).findByText('Pausada')).toBeVisible();
    expect(await screen.findByText(/A execução está pausada/)).toBeVisible();

    await user.click(within(live).getByRole('button', { name: 'Retomar' }));
    await waitFor(() => expect(within(live).getByText('Ao vivo')).toBeVisible());
    expect(calls.filter((call) => call.method === 'quality.assessment.pause').at(-1)?.params).toMatchObject({
      paused: false
    });
  });

  it('expande o navegador sem esconder os controles', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ stored: planFixture.plan, execution: running, frames: [frameAt(1)] });
    renderPage(client);

    const live = await startRun(user);
    const expand = await within(live).findByRole('button', { name: 'Expandir' });
    expect(expand).toHaveAttribute('aria-pressed', 'false');

    await user.click(expand);

    expect(within(live).getByRole('button', { name: 'Recolher' })).toHaveAttribute('aria-pressed', 'true');
    await expectNoA11yViolations(document.body);
  });

  it('a tela cheia cobre a janela do app quando o sistema recusa a API, e o Esc sai', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ stored: planFixture.plan, execution: running, frames: [frameAt(1)] });
    renderPage(client);

    const live = await startRun(user);
    // O WebView2 do app recusa a API de tela cheia (visto no app real); o jsdom nem a oferece. O botão não pode ficar morto.
    await user.click(await within(live).findByRole('button', { name: 'Tela cheia' }));

    await within(live).findByRole('button', { name: 'Sair da tela cheia' });
    expect(live.className).toMatch(/stageWindowFill/);
    await expectNoA11yViolations(document.body);

    await user.keyboard('{Escape}');
    expect(within(live).getByRole('button', { name: 'Tela cheia' })).toBeVisible();
    expect(live.className).not.toMatch(/stageWindowFill/);

    await user.click(within(live).getByRole('button', { name: 'Tela cheia' }));
    await user.click(await within(live).findByRole('button', { name: 'Sair da tela cheia' }));
    expect(live.className).not.toMatch(/stageWindowFill/);
  });

  it('o tamanho da janela só vai ao pedido quando a pessoa escolhe um diferente do padrão', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ stored: planFixture.plan });
    renderPage(client);

    const panel = await openPlanTab(user);
    const approval = await within(panel).findByRole('region', { name: 'Aprovar e executar' });
    await user.click(within(approval).getByRole('combobox', { name: /Tamanho da janela do navegador/ }));
    await user.click(await screen.findByRole('option', { name: /Celular/ }));
    await user.click(within(approval).getByRole('checkbox', { name: /Li o plano acima e aprovo/ }));
    await user.click(within(approval).getByRole('button', { name: 'Executar o plano aprovado' }));

    await screen.findByRole('region', { name: 'Resultado' });
    expect(calls.find((call) => call.method === 'quality.assessment.run')?.params).toMatchObject({
      viewport: 'mobile'
    });
  });
});

describe('Qualidade · Execução', () => {
  it('sem execução, manda aprovar um plano', async () => {
    const user = userEvent.setup();
    const { client } = clientFor();
    renderPage(client);

    await user.click(await screen.findByRole('tab', { name: 'Execução' }));

    expect(await screen.findByText(/ainda não foi executada/)).toBeVisible();
  });

  it('com execução gravada, mostra glance MetricGrid e Como ler sem inventar saude', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ execution: executionFixture.execution });
    renderPage(client);

    await user.click(await screen.findByRole('tab', { name: 'Execução' }));

    expect(await screen.findByRole('list', { name: 'Resumo da execução' })).toBeInTheDocument();
    expect(screen.getByText('Como ler este resumo')).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent(/passaram/);
    expect(screen.getByRole('status').textContent).not.toMatch(/nota unica|score/i);
  });

  it('mostra o resultado de cada regra de acessibilidade e os achados, como o motor os devolveu', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({ execution: accessibilityFixture.execution });
    renderPage(client);

    await user.click(await screen.findByRole('tab', { name: 'Execução' }));

    const scenario = await screen.findByRole('group', { name: 'Pagina ruim' });
    const result = within(scenario).getByRole('region', { name: 'Acessibilidade do passo 2' });
    const button = within(result).getByRole('row', { name: /Botão com nome/ });
    expect(within(button).getByText('Não atende')).toBeVisible();
    expect(
      within(button)
        .getAllByRole('cell')
        .map((cell) => cell.textContent)
    ).toEqual(['Botão com nome', 'Não atende', '3', '2']);
    expect(within(result).getByText('Link com nome: link sem nome, dentro de navigation')).toBeVisible();
    expect(within(result).getByText('Região principal (main): a página não tem região principal (main)')).toBeVisible();
    // A página que atende mostra as regras e nenhuma violação.
    const good = within(await screen.findByRole('group', { name: 'Pagina boa' })).getByRole('region', {
      name: 'Acessibilidade do passo 3'
    });
    expect(within(good).queryByText('Não atende')).not.toBeInTheDocument();
  });
});
