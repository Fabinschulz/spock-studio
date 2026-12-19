import type { StatusGlyphState } from '@/shared/components/ui';
import { isActiveRun, type RunSummary } from '@/shared/schema';
import { runEffectLabel } from '@/shared/utils';
import type { Tone } from '@mariliz/ui-kit';

/** O efeito da execução em uma coluna: o que ela fez no projeto, ou "Sem dado" enquanto ainda não terminou. */
export function runEffectText(run: RunSummary): string {
  const effect = runEffectLabel(run);
  if (effect) return effect.charAt(0).toUpperCase() + effect.slice(1);
  return isActiveRun(run.state) ? 'Sem dado' : 'Nada alterado';
}

const GLYPH: Record<string, StatusGlyphState> = {
  awaiting_approval: 'pending',
  running: 'running',
  validating: 'running',
  completed: 'done',
  completed_with_limitations: 'warning',
  failed: 'failed',
  requires_intervention: 'warning',
  cancelled: 'skipped'
};

const TONE: Record<string, Tone> = {
  awaiting_approval: 'info',
  running: 'info',
  validating: 'info',
  completed: 'success',
  completed_with_limitations: 'warning',
  failed: 'danger',
  requires_intervention: 'warning',
  cancelled: 'neutral'
};

/** Um estado novo do motor aparece como pendente e neutro, com o nome que veio, até ganhar forma própria. */
export const runStateGlyph = (state: string): StatusGlyphState => GLYPH[state] ?? 'pending';
export const runStateTone = (state: string): Tone => TONE[state] ?? 'neutral';
