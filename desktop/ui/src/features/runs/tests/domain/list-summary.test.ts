import { describe, expect, it } from 'vitest';

import { formatListSummaryMeta } from '../../domain/list-summary';

describe('formatListSummaryMeta', () => {
  it('resume total, andamento, erro e aprovação só quando são maiores que zero', () => {
    expect(formatListSummaryMeta({ total: 3, running: 1, awaitingApproval: 1, completed: 1, failed: 1 })).toBe(
      '3 execuções · 1 em andamento · 1 com erro · 1 aguardando aprovação'
    );
    expect(formatListSummaryMeta({ total: 1, running: 0, awaitingApproval: 0, completed: 1, failed: 0 })).toBe(
      '1 execução'
    );
  });
});
