import { RUN_KINDS, type RunKind } from '@/shared/schema';
import { runKindLabel } from '@/shared/utils';

export type RunKindGroup = 'requests' | 'settings';

/** Configurar o projeto é um histórico à parte do que se pede ao Spock: a tela os separa em dois grupos. */
const SETTINGS_KINDS: readonly RunKind[] = ['apply', 'validate', 'revert'];

export const KIND_GROUP_LABEL: Record<RunKindGroup, string> = { requests: 'Pedidos', settings: 'Configurações' };

export const kindsOfGroup = (group: RunKindGroup): readonly RunKind[] =>
  group === 'settings' ? SETTINGS_KINDS : RUN_KINDS.filter((kind) => !SETTINGS_KINDS.includes(kind));

/** Um tipo que o motor criou depois desta tela (e que ela não conhece) conta como pedido. */
export const groupOfKind = (kind: string): RunKindGroup =>
  (SETTINGS_KINDS as readonly string[]).includes(kind) ? 'settings' : 'requests';

export const kindOptions = (group: RunKindGroup | null) =>
  (group === null ? RUN_KINDS : kindsOfGroup(group)).map((kind) => ({ value: kind, label: runKindLabel(kind) }));
