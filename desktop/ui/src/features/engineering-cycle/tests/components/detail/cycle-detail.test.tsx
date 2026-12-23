import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { afterEach, describe, expect, it } from 'vitest';

import { EngineError } from '@/shared/api';
import { expectNoA11yViolations } from '@/test/a11y';
import {
  baseIterations,
  baseTask,
  done,
  fakeCycleEngine,
  noDecisions,
  traces,
  withArtifacts,
  withoutProducer,
  withSteps
} from '@/test/cycle-engine';

import { STAGE_ORDER } from '../../../domain/cycle-stages';
import { STAGE_STATE_LABEL, STAGE_TITLE } from '../../../domain/labels';
import { CycleDetail } from '../../../components/detail/cycle-detail';

afterEach(cleanup);

type Engine = ReturnType<typeof fakeCycleEngine>;

function show(engine: Engine) {
  return render(
    <MemoryRouter>
      <CycleDetail client={engine.client} projectId="p-000000000001" projectName="loja" taskKey={baseTask.key} />
    </MemoryRouter>
  );
}

const stageList = () => screen.getByRole('list', { name: 'Detalhe de cada etapa' });
const stage = (title: string) =>
  within(stageList())
    .getAllByRole('listitem')
    .find((item) => within(item).queryByRole('heading', { level: 2, name: new RegExp(`^\\d\\. ${title}$`) }))!;

async function ready(engine: Engine) {
  const view = show(engine);
  await screen.findByRole('list', { name: 'Detalhe de cada etapa' });
  return view;
}

