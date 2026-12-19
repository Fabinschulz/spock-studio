import type { WorkflowSnapshot } from '@/shared/schema';

export type Evaluation = NonNullable<NonNullable<WorkflowSnapshot['result']>['evaluation']>;

type Limitation = { code: string; message: string };

/** Nota mínima por critério (critérios versão 1); abaixo dela a opinião é "abaixo do mínimo". Igual a PASSING_SCORE no motor. */
export const PASSING_SCORE = 3;
export const MAX_SCORE = 5;

const CRITERION_LABEL: Record<string, string> = {
  plan_quality: 'Qualidade do plano',
  context_fit: 'Uso do conteúdo do projeto',
  request_fit: 'Atendimento ao pedido',
  architecture_coherence: 'Coerência arquitetural'
};

const JUDGE_NOT_RUN = 'JUDGE_NOT_RUN';
const NOT_RUN_FALLBACK = 'Esta avaliação não foi executada.';

export type VerificationStatus = 'passed' | 'below-minimum' | 'not-run';

export interface CriterionScore {
  criterion: string;
  label: string;
  score: number;
  passing: boolean;
}

/** Uma verificação registrada na execução. Hoje só o juiz por modelo existe, mas a tela desenha uma linha por item. */
export interface Verification {
  id: string;
  label: string;
  status: VerificationStatus;
  /** Por que não rodou; só existe no estado `not-run`. */
  reason: string | null;
  tokens: number;
  scores: CriterionScore[];
  rationale: string;
  model: string;
  modelVersion: string;
  criteriaVersion: string;
}

export const criterionLabel = (criterion: string): string => CRITERION_LABEL[criterion] ?? criterion;

/** Sem a limitação do motor, a tela ainda diz que não rodou, em vez de calar. */
function notRunReason(limitations: readonly Limitation[]): string {
  return limitations.find((item) => item.code === JUDGE_NOT_RUN)?.message ?? NOT_RUN_FALLBACK;
}

function modelJudge(evaluation: Evaluation, limitations: readonly Limitation[]): Verification {
  const { judgment } = evaluation;
  const base = { id: 'model-judge', label: 'Avaliação por modelo', tokens: evaluation.tokens };

  if (evaluation.judge === 'not_run' || !judgment) {
    return {
      ...base,
      status: 'not-run',
      reason: notRunReason(limitations),
      scores: [],
      rationale: '',
      model: '',
      modelVersion: '',
      criteriaVersion: ''
    };
  }

  return {
    ...base,
    status: evaluation.judge === 'passed' ? 'passed' : 'below-minimum',
    reason: null,
    scores: Object.entries(judgment.scores).map(([criterion, score]) => ({
      criterion,
      label: criterionLabel(criterion),
      score,
      passing: score >= PASSING_SCORE
    })),
    rationale: judgment.rationale,
    model: judgment.model,
    modelVersion: judgment.modelVersion,
    criteriaVersion: judgment.criteriaVersion
  };
}

/** Ao entrarem outros juízes no contrato, cada um vira mais um item aqui; a tela não muda. */
export function deriveVerifications(
  evaluation: Evaluation | undefined,
  limitations: readonly Limitation[]
): Verification[] {
  return evaluation ? [modelJudge(evaluation, limitations)] : [];
}
