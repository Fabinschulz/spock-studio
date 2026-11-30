import { describe, expect, it, vi } from 'vitest';

import { beginEngineRequest, engineRequestsPending, subscribeEngineActivity } from './engine-activity';

describe('atividade do motor', () => {
  it('conta as perguntas sem resposta e avisa quem acompanha a cada mudança', () => {
    const listener = vi.fn();
    const stop = subscribeEngineActivity(listener);
    const before = engineRequestsPending();

    const endFirst = beginEngineRequest();
    const endSecond = beginEngineRequest();
    expect(engineRequestsPending()).toBe(before + 2);

    endFirst();
    endSecond();
    expect(engineRequestsPending()).toBe(before);
    expect(listener).toHaveBeenCalledTimes(4);
    stop();
  });

  it('encerrar duas vezes a mesma pergunta não conta duas vezes', () => {
    const before = engineRequestsPending();
    const end = beginEngineRequest();

    end();
    end();

    expect(engineRequestsPending()).toBe(before);
  });
});
