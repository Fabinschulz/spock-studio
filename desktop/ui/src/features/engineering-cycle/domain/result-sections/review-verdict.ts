import type { Polarity } from '../delivery-result-types';

const REVIEW_VERDICT: Record<string, { text: string; polarity: Polarity }> = {
  approved: { text: 'aprovada', polarity: 'good' },
  approved_with_warnings: { text: 'aprovada com ressalvas', polarity: 'attention' },
  rejected: { text: 'reprovada', polarity: 'bad' },
  inconclusive: { text: 'inconclusiva', polarity: 'attention' },
  not_run: { text: 'não executada', polarity: 'attention' }
};

/** O parecer da revisão em texto e polaridade; um valor que o Spock não conhece aparece como veio, em atenção. */
export const verdictOf = (value: string | undefined) =>
  value === undefined ? null : (REVIEW_VERDICT[value] ?? { text: value, polarity: 'attention' as Polarity });
