import type { DeliveryEvaluation } from '@/shared/schema';

import { FRESHNESS_TEXT, gateStatus } from './delivery-evaluation';
import {
  indicator,
  meaning,
  noData,
  plural,
  section,
  type DetailList,
  type Indicator,
  type Polarity,
  type Reading,
  type ResultSection
} from './delivery-result-types';

/**
 * Tudo que o painel de resultado lê da avaliação da entrega (`quality.delivery.evaluate`): cobertura dos critérios, passos do plano,
 * confiança, gates e riscos. Cada indicador do motor chega medido ou não: o que não foi medido é "Sem dado" com o motivo do motor.
 */
type Evaluation = Reading<DeliveryEvaluation>;
type Measurable = { state: string; reason: string | null; limitations: string[] };

const CONFIDENCE_TEXT: Record<string, string> = { low: 'baixa', medium: 'média', high: 'alta' };

/** Por que não há avaliação para ler: sem revisão, lendo ainda, ou o motor não respondeu. Três motivos, três frases. */
export function evaluationGap(reading: Evaluation): { value: string; note: string } | null {
  switch (reading.state) {
    case 'ready':
      return null;
    case 'loading':
      return { value: 'Lendo…', note: 'Lendo a avaliação da entrega.' };
    case 'unavailable':
      return { value: 'Sem dado', note: 'Não consegui ler a avaliação da entrega agora.' };
    case 'absent':
      return {
        value: 'Sem dado',
        note: 'Ainda não há revisão de código registrada: sem ela a avaliação não tem o que medir.'
      };
  }
}

interface Built {
  value: string;
  note?: string | null;
  polarity?: Polarity;
}

const measured = (item: Measurable) => item.state === 'measured';
const limits = (item: Measurable) => (item.limitations.length > 0 ? ` ${item.limitations.join(' ')}` : '');

/** Monta o indicador de uma medida da avaliação; sem leitura ou sem medida, vira "Sem dado" com o porquê. */
function measuredIndicator<T extends Measurable>(
  reading: Evaluation,
  pick: (evaluation: DeliveryEvaluation) => T,
  spec: { id: string; label: string; what: string; limit: string },
  build: (item: T) => Built
): Indicator {
  const help = meaning(spec.what, spec.limit);
  const gap = evaluationGap(reading);
  if (gap) return noData(spec.id, spec.label, help, gap.note, gap.value);
  if (reading.state !== 'ready') return noData(spec.id, spec.label, help, 'Sem leitura.');
  const item = pick(reading.value);
  if (!measured(item)) {
    return noData(spec.id, spec.label, help + limits(item), item.reason ?? 'O motor não mediu este indicador.');
  }
  const built = build(item);
  return indicator({
    id: spec.id,
    label: spec.label,
    origin: 'observed',
    help: help + limits(item),
    ...built
  });
}

const TOTAL_INDICATORS = 6;

export function coverageSection(evaluation: Evaluation): ResultSection {
  const criteria = measuredIndicator(
    evaluation,
    (item) => item.indicators.coverage,
    {
      id: 'criteria',
      label: 'Critérios de aceitação atendidos',
      what: 'Quantos critérios de aceitação da tarefa o Spock achou atendidos pela mudança, cada um com a evidência que o motor registrou (linha adicionada no diff ou arquivo de teste alterado).',
      limit:
        'atender um critério no diff não prova que o comportamento está correto em produção; só a execução dos testes e a revisão de uma pessoa fazem isso.'
    },
    (item) => {
      if (item.total === 0)
        return {
          value: 'Nenhum critério encontrado',
          note: 'Sem critério de aceitação, nada é medido nem dado por atendido.'
        };
      return {
        value: `${item.covered} de ${item.total} critérios`,
        polarity: item.covered === item.total ? 'good' : 'attention',
        note:
          item.criteriaOrigin === 'inferred'
            ? 'Critérios inferidos do texto da tarefa, não informados por uma pessoa: leitura menos firme.'
            : null
      };
    }
  );
  const lists: DetailList[] = [];
  if (evaluation.state === 'ready' && measured(evaluation.value.indicators.coverage)) {
    const items = evaluation.value.indicators.coverage.items;
    lists.push(
      {
        id: 'criteria-pending',
        title: 'Critérios pendentes',
        items: items.filter((item) => !item.covered).map((item) => `${item.text}: ${item.reason}`)
      },
      {
        id: 'criteria-met',
        title: 'Critérios atendidos',
        items: items.filter((item) => item.covered).map((item) => `${item.text}: ${item.reason}`)
      }
    );
  }
  return section('coverage', 'Cobertura', 'Quanto dos critérios de aceitação foi atendido.', [criteria], lists);
}