describe('CycleDetail', () => {
  it('lê o ciclo da tarefa e mostra o carregamento antes', async () => {
    const engine = fakeCycleEngine();
    show(engine);

    expect(screen.getByText('Lendo o ciclo da tarefa…')).toBeInTheDocument();
    await screen.findByRole('list', { name: 'Detalhe de cada etapa' });
    expect(engine.calls[0]).toMatchObject({
      method: 'pipeline.task.sync',
      params: { projectId: 'p-000000000001', key: baseTask.key }
    });
  });

  it('mostra as sete etapas na ordem do ciclo, numeradas, e os detalhes técnicos depois delas', async () => {
    await ready(fakeCycleEngine());

    const headings = within(stageList())
      .getAllByRole('heading', { level: 2 })
      .map((heading) => heading.textContent);
    expect(headings).toEqual(STAGE_ORDER.map((id, index) => `${index + 1}. ${STAGE_TITLE[id]}`));
    expect(STAGE_ORDER.map((id) => STAGE_TITLE[id])).toEqual([
      'Demanda',
      'Planejamento',
      'Engenharia',
      'Qualidade',
      'Pull request',
      'QA',
      'Entrega'
    ]);
    expect(screen.getByRole('heading', { level: 2, name: 'Detalhes técnicos' })).toBeInTheDocument();
  });

  it('cada etapa diz o estado em texto, o que falta, a evidência e a próxima ação', async () => {
    await ready(fakeCycleEngine());

    const demand = within(stage('Demanda'));
    expect(demand.getByText(STAGE_STATE_LABEL.done)).toBeInTheDocument();
    expect(demand.getByRole('list', { name: 'Evidência de Demanda' })).toBeInTheDocument();
    expect(demand.getByText('Declarado pelo agente')).toBeInTheDocument();

    const engineering = within(stage('Engenharia'));
    expect(engineering.getByText(STAGE_STATE_LABEL.pending)).toBeInTheDocument();
    expect(engineering.getByRole('list', { name: 'O que falta em Engenharia' })).toBeInTheDocument();
    expect(engineering.getByText(/Próxima ação:/)).toBeInTheDocument();
  });

  it('anuncia a etapa atual numa região de status', async () => {
    await ready(fakeCycleEngine());

    expect(screen.getByRole('status')).toHaveTextContent(/ABC-1 · .* Etapa atual: Planejamento \(pendente\)\./);
  });

  it('mostra o glance com MetricGrid e ensina a ler os numeros e a faixa', async () => {
    await ready(fakeCycleEngine());

    expect(screen.getByRole('list', { name: 'Resumo do ciclo da tarefa' })).toBeInTheDocument();
    expect(screen.getByText('Como funciona')).toBeInTheDocument();
    expect(screen.getByText('Como ler este resumo')).toBeInTheDocument();
    expect(screen.getByText('Como ler a faixa de etapas')).toBeInTheDocument();
    await userEvent.click(screen.getByText('Como ler este resumo'));
    expect(screen.getByText(/Fonte distinta das sete etapas/)).toBeInTheDocument();
  });

  it('sem tarefa no ciclo, diz isso e põe as sete etapas em “sem dado”, sem tratar como erro', async () => {
    const engine = fakeCycleEngine({
      handlers: {
        'pipeline.task.sync': () => {
          throw new EngineError('TASK_NOT_FOUND', 'Tarefa não encontrada.');
        }
      }
    });
    show(engine);

    expect(await screen.findByText(/ainda não entrou no ciclo do Spock/)).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    const timeline = screen.getByRole('list', { name: 'Etapas do ciclo' });
    expect(within(timeline).getAllByText(STAGE_STATE_LABEL.no_data)).toHaveLength(7);
    expect(engine.methods()).toEqual(['pipeline.task.sync']);
  });

  it('falha de leitura aparece como erro e deixa tentar de novo', async () => {
    let fail = true;
    const engine = fakeCycleEngine({
      handlers: {
        'pipeline.task.sync': () => {
          if (fail) throw new Error('motor fora do ar');
          return { task: baseTask, readiness: [], items: [] };
        }
      }
    });
    show(engine);

    expect(await screen.findByText('Não consegui ler o ciclo da tarefa agora.')).toBeInTheDocument();
    fail = false;
    await userEvent.click(screen.getByRole('button', { name: /tentar de novo/i }));
    await screen.findByRole('list', { name: 'Detalhe de cada etapa' });
  });

  it('o botão Atualizar lê de novo', async () => {
    const engine = fakeCycleEngine();
    await ready(engine);

    await userEvent.click(screen.getByRole('button', { name: 'Atualizar' }));
    await waitFor(() => expect(engine.methods().filter((method) => method === 'pipeline.task.sync')).toHaveLength(2));
  });

  it('o conteúdo das etapas só é lido quando a pessoa abre a etapa', async () => {
    const engine = fakeCycleEngine();
    await ready(engine);
    // O painel de impedimento lê num efeito, que numa máquina carregada roda depois de a lista das etapas aparecer.
    await waitFor(() => expect(engine.methods()).toContain('task.readiness.get'));

    expect(engine.methods().sort()).toEqual(['pipeline.decision.get', 'pipeline.task.sync', 'task.readiness.get']);

    const button = within(stage('Qualidade')).getByRole('button', { name: 'Ver detalhes de Qualidade' });
    expect(button).toHaveAttribute('aria-expanded', 'false');
    await userEvent.click(button);
    expect(button).toHaveAttribute('aria-expanded', 'true');
    expect(button).toHaveAccessibleName('Ocultar detalhes de Qualidade');
    expect(within(stage('Qualidade')).getByRole('heading', { level: 3, name: 'Avaliação da entrega' })).toBeVisible();
    expect(button).toHaveAttribute('aria-controls');

    await userEvent.click(button);
    expect(within(stage('Qualidade')).queryByRole('heading', { name: 'Avaliação da entrega' })).not.toBeInTheDocument();
  });

  it('o QA não grava a passagem só por a tela abrir: nada é lido antes de abrir a etapa', async () => {
    const engine = fakeCycleEngine({ task: { ...done(baseTask, 'implementation'), branch: 'feat/abc-1' } });
    await ready(engine);

    expect(engine.methods()).not.toContain('quality.handoff.prepare');
    expect(within(stage('QA')).getByText(STAGE_STATE_LABEL.no_data)).toBeInTheDocument();
  });

  it('a etapa dispensada traz o motivo, e não some', async () => {
    const task = withArtifacts(done(baseTask, 'implementation'), [
      { stepId: 'implementation', kind: 'qa_handoff', facts: { frontend: 'false' } }
    ]);
    await ready(fakeCycleEngine({ task }));

    const qa = within(stage('QA'));
    expect(qa.getByText(STAGE_STATE_LABEL.dismissed)).toBeInTheDocument();
    expect(qa.getByText(/Motivo: A passagem para o QA foi lida/)).toBeInTheDocument();
  });

  it('passos que ninguém produz deixam a etapa em “sem dado” e dizem que não há produtor', async () => {
    const task = withSteps(done(baseTask, 'code_review', 'evidence_consolidation'), {
      judges: { applicability: 'required', state: 'pending', stateReason: null },
      evals: { applicability: 'required', state: 'pending', stateReason: null }
    });
    await ready(fakeCycleEngine({ task, readiness: withoutProducer('judges', 'evals') }));

    const quality = within(stage('Qualidade'));
    expect(quality.getByText(STAGE_STATE_LABEL.no_data)).toBeInTheDocument();
    await userEvent.click(quality.getByRole('button', { name: 'Ver detalhes de Qualidade' }));
    expect(quality.getByText('Sem produtor no Spock')).toBeInTheDocument();
    expect(quality.getByText(/a avaliação não finge cobri-lo/)).toBeInTheDocument();
  });

  it('sem revisão registrada, a avaliação não mostra indicador nenhum e não lê o motor', async () => {
    const engine = fakeCycleEngine();
    await ready(engine);

    await userEvent.click(within(stage('Qualidade')).getByRole('button', { name: 'Ver detalhes de Qualidade' }));
    expect(screen.getByText(/Ainda não há revisão de código registrada/)).toBeInTheDocument();
    expect(engine.methods()).not.toContain('quality.delivery.evaluate');
  });

  it('as três aprovações aparecem distintas: só a do Spock é daqui, PR e merge ficam no provedor', async () => {
    await ready(fakeCycleEngine());

    await userEvent.click(within(stage('Pull request')).getByRole('button', { name: 'Ver detalhes de Pull request' }));
    const note = screen.getByRole('region', { name: 'O que cada aprovação significa' });
    const items = within(note).getAllByRole('listitem');
    expect(items).toHaveLength(3);
    expect(items[0]).toHaveTextContent('Aprovar a avaliação do Spock');
    expect(items[0]).toHaveTextContent('Não aprova o pull request.');
    expect(items[1]).toHaveTextContent('Aprovar o pull request');
    expect(items[1]).toHaveTextContent('No provedor, fora do Spock.');
    expect(items[2]).toHaveTextContent('Fazer o merge');
    expect(items[2]).toHaveTextContent('Nunca é automático.');
  });

  it('sem pull request ligado, a etapa diz isso e não abre painel do provedor', async () => {
    const engine = fakeCycleEngine();
    await ready(engine);

    await userEvent.click(within(stage('Pull request')).getByRole('button', { name: 'Ver detalhes de Pull request' }));
    expect(engine.methods()).not.toContain('management.pullrequest.detail');
  });

  it('aprovar a avaliação conclui a Entrega mas deixa o Pull request como estava', async () => {
    const iterations = {
      ...baseIterations,
      decisions: [{ ...baseIterations.decisions[0]!, kind: 'approve_evaluation' as const }]
    };
    await ready(fakeCycleEngine({ iterations }));

    expect(within(stage('Entrega')).getByText(STAGE_STATE_LABEL.done)).toBeInTheDocument();
    expect(within(stage('Entrega')).getByText(/O pull request e o merge seguem no provedor/)).toBeInTheDocument();
    expect(within(stage('Pull request')).queryByText(STAGE_STATE_LABEL.done)).not.toBeInTheDocument();
  });

  it('se as decisões não puderam ser lidas, só a Entrega diz “sem dado” e o resto continua', async () => {
    const engine = fakeCycleEngine({
      iterations: () => {
        throw new Error('falhou');
      }
    });
    await ready(engine);

    expect(within(stage('Entrega')).getByText(STAGE_STATE_LABEL.no_data)).toBeInTheDocument();
    expect(within(stage('Entrega')).getByText('Não consegui ler as decisões desta tarefa agora.')).toBeInTheDocument();
    expect(within(stage('Demanda')).getByText(STAGE_STATE_LABEL.done)).toBeInTheDocument();
  });

  it('o botão “Ir para Entrega” leva o foco à etapa de Entrega', async () => {
    await ready(fakeCycleEngine({ iterations: noDecisions }));
    await userEvent.click(within(stage('Pull request')).getByRole('button', { name: 'Ver detalhes de Pull request' }));

    await userEvent.click(screen.getByRole('button', { name: 'Ir para Entrega' }));
    expect(stage('Entrega')).toHaveFocus();
  });

  it('não tem violações de acessibilidade, recolhida nem com etapas abertas', async () => {
    await ready(fakeCycleEngine());
    await expectNoA11yViolations();

    await userEvent.click(within(stage('Qualidade')).getByRole('button', { name: 'Ver detalhes de Qualidade' }));
    await userEvent.click(within(stage('Pull request')).getByRole('button', { name: 'Ver detalhes de Pull request' }));
    await expectNoA11yViolations();
  });

  describe('Detalhes técnicos', () => {
    const toggle = () => screen.getByRole('button', { name: 'Mostrar detalhes técnicos' });
    const section = () => screen.getByRole('region', { name: 'Detalhes técnicos' });

    it('começa recolhido e não lê os rastros até ser aberto', async () => {
      const engine = fakeCycleEngine();
      await ready(engine);

      expect(toggle()).toHaveAttribute('aria-expanded', 'false');
      expect(engine.methods()).not.toContain('timeline.traces');
    });

    it('aberto, mostra o histórico da tarefa e só as sessões carimbadas com o id dela', async () => {
      const own = { ...traces.traces[0]!, traceId: baseTask.taskId };
      const engine = fakeCycleEngine({
        handlers: { 'timeline.traces': () => ({ ...traces, traces: [own, traces.traces[1]!] }) }
      });
      await ready(engine);

      await userEvent.click(toggle());
      await waitFor(() => expect(engine.methods()).toContain('timeline.traces'));
      expect(engine.calls.find((call) => call.method === 'timeline.traces')?.params).toMatchObject({
        projectId: 'p-000000000001'
      });
      expect(within(section()).getByRole('list', { name: 'Transições da tarefa' })).toBeInTheDocument();
      expect(
        await within(section()).findByText(/1 sessão do projeto não carrega o identificador da tarefa/)
      ).toBeInTheDocument();
      expect(within(section()).getByText(new RegExp(baseTask.taskId))).toBeInTheDocument();
    });

    it('mostra o que o rastro declara não saber, sem suavizar', async () => {
      await ready(fakeCycleEngine());

      await userEvent.click(toggle());
      await within(section()).findByText('Nenhuma sessão da IDE tocou esta tarefa pelas ferramentas do ciclo.');
      expect(within(section()).getByText('O que o Spock não vê nestas sessões')).toBeInTheDocument();
      expect(
        within(section()).getByText(
          'A entrega da tarefa ao agente só fica gravada quando a pessoa a faz pelo Spock; a retomada não.'
        )
      ).toBeInTheDocument();
      expect(
        within(section()).getByText('Os testes não são vistos: o Spock não os roda nem sabe quem rodou.')
      ).toBeInTheDocument();
    });

    it('sem sessão da IDE para a tarefa, diz isso', async () => {
      await ready(fakeCycleEngine());

      await userEvent.click(toggle());
      expect(
        await within(section()).findByText('Nenhuma sessão da IDE tocou esta tarefa pelas ferramentas do ciclo.')
      ).toBeInTheDocument();
    });

    it('falha ao ler os rastros fica contida na área técnica', async () => {
      const engine = fakeCycleEngine({
        handlers: {
          'timeline.traces': () => {
            throw new Error('falhou');
          }
        }
      });
      await ready(engine);

      await userEvent.click(toggle());
      expect(await within(section()).findByText('Não consegui ler as sessões da IDE.')).toBeInTheDocument();
      expect(within(stage('Demanda')).getByText(STAGE_STATE_LABEL.done)).toBeInTheDocument();
    });

    it('recolher de novo esconde o conteúdo', async () => {
      await ready(fakeCycleEngine());

      await userEvent.click(toggle());
      await userEvent.click(screen.getByRole('button', { name: 'Ocultar detalhes técnicos' }));
      expect(within(section()).queryByRole('heading', { name: 'Histórico da tarefa' })).not.toBeInTheDocument();
    });
  });
});
