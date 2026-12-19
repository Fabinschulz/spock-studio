import { describe, expect, it } from 'vitest';

import type { ConversationToolUse } from '@/shared/schema';

import { unchangedReads } from '../../domain/unchanged-reads';

const read = (capabilityId: string, headline: string, status: ConversationToolUse['status'] = 'completed') =>
  ({ capabilityId, name: capabilityId, status, headline }) as ConversationToolUse;

const services = read('connections.list', '2 conexões: Jira conectado, GitHub conectado.');

describe('unchangedReads', () => {
  it('a leitura de estado com a mesma manchete da última vez diz só que nada mudou', () => {
    expect([...unchangedReads([[services]], [services])]).toEqual([0]);
  });

  it('manchete diferente é novidade e aparece inteira', () => {
    const changed = read('connections.list', '1 conexão: Jira com erro.');

    expect([...unchangedReads([[services]], [changed])]).toEqual([]);
  });

  it('compara com a última leitura da mesma coisa, não com qualquer uma', () => {
    const changed = read('connections.list', '1 conexão: Jira com erro.');

    expect([...unchangedReads([[services], [changed]], [services])]).toEqual([]);
  });

  it('só as leituras de estado: o que o modelo listou para esta pergunta fica sempre à vista', () => {
    const items = read('management.open_items', '3 tarefas abertas.');

    expect([...unchangedReads([[items]], [items])]).toEqual([]);
  });

  it('uma leitura que falhou nunca vira "sem mudança"', () => {
    const failed = read('connections.list', '2 conexões', 'failed');

    expect([...unchangedReads([[services]], [failed])]).toEqual([]);
    expect([...unchangedReads([[failed]], [services])]).toEqual([]);
  });

  it('na primeira leitura da conversa não há o que comparar', () => {
    expect([...unchangedReads([], [services])]).toEqual([]);
  });
});