/** O passo do plano tocado é progresso do trabalho, não cobertura de critério: fica na seção de Progresso. */
export function planIndicator(evaluation: Evaluation): Indicator {
  return measuredIndicator(
    evaluation,
    (item) => item.indicators.plan,
    {
      id: 'plan',
      label: 'Passos do plano tocados',
      what: 'Quantos passos do plano técnico que apontam arquivos tiveram algum desses arquivos alterado.',
      limit:
        'mexer no arquivo não quer dizer que o passo foi feito por inteiro, e passo sem arquivo declarado não é contado.'
    },
    (item) => ({ value: `${item.touched} de ${item.mappable} passos do plano`, polarity: 'neutral' })
  );
}

export function planLists(evaluation: Evaluation): DetailList[] {
  if (evaluation.state !== 'ready' || !measured(evaluation.value.indicators.plan)) return [];
  const plan = evaluation.value.indicators.plan;
  return [
    {
      id: 'plan-steps',
      title: 'Passos do plano e arquivos',
      items: plan.stepResults.map(
        (step) => `${step.title}: ${step.state}${step.files.length > 0 ? ` (${step.files.join(', ')})` : ''}`
      )
    },
    { id: 'plan-extra', title: 'Arquivos fora do plano', items: plan.extraScope }
  ];
}

export function confidenceSection(evaluation: Evaluation): ResultSection {
  const confidence = measuredIndicator(
    evaluation,
    (item) => item.indicators.confidence,
    {
      id: 'confidence',
      label: 'Confiança na avaliação',
      what: 'Quanto esta avaliação merece ser levada a sério, conforme quantos indicadores puderam ser medidos e de que fonte.',
      limit:
        'não é a chance de a entrega estar certa nem uma garantia de funcionamento: avalia a avaliação, não o código.'
    },
    (item) => ({
      value: `Confiança ${CONFIDENCE_TEXT[item.level] ?? item.level}`,
      // Confiança alta avalia a avaliação, não o código: verde aqui seria lido como "a entrega está boa".
      polarity: item.level === 'high' ? 'neutral' : 'attention'
    })
  );
  const lists: DetailList[] = [];
  const indicators: Indicator[] = [confidence];

  if (evaluation.state === 'ready') {
    const { value } = evaluation;
    if (measured(value.indicators.confidence))
      lists.push({
        id: 'confidence-factors',
        title: 'O que pesou na confiança',
        items: value.indicators.confidence.factors.map((factor) => `${factor.name}: ${factor.effect}. ${factor.detail}`)
      });

    indicators.push(
      indicator({
        id: 'freshness',
        label: 'Atualidade da avaliação',
        value: FRESHNESS_TEXT[value.freshness] ?? `Leitura: ${value.freshness}`,
        origin: 'observed',
        polarity: value.freshness === 'fresh' ? 'good' : value.freshness === 'stale' ? 'bad' : 'attention',
        help: meaning(
          'Se o código mudou depois da revisão em que a avaliação se baseia.',
          'só compara a revisão com o estado do código no momento da leitura.'
        )
      })
    );

    const results = value.gates.results;
    const count = (status: string) => results.filter((gate) => gate.status === status).length;
    indicators.push(
      indicator({
        id: 'gates',
        label: 'Gates da avaliação',
        value:
          results.length === 0
            ? 'Nenhum gate avaliado'
            : `${plural(count('passed'), 'passou', 'passaram')} · ${count('needs_input')} sem insumo · ${plural(count('blocked'), 'bloqueia', 'bloqueiam')}`,
        origin: results.length === 0 ? 'no_data' : 'observed',
        polarity: count('blocked') > 0 ? 'bad' : count('needs_input') > 0 ? 'attention' : 'good',
        help: meaning(
          'Regras de entrega (DG-001 a DG-007) conferidas sobre a avaliação: critérios presentes, revisão atual, achado crítico aberto, testes observados, evidência por critério, escopo dentro do plano e telas conferidas.',
          'gate bloqueado impede a conclusão automática da tarefa pelo Spock, mas não bloqueia o PR nem o merge no provedor.'
        ),
        note: value.gates.blocksAutomaticCompletion
          ? 'Há gate que impede a conclusão automática pelo Spock; o PR e o merge seguem no provedor.'
          : null
      })
    );
    lists.push({
      id: 'gates-list',
      title: 'Cada gate',
      items: results.map(
        (gate) =>
          `${gate.id} ${gate.name}: ${gateStatus(gate.status).label}. Observado: ${gate.observed}. Limite: ${gate.limit}.`
      )
    });

    const states = measuredStates(value);
    const measuredCount = states.filter((entry) => entry.measured).length;
    indicators.push(
      indicator({
        id: 'completeness',
        label: 'Indicadores medidos',
        value: `${measuredCount} de ${TOTAL_INDICATORS}`,
        origin: 'observed',
        polarity: measuredCount === TOTAL_INDICATORS ? 'neutral' : 'attention',
        help: meaning(
          'Quantos dos seis indicadores da avaliação (critérios, plano, testes, revisão, riscos e confiança) o motor conseguiu medir.',
          'é uma contagem do que havia para medir, não uma nota; indicador sem medida fica sem dado, nunca entra como zero.'
        ),
        note: measuredCount < TOTAL_INDICATORS ? 'Avaliação incompleta: veja o que ficou sem medida em Riscos.' : null
      })
    );
  } else {
    const gap = evaluationGap(evaluation)!;
    indicators.push(
      noData(
        'gates',
        'Gates da avaliação',
        meaning('Regras de entrega (DG-001 a DG-007).', 'só existem com a avaliação da entrega lida.'),
        gap.note,
        gap.value
      )
    );
  }
  return section(
    'confidence',
    'Confiança',
    'Quanto a avaliação se apoia nas evidências disponíveis.',
    indicators,
    lists
  );
}

