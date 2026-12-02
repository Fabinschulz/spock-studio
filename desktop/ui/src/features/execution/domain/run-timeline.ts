import { z } from 'zod';

import { approvalAutoGrantedDataSchema, type TimelineEvent, type WorkflowSnapshot } from '@/shared/schema';

import { agentLabel } from './run-workspace';

export type { TimelineEvent };

export type RunView = {
  snapshot: WorkflowSnapshot;
  events: TimelineEvent[];
  lastSeq: number;
};

export function fromSnapshot(snapshot: WorkflowSnapshot, previous?: RunView): RunView {
  const events = mergeEvents(previous?.events ?? [], snapshot.events);
  const lastSeq = Math.max(previous?.lastSeq ?? -1, snapshot.lastSeq, ...events.map((event) => event.seq));
  return { snapshot, events, lastSeq: Number.isFinite(lastSeq) ? lastSeq : -1 };
}

export type LiveOutcome = { view: RunView; gap: boolean };

/**
 * Um evento ao vivo entra só se for o próximo número. Repetido ou atrasado é ignorado; se pular números, a página pede
 * ao motor o que faltou (`run.snapshot` com `sinceSeq`) em vez de mostrar uma sequência com buraco.
 */
export function applyLive(view: RunView, event: TimelineEvent): LiveOutcome {
  if (event.seq <= view.lastSeq) return { view, gap: false };
  if (event.seq > view.lastSeq + 1) return { view, gap: true };
  const state = stateFrom(event) ?? view.snapshot.state;
  return {
    view: { snapshot: { ...view.snapshot, state }, events: [...view.events, event], lastSeq: event.seq },
    gap: false
  };
}

function stateFrom(event: TimelineEvent): string | null {
  if (event.type !== 'run.state' && event.type !== 'run.completed') return null;
  return typeof event.data.state === 'string' ? event.data.state : null;
}

function mergeEvents(current: TimelineEvent[], incoming: TimelineEvent[]): TimelineEvent[] {
  const bySeq = new Map<number, TimelineEvent>();
  for (const event of [...current, ...incoming]) bySeq.set(event.seq, event);
  return [...bySeq.values()].sort((a, b) => a.seq - b.seq);
}

/**
 * Só o que a política mostra, nunca o conteúdo da ação. `alwaysAllowable` é o sinal do motor de que uma regra "sempre
 * permitir" pode cobrir a ação: a tela não repete a lista de tipos permitidos.
 */
export type PendingApproval = {
  approvalId: string;
  actions: { id: string; kind: string; summary: string; target: string | null; alwaysAllowable: boolean }[];
};

const pendingActionSchema = z.object({
  id: z.string(),
  kind: z.string(),
  summary: z.string(),
  target: z.string().optional(),
  alwaysAllowable: z.literal(true).optional()
});

const approvalDataSchema = z.object({ approvalId: z.string(), actions: z.array(pendingActionSchema).default([]) });

const APPROVAL_EVENTS = ['approval.required', 'approval.auto_granted'];

/** A pausa mais recente que ainda espera a pessoa; uma aprovada por regra depois dela não espera ninguém. */
export function pendingApproval(events: readonly TimelineEvent[]): PendingApproval | null {
  const latest = [...events].reverse().find((event) => APPROVAL_EVENTS.includes(event.type));
  const parsed = latest?.type === 'approval.required' ? approvalDataSchema.safeParse(latest.data) : null;
  if (!parsed?.success) return null;
  return {
    approvalId: parsed.data.approvalId,
    actions: parsed.data.actions.map(({ target, alwaysAllowable, ...action }) => ({
      ...action,
      target: target ?? null,
      alwaysAllowable: alwaysAllowable === true
    }))
  };
}

/**
 * "Sempre permitir" só é oferecido quando toda ação da pausa é cobrível por regra: o casamento do motor é tudo ou nada,
 * então oferecer a regra com uma ação fora dela seria prometer uma dispensa que não acontece.
 */
export function offersAlwaysAllow(pending: PendingApproval | null): boolean {
  return pending !== null && pending.actions.length > 0 && pending.actions.every((action) => action.alwaysAllowable);
}

/** Os tipos de ação que a regra cobriria, entre as ações que a pessoa marcou para executar. */
export function alwaysAllowKinds(pending: PendingApproval | null, chosen: readonly string[]): string[] {
  if (!pending || !offersAlwaysAllow(pending)) return [];
  return [...new Set(pending.actions.filter((action) => chosen.includes(action.id)).map((action) => action.kind))];
}

function autoGrantedText(data: TimelineEvent['data']): string {
  const granted = approvalAutoGrantedDataSchema.safeParse(data);
  return granted.success
    ? `Aprovada pela regra "sempre permitir" ${granted.data.ruleIds.join(', ')}, sem esperar por você`
    : 'Aprovada por uma regra "sempre permitir", sem esperar por você';
}

/** Eventos internos (estado da execução) e desconhecidos ficam de fora. */
export function describeEvent(event: TimelineEvent): string | null {
  const agent = typeof event.data.agentId === 'string' ? agentLabel(event.data.agentId) : 'Agente';
  switch (event.type) {
    case 'workflow.started':
      return 'Execução iniciada';
    case 'context.retrieval.started':
      return 'Buscando contexto no projeto';
    case 'context.retrieved':
      return typeof event.data.filePath === 'string'
        ? `Trecho recuperado de ${event.data.filePath}`
        : 'Trecho recuperado';
    case 'agent.started':
      return `${agent} começou`;
    case 'agent.completed':
      return `${agent} concluiu`;
    case 'eval.started':
      return event.data.kind === 'model' ? 'Avaliando o resultado com o juiz por modelo' : null;
    case 'eval.completed':
      if (event.data.kind !== 'model') return null;
      if (event.data.outcome === 'passed') return 'Avaliação por modelo registrada: aprovada nos critérios';
      if (event.data.outcome === 'failed') return 'Avaliação por modelo registrada: abaixo do mínimo em algum critério';
      return 'O juiz por modelo não rodou';
    case 'approval.required':
      return 'Aprovação necessária para continuar';
    case 'approval.auto_granted':
      return autoGrantedText(event.data);
    case 'workflow.interrupted':
      return 'Pausado aguardando aprovação';
    case 'workflow.completed':
      return 'Workflow concluído';
    case 'workflow.failed':
      return 'Workflow falhou';
    default:
      return null;
  }
}
