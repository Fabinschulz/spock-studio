import { describe, expect, it } from 'vitest';

import {
  baseIterations,
  baseReadiness,
  baseTask,
  done,
  noDecisions,
  withArtifacts,
  withoutProducer,
  withSteps
} from '@/test/cycle-engine';

import {
  currentStage,
  deriveCycle,
  emptyCycle,
  factsText,
  STAGE_ORDER,
  STAGE_STEPS,
  type StageId
} from './cycle-stages';

const derive = (task = baseTask, iterations: typeof noDecisions | null = noDecisions, readiness = baseReadiness) =>
  deriveCycle({ task, readiness, iterations });
const stageOf = (stages: ReturnType<typeof derive>, id: StageId) => stages.find((stage) => stage.id === id)!;

const optionalOnlyPlanning = withSteps(baseTask, {
  knowledge: { applicability: 'optional' }
});

describe('deriveCycle', () => {
  it('devolve as sete etapas na ordem do ciclo', () => {
    expect(derive().map((stage) => stage.id)).toEqual([...STAGE_ORDER]);
    expect(STAGE_ORDER).toEqual(['demand', 'planning', 'engineering', 'quality', 'pullRequest', 'qa', 'delivery']);
  });

  it('cada passo do contrato pertence a uma única etapa e nenhum passo ficou de fora', () => {
    const grouped = Object.values(STAGE_STEPS).flat();
    expect(new Set(grouped).size).toBe(grouped.length);
    expect([...grouped].sort()).toEqual(baseTask.steps.map((step) => step.id).sort());
  });

  it('a Demanda concluída fica como concluída e diz quantos passos obrigatórios foram', () => {
    const demand = stageOf(derive(), 'demand');
    expect(demand.state).toBe('done');
    expect(demand.headline).toBe('1 de 1 passo obrigatório concluído.');
    expect(demand.gaps).toEqual([]);
  });

  it('sem nenhum passo feito, a etapa fica pendente e diz o que falta e quem precisa agir', () => {
    const engineering = stageOf(derive(), 'engineering');
    expect(engineering.state).toBe('pending');
    expect(engineering.gaps.length).toBeGreaterThan(0);
    expect(engineering.next).toMatch(/agente|Conclua antes|Atualize/);
  });

  it('um passo em andamento coloca a etapa em andamento', () => {
    const task = withSteps(baseTask, { context: { state: 'running' } });
    expect(stageOf(derive(task), 'engineering').state).toBe('in_progress');
  });

  it('o passo concluído e o pendente da mesma etapa dão em andamento, não em concluída', () => {
    const task = done(baseTask, 'context');
    const engineering = stageOf(derive(task), 'engineering');
    expect(engineering.state).toBe('in_progress');
    expect(engineering.headline).toMatch(/^1 de 4 passos obrigatórios concluídos/);
  });

  it('todos os passos obrigatórios concluídos fecham a etapa', () => {
    const task = done(baseTask, 'context', 'workspace', 'implementation', 'tests');
    expect(stageOf(derive(task), 'engineering').state).toBe('done');
  });

  it('passo bloqueado e passo que falhou aparecem como tais, com o motivo', () => {
    const blocked = withSteps(baseTask, {
      workspace: { state: 'blocked', stateReason: 'Sem permissão no repositório.' }
    });
    const stage = stageOf(derive(blocked), 'engineering');
    expect(stage.state).toBe('blocked');
    expect(stage.gaps.join(' ')).toContain('Sem permissão no repositório.');
    expect(stage.next).toContain('só uma decisão sua reabre');

    const failed = withSteps(baseTask, { tests: { state: 'failed', stateReason: 'Os testes quebraram.' } });
    expect(stageOf(derive(failed), 'engineering').state).toBe('failed');
  });

  it('a falha ganha do bloqueio quando os dois existem na mesma etapa', () => {
    const task = withSteps(baseTask, { workspace: { state: 'blocked' }, tests: { state: 'failed' } });
    expect(stageOf(derive(task), 'engineering').state).toBe('failed');
  });

  it('etapa com todos os passos dispensados fica dispensada, com o motivo do motor', () => {
    const task = withSteps(baseTask, {
      judges: { applicability: 'dismissed', state: 'skipped', stateReason: 'Risco baixo.' },
      evals: { applicability: 'dismissed', state: 'skipped', stateReason: 'Risco baixo.' },
      code_review: { applicability: 'dismissed', state: 'skipped', stateReason: 'Risco baixo.' },
      evidence_consolidation: { applicability: 'dismissed', state: 'skipped', stateReason: 'Risco baixo.' }
    });
    const quality = stageOf(derive(task), 'quality');
    expect(quality.state).toBe('dismissed');
    expect(quality.reason).toBe('Risco baixo.');
    expect(quality.gaps).toEqual([]);
  });

  it('etapa só com passos opcionais ainda não iniciados fica dispensada, e não verde', () => {
    const planning = stageOf(derive(optionalOnlyPlanning), 'planning');
    expect(planning.state).toBe('dismissed');
    expect(planning.reason).toMatch(/opcionais/);
  });

  it('passos opcionais feitos mostram que há andamento, sem exigir nada', () => {
    const task = withSteps(optionalOnlyPlanning, { feasibility: { state: 'done' }, impact: { state: 'running' } });
    const planning = stageOf(derive(task), 'planning');
    expect(planning.state).toBe('in_progress');
    expect(planning.next).toBe('Nada é exigido aqui.');
  });

  it('quando só falta o que ninguém produz, a etapa fica sem dado e nomeia o passo', () => {
    const task = withSteps(done(baseTask, 'code_review', 'evidence_consolidation'), {
      judges: { applicability: 'required', state: 'pending', stateReason: null },
      evals: { applicability: 'required', state: 'pending', stateReason: null }
    });
    const quality = stageOf(derive(task, noDecisions, withoutProducer('judges', 'evals')), 'quality');
    expect(quality.state).toBe('no_data');
    expect(quality.headline).toMatch(/Falta só o que ninguém produz ainda/);
    expect(quality.gaps.join(' ')).toContain('ainda sem produtor');
    expect(quality.next).toContain('não tem produtor');
  });

  it('um passo sem produtor ao lado de um passo comum pendente NÃO vira sem dado', () => {
    const task = withSteps(baseTask, {
      judges: { applicability: 'required', state: 'pending', stateReason: null }
    });
    expect(stageOf(derive(task), 'quality').state).toBe('pending');
  });

  it('um passo esperando outro de outra etapa diz isso pelo nome da etapa', () => {
    const readiness = baseReadiness.map((item) =>
      item.stepId === 'context'
        ? { ...item, missing: [{ kind: 'order' as const, ref: 'feasibility', detail: 'ordem' }] }
        : item
    );
    const engineering = stageOf(derive(baseTask, noDecisions, readiness), 'engineering');
    expect(engineering.gaps.join(' ')).toContain('espera o passo');
    expect(engineering.gaps.join(' ')).toContain('etapa Planejamento');
  });

  it('o estado e o dono de cada passo vêm do motor, e a base vem do artefato vigente', () => {
    const task = withArtifacts(done(baseTask, 'context'), [
      { stepId: 'context', kind: 'context_package', basis: 'observed', registeredBy: 'engine', facts: { sources: '3' } }
    ]);
    const row = stageOf(derive(task), 'engineering').steps.find((step) => step.id === 'context')!;
    expect(row.feed).toBe('spock_observes');
    expect(row.basis).toBe('observed');
  });

  it('o passo sem produtor no Spock diz o motivo, e o que o Spock lê traz o que a última leitura disse', () => {
    const task = withSteps(baseTask, {
      judges: { applicability: 'required', state: 'pending', stateReason: null },
      evals: { applicability: 'required', state: 'pending', stateReason: null }
    });
    const syncItems = [
      {
        source: 'harness_evals',
        stepId: 'evals',
        result: 'pending' as const,
        advanced: false,
        code: 'TASK_EVAL_NOT_RUN',
        detail: 'eval não executado: nenhuma validação do Harness rodou neste projeto.'
      },
      {
        source: 'review_judges',
        stepId: 'judges',
        result: 'registered' as const,
        advanced: false,
        code: null,
        detail: null
      }
    ];
    const stages = deriveCycle({ task, readiness: baseReadiness, iterations: noDecisions, syncItems });
    const planning = stageOf(stages, 'planning');
    const quality = stageOf(stages, 'quality');

    expect(planning.steps.find((row) => row.id === 'feasibility')?.note).toMatch(/^Sem produtor no Spock: /);
    expect(planning.steps.find((row) => row.id === 'tech_plan')?.note).toMatch(/plano técnico/);
    expect(quality.steps.find((row) => row.id === 'evals')?.note).toBe(syncItems[0]!.detail);
    expect(quality.steps.find((row) => row.id === 'judges')?.note).toBeNull();
    expect(quality.gaps.join(' ')).toContain('eval não executado');
  });

  it('sem a leitura do motor (ou com o passo concluído) não há motivo inventado', () => {
    const none = derive();
    expect(stageOf(none, 'quality').steps.find((row) => row.id === 'evals')?.note).toBeNull();
    const concluded = derive(done(baseTask, 'feasibility'));
    expect(stageOf(concluded, 'planning').steps.find((row) => row.id === 'feasibility')?.note).toBeNull();
  });

  it('sem o campo de quem alimenta (motor mais velho), o passo não inventa um dono', () => {
    const readiness = baseReadiness.map(({ feed: _feed, ...item }) => item);
    const row = stageOf(derive(baseTask, noDecisions, readiness), 'engineering').steps[0]!;
    expect(row.feed).toBeNull();
  });

  it('artefato substituído não conta como evidência', () => {
    const task = withArtifacts(baseTask, [
      { stepId: 'context', kind: 'context_package', superseded: true, facts: { sources: '1' } }
    ]);
    expect(stageOf(derive(task), 'engineering').evidence).toEqual([]);
  });

  it('a evidência mostra o artefato com os fatos curtos, a base e quem registrou', () => {
    const task = withArtifacts(baseTask, [
      {
        stepId: 'context',
        kind: 'context_package',
        basis: 'observed',
        registeredBy: 'engine',
        facts: { sources: '2', omitted: '1' }
      }
    ]);
    const [evidence] = stageOf(derive(task), 'engineering').evidence;
    expect(evidence).toMatchObject({ basis: 'observed', by: 'engine' });
    expect(evidence!.detail).toBe('2 fontes entregues, 1 item de fora');
  });

  describe('QA', () => {
    it('antes da implementação, espera', () => {
      const qa = stageOf(derive(), 'qa');
      expect(qa.state).toBe('pending');
      expect(qa.gaps).toEqual(['Implementação: ainda não concluída.']);
    });

    it('com a implementação feita e a passagem nunca lida, fica sem dado (não se sabe se toca a interface)', () => {
      const qa = stageOf(derive(done(baseTask, 'implementation')), 'qa');
      expect(qa.state).toBe('no_data');
      expect(qa.headline).toMatch(/não se sabe se a mudança toca a interface/);
    });

    it('passagem sem relatório: em andamento, e diz que falta ligar o relatório', () => {
      const task = withArtifacts(done(baseTask, 'implementation'), [
        {
          stepId: 'implementation',
          kind: 'qa_handoff',
          facts: { frontend: 'true', screens: '2', scenarios: '4', ready: 'true' }
        }
      ]);
      const qa = stageOf(derive(task), 'qa');
      expect(qa.state).toBe('in_progress');
      expect(qa.gaps).toEqual(['Relatório do QA: ainda não ligado à tarefa.']);
      expect(qa.evidence[0]!.detail).toBe('a mudança toca a interface, 2 telas, 4 cenários');
    });

    it('passagem com o ambiente fora do ar diz isso', () => {
      const task = withArtifacts(done(baseTask, 'implementation'), [
        { stepId: 'implementation', kind: 'qa_handoff', facts: { frontend: 'true', ready: 'false' } }
      ]);
      expect(stageOf(derive(task), 'qa').headline).toMatch(/o ambiente ainda não está/);
    });

    it('mudança sem interface dispensa a etapa e diz por quê', () => {
      const task = withArtifacts(done(baseTask, 'implementation'), [
        { stepId: 'implementation', kind: 'qa_handoff', facts: { frontend: 'false' } }
      ]);
      const qa = stageOf(derive(task), 'qa');
      expect(qa.state).toBe('dismissed');
      expect(qa.reason).toMatch(/não achou tela afetada/);
    });

    it('relatório ligado conclui a etapa, sem tirar veredito dele', () => {
      const task = withArtifacts(done(baseTask, 'implementation'), [{ stepId: 'implementation', kind: 'qa_report' }]);
      const qa = stageOf(derive(task), 'qa');
      expect(qa.state).toBe('done');
      expect(qa.headline).toMatch(/O veredito está no relatório/);
    });

    it('implementação dispensada dispensa o QA com o motivo do motor', () => {
      const task = withSteps(baseTask, {
        implementation: { applicability: 'dismissed', applicabilityReason: 'Tarefa de investigação.' }
      });
      const qa = stageOf(derive(task), 'qa');
      expect(qa.state).toBe('dismissed');
      expect(qa.reason).toBe('Tarefa de investigação.');
    });

    it('os artefatos de QA não aparecem como evidência da Engenharia', () => {
      const task = withArtifacts(done(baseTask, 'implementation'), [{ stepId: 'implementation', kind: 'qa_handoff' }]);
      expect(stageOf(derive(task), 'engineering').evidence).toEqual([]);
    });
  });

  describe('Entrega', () => {
    it('sem ler as decisões, diz que não leu e não supõe pendente', () => {
      const delivery = stageOf(derive(baseTask, null), 'delivery');
      expect(delivery.state).toBe('no_data');
      expect(delivery.headline).toBe('Não consegui ler as decisões desta tarefa agora.');
    });

    it('sem decisão e sem avaliação concluída, espera a avaliação', () => {
      const delivery = stageOf(derive(), 'delivery');
      expect(delivery.state).toBe('pending');
      expect(delivery.headline).toBe('Espera a avaliação da entrega.');
    });

    it('com a consolidação feita, espera a decisão da pessoa', () => {
      const task = done(baseTask, 'evidence_consolidation');
      const delivery = stageOf(derive(task), 'delivery');
      expect(delivery.headline).toBe('Espera a sua decisão sobre a avaliação.');
      expect(delivery.next).toBe('Decida: aprovar a avaliação do Spock, pedir alterações ou rejeitar.');
    });

    it('aprovar a avaliação conclui só a Entrega e manda o PR e o merge para o provedor', () => {
      const iterations = {
        ...baseIterations,
        decisions: [{ ...baseIterations.decisions[0]!, kind: 'approve_evaluation' as const }]
      };
      const stages = derive(baseTask, iterations);
      const delivery = stageOf(stages, 'delivery');
      expect(delivery.state).toBe('done');
      expect(delivery.headline).toContain('aprovou a avaliação do Spock');
      expect(delivery.headline).toContain('O pull request e o merge seguem no provedor.');
      expect(stageOf(stages, 'pullRequest').state).not.toBe('done');
    });

    it('rejeitar ou pedir alterações deixa a etapa em andamento com os passos reabertos', () => {
      const delivery = stageOf(derive(baseTask, baseIterations), 'delivery');
      expect(delivery.state).toBe('in_progress');
      expect(delivery.headline).toContain('os passos afetados foram reabertos');
      expect(delivery.evidence.every((item) => item.by === 'person')).toBe(true);
    });

    it('limite de iterações atingido bloqueia', () => {
      const delivery = stageOf(derive(baseTask, { ...baseIterations, exhausted: true }), 'delivery');
      expect(delivery.state).toBe('blocked');
      expect(delivery.headline).toContain(`limite de ${baseIterations.maxIterations} iterações`);
    });
  });
});