interface MeasuredState {
  name: string;
  measured: boolean;
  reason: string | null;
}

function measuredStates(evaluation: DeliveryEvaluation): MeasuredState[] {
  const { coverage, plan, tests, code, risk, confidence } = evaluation.indicators;
  return [coverage, plan, tests, code, risk, confidence].map((item) => ({
    name: item.name,
    measured: measured(item),
    reason: item.reason
  }));
}

export function riskLists(evaluation: Evaluation): { indicators: Indicator[]; lists: DetailList[] } {
  if (evaluation.state !== 'ready') return { indicators: [], lists: [] };
  const { value } = evaluation;
  const indicators: Indicator[] = [];
  const lists: DetailList[] = [];
  const { risk, tests } = value.indicators;

  if (measured(risk)) {
    indicators.push(
      indicator({
        id: 'residual',
        label: 'Riscos residuais registrados',
        value: risk.total === 0 ? 'Nenhum registrado' : plural(risk.total, 'risco', 'riscos'),
        origin: 'observed',
        polarity: risk.total === 0 ? 'neutral' : 'attention',
        help: meaning(
          'Os riscos que a avaliação registrou para esta entrega (por exemplo, arquivo de produção sem teste ou teste removido).',
          'conta só o que o motor consegue ver; "nenhum registrado" não quer dizer que não haja risco.'
        )
      })
    );
    lists.push({
      id: 'risk-items',
      title: 'Riscos registrados',
      items: risk.items.map((item) => `${item.kind}: ${item.description}`)
    });
  } else {
    indicators.push(
      noData(
        'residual',
        'Riscos residuais registrados',
        meaning('Os riscos que a avaliação registrou.', 'sem a medida, não se sabe se há risco.'),
        risk.reason ?? 'O motor não mediu este indicador.'
      )
    );
  }

  const missing = measuredStates(value).filter((entry) => !entry.measured);
  indicators.push(
    indicator({
      id: 'unmeasured',
      label: 'Pontos não verificados',
      value: missing.length === 0 ? 'Nenhum' : plural(missing.length, 'indicador sem medida', 'indicadores sem medida'),
      origin: 'observed',
      polarity: missing.length === 0 ? 'neutral' : 'attention',
      help: meaning(
        'Indicadores da avaliação que o motor não conseguiu medir por falta de insumo.',
        'sem medida não é o mesmo que sem problema.'
      )
    })
  );
  lists.push({
    id: 'unmeasured-list',
    title: 'Sem medida',
    items: missing.map((entry) => `${entry.name}: ${entry.reason ?? 'o motor não informou o motivo.'}`)
  });

  if (measured(tests)) {
    lists.push(
      {
        id: 'without-test',
        title: 'Arquivos de produção sem teste',
        items: tests.productionWithoutTest
      },
      { id: 'deleted-tests', title: 'Testes removidos', items: tests.deletedTestFiles },
      { id: 'regressions', title: 'Sinais de regressão', items: tests.regressionFindings }
    );
  }
  lists.push({ id: 'limitations', title: 'Limites da avaliação', items: value.limitations });
  return { indicators, lists };
}
