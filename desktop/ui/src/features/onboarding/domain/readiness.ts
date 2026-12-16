import type { HubEntry } from '@/features/connections-hub';
import type { AiTool } from '@/shared/schema';
import type { EngineStatus } from '@/shared/hooks';
import type { UsageProfileId } from '@/shared/usage-profile';

import { connectionCounts, groupConnections } from './connection-order';
import { modelRow } from './summary';

export type ReadinessState = 'checking' | 'done' | 'pending' | 'unknown';

export interface ReadinessCheck {
  id: 'engine' | 'model' | 'connections';
  label: string;
  state: ReadinessState;
  text: string;
}

export interface ReadinessInput {
  /** Fora do aplicativo desktop não há motor para conferir. */
  hosted: boolean;
  engine: EngineStatus;
  profiles: readonly UsageProfileId[];
  modelConfigured: boolean | null;
  agents: readonly AiTool[] | null;
  /** Nulo enquanto o motor não respondeu. */
  connections: readonly HubEntry[] | null;
  /** Passou o tempo de espera: o que ainda não respondeu vira "sem leitura", sem segurar a pessoa. */
  timedOut: boolean;
}

function engineCheck({ hosted, engine }: ReadinessInput): ReadinessCheck {
  const base = { id: 'engine' as const, label: 'Motor do Spock' };
  if (!hosted) return { ...base, state: 'unknown', text: 'Só no aplicativo desktop. Aqui a tela funciona sem ele.' };
  if (engine === 'ready') return { ...base, state: 'done', text: 'Pronto.' };
  if (engine === 'crashed')
    return { ...base, state: 'pending', text: 'Não respondeu. O Início mostra como tentar de novo.' };
  return { ...base, state: 'checking', text: 'Iniciando…' };
}

const LISTED = 3;

function names(entries: readonly HubEntry[]): string {
  const shown = entries.slice(0, LISTED).map((entry) => entry.name);
  const rest = entries.length - shown.length;
  return rest > 0 ? `${shown.join(', ')} e mais ${rest}` : shown.join(', ');
}

function connectionsCheck({ profiles, connections }: ReadinessInput): ReadinessCheck {
  const base = { id: 'connections' as const, label: 'Conexões dos seus perfis' };
  if (connections === null) return { ...base, state: 'checking', text: 'Conferindo…' };
  // O modelo de IA tem a linha dele: aqui ficam serviços e nuvem.
  const relevant = groupConnections(connections, profiles).relevant.filter((entry) => entry.kind !== 'model');
  const ready = relevant.filter((entry) => connectionCounts([entry]).ready > 0);
  const later = relevant.filter((entry) => !ready.includes(entry));
  if (relevant.length === 0) return { ...base, state: 'done', text: 'Nenhuma necessária para começar.' };
  const parts = [
    ready.length > 0 ? `Prontas: ${names(ready)}.` : null,
    later.length > 0 ? `Para configurar quando precisar: ${names(later)}.` : null
  ].filter(Boolean);
  return { ...base, state: later.length > 0 ? 'pending' : 'done', text: parts.join(' ') };
}

const OUTSIDE_DESKTOP = 'Só no aplicativo desktop.';

/** Modelo e conexões dependem do motor: sem ele não há o que conferir, e enquanto ele sobe a resposta ainda vem. */
function dependentChecks(input: ReadinessInput, waitingEngine: boolean): ReadinessCheck[] {
  const model = { id: 'model' as const, label: 'Modelo de IA' };
  const connections = { id: 'connections' as const, label: 'Conexões dos seus perfis' };
  const unread = !input.hosted
    ? OUTSIDE_DESKTOP
    : input.engine === 'crashed'
      ? 'Depende do motor, que não respondeu.'
      : null;
  if (unread)
    return [
      { ...model, state: 'unknown', text: unread },
      { ...connections, state: 'unknown', text: unread }
    ];
  const modelLoading = input.modelConfigured === null || input.agents === null;
  return [
    waitingEngine || modelLoading
      ? { ...model, state: 'checking', text: 'Conferindo…' }
      : { ...modelRow(input.modelConfigured, input.agents), id: 'model' },
    waitingEngine ? { ...connections, state: 'checking', text: 'Conferindo…' } : connectionsCheck(input)
  ];
}

/**
 * O que o ambiente já tem e o que fica para depois, conferido enquanto a pessoa chega ao Início. Nada aqui bloqueia: pendente
 * é informação, e quem ainda está conferindo quando o tempo acaba aparece como "sem leitura".
 */
export function readinessChecks(input: ReadinessInput): ReadinessCheck[] {
  const engine = engineCheck(input);
  const checks: ReadinessCheck[] = [engine, ...dependentChecks(input, engine.state === 'checking')];
  if (!input.timedOut) return checks;
  return checks.map((check) =>
    check.state === 'checking'
      ? { ...check, state: 'unknown', text: 'Ainda sem resposta. O Início mostra quando ficar pronto.' }
      : check
  );
}

export function stillChecking(checks: readonly ReadinessCheck[]): boolean {
  return checks.some((check) => check.state === 'checking');
}
