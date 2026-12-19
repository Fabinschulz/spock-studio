import agentFixture from '@contracts/fixtures/taskenv/agent.json';
import { act, renderHook, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { agentActivitySchema, type AgentActivity } from '@/shared/schema';

import { AGENT_POLL_IDLE_MS, AGENT_POLL_WORKING_MS, agentPollInterval, useTaskAgent } from '../../hooks/use-task-agent';

const agentOf = (over: Partial<AgentActivity> = {}): AgentActivity => ({
  ...agentActivitySchema.parse(agentFixture.agent),
  ...over
});

describe('agentPollInterval', () => {
  it('relê rápido com o agente trabalhando, devagar nos demais e nunca depois do PR ou de uma falha que pede a pessoa', () => {
    const fixture = agentOf();
    expect(agentPollInterval(null)).toBe(AGENT_POLL_IDLE_MS);
    expect(agentPollInterval({ ...fixture, status: 'working', pullRequest: null })).toBe(AGENT_POLL_WORKING_MS);
    expect(agentPollInterval({ ...fixture, status: 'stalled', pullRequest: null })).toBe(AGENT_POLL_IDLE_MS);
    expect(agentPollInterval({ ...fixture, status: 'none', pullRequest: null })).toBe(AGENT_POLL_IDLE_MS);
    expect(agentPollInterval({ ...fixture, status: 'failed', pullRequest: null })).toBeNull();
    expect(agentPollInterval({ ...fixture, status: 'blocked', pullRequest: null })).toBeNull();
    expect(agentPollInterval({ ...fixture, status: 'completed' })).toBeNull();
  });

  it('um PR só informado pelo agente ainda precisa de confirmação do provedor: continua relendo', () => {
    const declared = agentOf({ pullRequest: { ...agentOf().pullRequest!, state: 'declared' } });
    expect(agentPollInterval(declared)).toBe(AGENT_POLL_IDLE_MS);
  });
});

describe('useTaskAgent', () => {
  afterEach(() => vi.useRealTimers());

  const clientOf = (answers: (() => unknown)[]) => {
    const methods: string[] = [];
    const client = {
      async request(method: string, _params: unknown, schema: { parse: (value: unknown) => unknown }) {
        methods.push(method);
        const next = answers.shift();
        if (!next) throw new Error('sem resposta');
        return schema.parse({ agent: next() });
      }
    } as unknown as EngineClient;
    return { client, methods };
  };

  it('pergunta ao motor (taskenv.agent), nunca ao navegador, e só quando habilitado', async () => {
    const { client, methods } = clientOf([() => agentFixture.agent]);
    const off = renderHook(() => useTaskAgent(client, 'p-1', 'spock/feat/APP-1-painel', false));
    expect(off.result.current.agent).toBeNull();
    expect(methods).toEqual([]);

    const { result } = renderHook(() => useTaskAgent(client, 'p-1', 'spock/feat/APP-1-painel', true));
    await waitFor(() => expect(result.current.agent?.status).toBe('completed'));
    expect(methods).toEqual(['taskenv.agent']);
  });

  it('uma releitura que falha não apaga o que a tela já sabia', async () => {
    const working = { ...agentFixture.agent, status: 'working', pullRequest: null };
    const answers: (() => unknown)[] = [() => working, () => ({ not: 'an agent' })];
    const { client } = clientOf(answers);

    const { result } = renderHook(() => useTaskAgent(client, 'p-1', 'spock/feat/APP-1-painel', true));
    await waitFor(() => expect(result.current.agent?.status).toBe('working'));

    act(() => result.current.reload());
    await waitFor(() => expect(answers).toHaveLength(0));

    expect(result.current.agent?.status).toBe('working');
  });

  it('com o agente trabalhando, relê sozinho a cada 15 segundos', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    const working = { ...agentFixture.agent, status: 'working', pullRequest: null };
    const completed = { ...agentFixture.agent, status: 'completed' };
    const { client, methods } = clientOf([() => working, () => completed]);

    const { result } = renderHook(() => useTaskAgent(client, 'p-1', 'spock/feat/APP-1-painel', true));
    await waitFor(() => expect(result.current.agent?.status).toBe('working'));

    await act(async () => {
      await vi.advanceTimersByTimeAsync(AGENT_POLL_WORKING_MS + 100);
    });

    await waitFor(() => expect(result.current.agent?.status).toBe('completed'));
    expect(methods).toEqual(['taskenv.agent', 'taskenv.agent']);
  });
});