describe('currentStage', () => {
  it('é a primeira etapa que ainda pede algo', () => {
    expect(currentStage(derive())!.id).toBe('planning');
  });

  it('é nula quando nada mais pede', () => {
    const stages = derive().map((stage) => ({ ...stage, state: 'done' as const }));
    expect(currentStage(stages)).toBeNull();
  });
});

describe('emptyCycle', () => {
  it('põe as sete etapas em sem dado, nenhuma pendente ou verde', () => {
    const stages = emptyCycle('Sem tarefa.');
    expect(stages.map((stage) => stage.id)).toEqual([...STAGE_ORDER]);
    expect(new Set(stages.map((stage) => stage.state))).toEqual(new Set(['no_data']));
    expect(stages.every((stage) => stage.headline === 'Sem tarefa.')).toBe(true);
  });
});

describe('factsText', () => {
  const artifact = (kind: string, facts: Record<string, string>) =>
    withArtifacts(baseTask, [{ kind, facts }]).artifacts.at(-1)!;

  it('conta no singular e no plural e não inventa o que o motor não guardou', () => {
    expect(factsText(artifact('ticket_snapshot', { comments: '1', attachments: '2' }))).toBe('1 comentário, 2 anexos');
    expect(factsText(artifact('ticket_snapshot', {}))).toBeNull();
  });

  it('diz o veredito da revisão e a situação dos gates', () => {
    expect(factsText(artifact('review_report', { verdict: 'rejected', findings: '3' }))).toBe(
      'revisão reprovada, 3 achados'
    );
    expect(factsText(artifact('delivery_evaluation', { gates: 'needs_input', freshness: 'stale' }))).toBe(
      'gates: faltam insumos, leitura stale'
    );
  });

  it('para um estado desconhecido, mostra como veio', () => {
    expect(factsText(artifact('delivery_evaluation', { gates: 'novidade' }))).toBe('gates: novidade');
  });

  it('pull request mostra o estado e se é rascunho', () => {
    expect(factsText(artifact('pull_request', { state: 'open', draft: 'true' }))).toBe('estado open, rascunho');
  });

  it('um tipo sem texto próprio mostra até três fatos, como vieram', () => {
    expect(factsText(artifact('technical_plan', { a: '1', b: '2', c: '3', d: '4' }))).toBe('a: 1, b: 2, c: 3');
  });
});
