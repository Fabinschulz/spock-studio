import type { Tone } from '@/shared/components';
import type { ConnectionHealth } from '@/shared/schema';

// Falhas que passam sozinhas (limite, provedor fora do ar, prazo) não pedem uma ação da pessoa: avisam, não alarmam.
const PASSING = new Set(['rate_limited', 'provider_unavailable', 'timeout']);

/** A cor do selo pelo estado que o motor mandou: a mesma para serviços, nuvem e modelos. */
export function healthTone(health: ConnectionHealth): Tone {
  if (health.state === 'ok') return 'success';
  if (health.state === 'disconnected' || health.reason === 'untested') return 'neutral';
  return health.reason !== null && PASSING.has(health.reason) ? 'warning' : 'danger';
}
