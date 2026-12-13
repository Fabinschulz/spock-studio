import type { Tone } from '@/shared/components';
import type { DeliveryEvaluation } from '@/shared/schema';

export const INDICATOR_STATE_TEXT: Record<string, string> = {
  measured: 'Medido',
  not_measurable: 'Sem dado',
  not_implemented: 'Não implementado'
};

export const FRESHNESS_TEXT: Record<string, string> = {
  fresh: 'A avaliação confere com o código atual.',
  stale: 'O código mudou depois da revisão: a avaliação pode estar velha.',
  unknown: 'Não deu para saber se a avaliação ainda confere com o código.',
  not_applicable: 'A frescor da avaliação não se aplica a esta revisão.'
};

const GATE_STATUS: Record<string, { label: string; tone: Tone }> = {
  passed: { label: 'Passou', tone: 'success' },
  needs_input: { label: 'Falta insumo', tone: 'warning' },
  blocked: { label: 'Bloqueia', tone: 'danger' }
};

/** Um estado que esta versão não conhece aparece como veio, em tom de aviso: nunca como "passou". */
export const gateStatus = (status: string) => GATE_STATUS[status] ?? { label: status, tone: 'warning' as Tone };

const GATE_MODE: Record<string, string> = {
  informative: 'só informa',
  warning: 'avisa',
  blocking: 'impede a conclusão automática'
};

export const gateModeText = (mode: string) => GATE_MODE[mode] ?? mode;

const CONFIDENCE: Record<string, string> = { low: 'baixa', medium: 'média', high: 'alta' };
const TEST_EXECUTION: Record<string, string> = {
  passed: 'testes passaram',
  failed: 'testes falharam',
  tests_not_observed: 'testes não observados: o Spock não os roda nem sabe quem rodou'
};

export interface IndicatorRow {
  id: string;
  name: string;
  state: string;
  summary: string;
  reason: string | null;
  method: string;
  limitations: string[];
}

/** Uma linha por indicador, na ordem do motor. O resumo só usa números que o indicador trouxe; sem medida, diz "sem dado". */
export function indicatorRows(evaluation: DeliveryEvaluation): IndicatorRow[] {
  const { coverage, plan, tests, code, risk, confidence, similarity } = evaluation.indicators;
  const measured = (indicator: { state: string }) => indicator.state === 'measured';
  const summary = (indicator: { state: string }, text: string) => (measured(indicator) ? text : 'sem dado');
  const rows: [
    { id: string; name: string; state: string; reason: string | null; method: string; limitations: string[] },
    string
  ][] = [
    [coverage, summary(coverage, `${coverage.covered} de ${coverage.total} critérios cobertos`)],
    [plan, summary(plan, `${plan.touched} de ${plan.mappable} passos do plano tocados`)],
    [
      tests,
      summary(
        tests,
        `${TEST_EXECUTION[tests.execution] ?? tests.execution}; ${tests.productionWithTest} de ${tests.productionFilesChanged} arquivos de produção com teste`
      )
    ],
    [code, summary(code, `${code.findings} achados, ${code.open} em aberto`)],
    [risk, summary(risk, `${risk.total} riscos residuais registrados`)],
    [confidence, summary(confidence, `confiança ${CONFIDENCE[confidence.level] ?? confidence.level}`)],
    [similarity, summary(similarity, 'sem cálculo')]
  ];
  return rows.map(([indicator, text]) => ({
    id: indicator.id,
    name: indicator.name,
    state: indicator.state,
    summary: text,
    reason: indicator.reason,
    method: indicator.method,
    limitations: indicator.limitations
  }));
}
