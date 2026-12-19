import { intentLabel } from '@/features/context';
import type { Tone } from '@/shared/components';
import type { ContextDelivery } from '@/shared/schema';

/**
 * Rótulos das palavras cruas de uma entrega de contexto (canal, cliente, classificação, atualidade, foco). Tudo é string no
 * motor: um valor que a tela ainda não conhece aparece como veio, em vez de sumir.
 */

const CHANNEL_LABEL: Readonly<Record<string, string>> = {
  'ide.mcp': 'MCP',
  'ide.resource': 'Resource MCP',
  'ide.hook': 'Hook de sessão',
  cli: 'CLI',
  internal: 'Fluxo interno',
  unspecified: 'Canal não informado'
};

export function channelLabel(channel: string): string {
  return CHANNEL_LABEL[channel] ?? channel;
}

const CLIENT_LABEL: Readonly<Record<string, string>> = {
  cursor: 'Cursor',
  'claude-code': 'Claude Code',
  codex: 'Codex'
};

/** Para quem o pacote foi: o fluxo interno não tem cliente de verdade, então ele é a ferramenta. */
export function toolLabel(delivery: Pick<ContextDelivery, 'channel' | 'client'>): string {
  if (delivery.channel === 'internal') return CHANNEL_LABEL.internal!;
  if (!delivery.client) return 'Ferramenta não informada';
  return CLIENT_LABEL[delivery.client] ?? delivery.client;
}

/** Por onde o pedido chegou, para ir ao lado da ferramenta; o fluxo interno já diz tudo no nome dela. */
export function viaLabel(delivery: Pick<ContextDelivery, 'channel'>): string | null {
  return delivery.channel === 'internal' ? null : channelLabel(delivery.channel);
}

/** "Cursor · MCP", como a linha da lista e o título do detalhe a chamam. */
export function toolWithVia(delivery: Pick<ContextDelivery, 'channel' | 'client'>): string {
  const via = viaLabel(delivery);
  return via ? `${toolLabel(delivery)} · ${via}` : toolLabel(delivery);
}

export interface ClassificationInfo {
  label: string;
  tone: Tone;
}

/** Na ordem em que o detalhe agrupa: do que a pessoa declarou ou aprovou ao que o Spock só inferiu. */
export const CLASSIFICATION_ORDER = [
  'declared',
  'approved',
  'reference',
  'discovered',
  'integration',
  'calculated',
  'inferred'
] as const;

const CLASSIFICATION: Readonly<Record<string, ClassificationInfo>> = {
  declared: { label: 'Declarado', tone: 'info' },
  approved: { label: 'Aprovado por você', tone: 'success' },
  reference: { label: 'Referência de outro projeto', tone: 'warning' },
  discovered: { label: 'Descoberto', tone: 'neutral' },
  integration: { label: 'Integração', tone: 'neutral' },
  calculated: { label: 'Calculado', tone: 'neutral' },
  inferred: { label: 'Inferido', tone: 'warning' }
};

export function classificationInfo(code: string): ClassificationInfo {
  return CLASSIFICATION[code] ?? { label: code, tone: 'neutral' };
}

const FRESHNESS_LABEL: Readonly<Record<string, string>> = {
  fresh: 'em dia',
  stale: 'desatualizado',
  unknown: 'sem data'
};

export function freshnessLabel(freshness: string): string {
  return FRESHNESS_LABEL[freshness] ?? freshness;
}

const ROLE_LABEL: Readonly<Record<string, string>> = {
  implementer: 'Implementação',
  planner: 'Planejamento',
  reviewer: 'Revisão',
  tester: 'Testes'
};

export function roleLabel(role: string): string {
  return ROLE_LABEL[role] ?? role;
}

/** O verbo que completa "pediu contexto para …", por intenção; uma intenção nova cai no nome dela. */
const INTENT_PURPOSE: Readonly<Record<string, string>> = {
  bootstrap: 'abrir a sessão',
  architecture: 'tratar de arquitetura',
  development: 'desenvolver',
  management: 'tratar de gestão',
  infrastructure: 'tratar de infraestrutura',
  delivery: 'entregar',
  investigation: 'investigar'
};

const FOCUS_KIND: Readonly<Record<string, string>> = {
  item: 'no item',
  file: 'no arquivo',
  folder: 'na pasta',
  path: 'no caminho'
};

/** "A ferramenta pediu contexto para desenvolver, com foco na pasta src/Pedidos." Só o que a entrega registra. */
export function whyDelivered(delivery: Pick<ContextDelivery, 'channel' | 'intent' | 'focus'>): string {
  const who = delivery.channel === 'internal' ? 'O fluxo interno' : 'A ferramenta';
  const purpose = INTENT_PURPOSE[delivery.intent] ?? `trabalhar em “${intentLabel(delivery.intent)}”`;
  const focus = delivery.focus
    ? `, com foco ${FOCUS_KIND[delivery.focus.kind] ?? 'em'} ${delivery.focus.value}`
    : ', sem foco definido';
  return `${who} pediu contexto para ${purpose}${focus}.`;
}
