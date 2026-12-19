import { describe, expect, it } from 'vitest';

import {
  channelLabel,
  classificationInfo,
  freshnessLabel,
  roleLabel,
  toolLabel,
  toolWithVia,
  viaLabel,
  whyDelivered
} from '../../domain/delivery-labels';
import { CLAUDE_HOOK, CURSOR, delivery, INTERNAL } from '../support/delivery-data';

describe('ferramenta e canal', () => {
  it('nomeia a ferramenta pelo cliente e deixa o canal ao lado', () => {
    expect(toolLabel(CURSOR)).toBe('Cursor');
    expect(toolWithVia(CURSOR)).toBe('Cursor · MCP');
    expect(toolWithVia(CLAUDE_HOOK)).toBe('Claude Code · Hook de sessão');
  });

  it('o fluxo interno é a ferramenta e não repete o canal', () => {
    expect(toolLabel(INTERNAL)).toBe('Fluxo interno');
    expect(viaLabel(INTERNAL)).toBeNull();
    expect(toolWithVia(INTERNAL)).toBe('Fluxo interno');
  });

  it('um cliente ou canal que a tela não conhece aparece como veio; sem cliente, diz que não foi informado', () => {
    expect(toolLabel(delivery({ client: 'zed' }))).toBe('zed');
    expect(toolLabel(delivery({ client: null }))).toBe('Ferramenta não informada');
    expect(channelLabel('novo.canal')).toBe('novo.canal');
  });
});

describe('classificação, atualidade e papel', () => {
  it('traduz as classificações conhecidas e deixa a desconhecida como veio', () => {
    expect(classificationInfo('approved')).toEqual({ label: 'Aprovado por você', tone: 'success' });
    expect(classificationInfo('reference').label).toBe('Referência de outro projeto');
    expect(classificationInfo('outra')).toEqual({ label: 'outra', tone: 'neutral' });
  });

  it('traduz atualidade e papel', () => {
    expect(freshnessLabel('stale')).toBe('desatualizado');
    expect(freshnessLabel('fresh')).toBe('em dia');
    expect(freshnessLabel('unknown')).toBe('sem data');
    expect(roleLabel('implementer')).toBe('Implementação');
    expect(roleLabel('arquiteto')).toBe('arquiteto');
  });
});

describe('whyDelivered', () => {
  it('diz quem pediu, para quê e com que foco, só com o que a entrega registra', () => {
    expect(whyDelivered(CURSOR)).toBe('A ferramenta pediu contexto para desenvolver, com foco na pasta src/Pedidos.');
    expect(whyDelivered(INTERNAL)).toBe('O fluxo interno pediu contexto para desenvolver, sem foco definido.');
    expect(whyDelivered(CLAUDE_HOOK)).toBe('A ferramenta pediu contexto para abrir a sessão, sem foco definido.');
  });

  it('uma intenção nova cai no nome dela', () => {
    expect(whyDelivered(delivery({ intent: 'auditoria', focus: null }))).toContain('“auditoria”');
  });
});
