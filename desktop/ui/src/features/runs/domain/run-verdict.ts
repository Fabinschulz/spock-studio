import type { Tone } from '@/shared/components';
import type { RunItem } from '@/shared/schema';

/**
 * Como a tela fala do veredito de uma execução. Cada fonte tem a sua régua (revisão de código em apply, juiz em workflow)
 * e nunca se soma nem se compara com a outra: por isso o texto sempre diz a fonte.
 */
export interface VerdictView {
  /** Nulo só em "não se aplica", que não tem fonte. */
  source: string | null;
  sourceLabel: string | null;
  /** O resultado dentro da fonte: "Aprovada", "Abaixo do mínimo", "Sem veredito"... */
  label: string;
  /** Fonte e resultado juntos, o que a linha escreve. */
  text: string;
  tone: Tone;
  help: string;
  /** Falso em "não se aplica", em "sem veredito" e quando a fonte não rodou. */
  hasVerdict: boolean;
  /** A revisão pode ter sido podada no motor: o id existir não garante que o detalhe ainda abre. */
  reviewId: string | null;
}

export const NOT_APPLICABLE_LABEL = 'Não se aplica';
export const NO_VERDICT_LABEL = 'Sem veredito';

const SOURCE_LABEL: Record<string, string> = {
  code_review: 'Revisão de código',
  judge: 'Avaliação por modelo'
};

export const VERDICT_SOURCE_HELP: Record<string, string> = {
  code_review:
    'Veredito da revisão ao fim da execução. A revisão lê a pasta de trabalho inteira, não só o que esta execução escreveu.',
  judge: 'A avaliação por modelo julga o plano e a resposta, não o código, e não decide o resultado da execução.'
};

const CODE_REVIEW_STATUS: Record<string, { label: string; tone: Tone }> = {
  approved: { label: 'Aprovada', tone: 'success' },
  approved_with_warnings: { label: 'Aprovada com ressalvas', tone: 'warning' },
  rejected: { label: 'Reprovada', tone: 'danger' },
  inconclusive: { label: 'Inconclusiva', tone: 'neutral' },
  not_run: { label: 'Não rodou', tone: 'neutral' }
};

// "Abaixo do mínimo" é aviso, não falha: o juiz não decide o resultado.
const JUDGE_STATUS: Record<string, { label: string; tone: Tone }> = {
  passed: { label: 'Atingiu o mínimo', tone: 'success' },
  below_minimum: { label: 'Abaixo do mínimo', tone: 'warning' },
  not_run: { label: 'Não rodou', tone: 'neutral' }
};

const STATUS_BY_SOURCE: Record<string, Record<string, { label: string; tone: Tone }>> = {
  code_review: CODE_REVIEW_STATUS,
  judge: JUDGE_STATUS
};

/** O nome da fonte como a tela o escreve; uma fonte nova do motor aparece como veio. */
export function verdictSourceLabel(source: string): string {
  return SOURCE_LABEL[source] ?? source;
}

/** O resultado dentro da fonte ("Aprovada", "Abaixo do mínimo", "Sem veredito"); um status novo do motor aparece como veio. */
export function verdictStatusLabel(source: string, status: string): string {
  if (status === 'none') return NO_VERDICT_LABEL;
  return STATUS_BY_SOURCE[source]?.[status]?.label ?? status;
}

const NO_VERDICT_HELP: Record<string, string> = {
  code_review:
    'Esta execução não guardou veredito: o diário é antigo, a revisão estava desligada ou a execução parou antes dela.',
  judge: 'Esta execução não guardou avaliação por modelo: o diário é antigo ou a execução não chegou a avaliar.'
};

const NOT_APPLICABLE_HELP =
  'Só execuções de aplicar mudanças e de workflow têm veredito. Este tipo de execução nunca tem, e isso é diferente de não ter recebido um.';

/**
 * Nulo quando o motor não informou o campo (motor anterior a ele): sem dado, nada a mostrar. "Não se aplica" (`verdict`
 * nulo) e "sem veredito" (`status: none`) são coisas diferentes e têm textos diferentes.
 */
export function describeVerdict(run: Pick<RunItem, 'verdict'>): VerdictView | null {
  const verdict = run.verdict;
  if (verdict === undefined) return null;

  if (verdict === null) {
    return {
      source: null,
      sourceLabel: null,
      label: NOT_APPLICABLE_LABEL,
      text: NOT_APPLICABLE_LABEL,
      tone: 'neutral',
      help: NOT_APPLICABLE_HELP,
      hasVerdict: false,
      reviewId: null
    };
  }

  const sourceLabel = SOURCE_LABEL[verdict.source] ?? verdict.source;
  const sourceHelp = VERDICT_SOURCE_HELP[verdict.source] ?? '';

  if (verdict.status === 'none') {
    return {
      source: verdict.source,
      sourceLabel,
      label: NO_VERDICT_LABEL,
      text: `${sourceLabel}: ${NO_VERDICT_LABEL}`,
      tone: 'neutral',
      help: NO_VERDICT_HELP[verdict.source] ?? 'Esta execução não guardou veredito.',
      hasVerdict: false,
      reviewId: null
    };
  }

  // Um status que o motor criou depois desta tela aparece como veio, sem derrubar a linha.
  const known = STATUS_BY_SOURCE[verdict.source]?.[verdict.status];
  const label = known?.label ?? verdict.status;
  return {
    source: verdict.source,
    sourceLabel,
    label,
    text: `${sourceLabel}: ${label}`,
    tone: known?.tone ?? 'neutral',
    help: sourceHelp,
    hasVerdict: verdict.status !== 'not_run',
    reviewId: verdict.reviewId ?? null
  };
}
