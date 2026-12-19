import deliveriesFixture from '@contracts/fixtures/engineering/context-deliveries-list.json';

import { contextDeliveryListSchema, type ContextDelivery } from '@/shared/schema';

/** As três entregas do contrato: fluxo interno (reaproveitada), Cursor por MCP e Claude Code por hook. */
export const DELIVERIES: ContextDelivery[] = contextDeliveryListSchema.parse(deliveriesFixture).deliveries;

export const [INTERNAL, CURSOR, CLAUDE_HOOK] = DELIVERIES as [ContextDelivery, ContextDelivery, ContextDelivery];

/** Quarenta minutos depois da entrega mais nova: tudo cai no mesmo dia e dentro das últimas 24 horas. */
export const NOW = Date.parse('2026-11-10T12:55:00.000Z');

export const delivery = (patch: Partial<ContextDelivery>): ContextDelivery => ({ ...CURSOR, ...patch });
