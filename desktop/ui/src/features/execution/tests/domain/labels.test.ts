import { describe, expect, it } from 'vitest';

import { executionStateBadge } from '../../domain/labels';

const INFORMATIVE = [
  { code: 'EMBEDDINGS_NOT_READY', message: 'A busca é híbrida.' },
  { code: 'JUDGE_NOT_RUN', message: 'O juiz por modelo não é o veredito desta fase.' }
];

describe('executionStateBadge', () => {
  it('"Concluído" e "Concluído com limitações" são estados diferentes, e o segundo conta as que afetam o resultado', () => {
    expect(executionStateBadge('completed', [])).toEqual({ label: 'Concluído', tone: 'success' });
    expect(
      executionStateBadge('completed_with_limitations', [...INFORMATIVE, { code: 'X', message: 'Faltou o teste.' }])
    ).toEqual({ label: 'Concluído com limitações (1)', tone: 'warning' });
  });

  it('só limitações informativas não pintam de âmbar nem entram na conta', () => {
    expect(executionStateBadge('completed_with_limitations', INFORMATIVE)).toEqual({
      label: 'Concluído com limitações',
      tone: 'info'
    });
  });

  it('os outros estados seguem o tom de sempre', () => {
    expect(executionStateBadge('failed', [])).toEqual({ label: 'Falhou', tone: 'danger' });
    expect(executionStateBadge('awaiting_approval', [])).toEqual({ label: 'Aguardando aprovação', tone: 'info' });
    expect(executionStateBadge('running', [])).toEqual({ label: 'Em execução', tone: 'neutral' });
  });
});
