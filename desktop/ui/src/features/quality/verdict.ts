import type { ReviewVerdict } from '@/shared/schema';
import type { Tone } from '@mariliz/ui-kit';

export const VERDICT: Record<ReviewVerdict, { tone: Tone; label: string }> = {
  approved: { tone: 'success', label: 'Aprovada' },
  approved_with_warnings: { tone: 'warning', label: 'Aprovada com ressalvas' },
  rejected: { tone: 'danger', label: 'Reprovada' },
  inconclusive: { tone: 'warning', label: 'Inconclusiva' },
  not_run: { tone: 'neutral', label: 'Não executada' }
};
