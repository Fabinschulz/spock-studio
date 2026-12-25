import observationFixture from '@contracts/fixtures/engineering/modernization-parity-observation.json';
import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { OBSERVATION_POLL_MS, useParityObservation } from '../../hooks/use-parity-observation';
import { callsOf, queuedClient } from '../support/queued-engine';

const PAIR = 'pair-000000000001';
const finished = observationFixture;
const running = { ...finished, observation: { ...finished.observation, state: 'running' } };
const none = { scenarios: null, observation: null, current: null };

const settle = () => act(async () => void (await vi.advanceTimersByTimeAsync(0)));
const interval = () => act(async () => void (await vi.advanceTimersByTimeAsync(OBSERVATION_POLL_MS)));

describe('a observação de um par na tela', () => {
  beforeEach(() => void vi.useFakeTimers());
  afterEach(() => void vi.useRealTimers());

  it('enquanto um lado executa a leitura se refaz, e o término avisa uma vez', async () => {
    const { client, request } = queuedClient({ 'modernization.parity.observation': [running, running, finished] });
    const onFinished = vi.fn();

    const { result } = renderHook(() => useParityObservation(client, PAIR, onFinished));
    await settle();
    expect(result.current.status === 'ready' && result.current.value.observation?.state).toBe('running');

    await interval();
    expect(onFinished).not.toHaveBeenCalled();
    await interval();
    expect(result.current.status === 'ready' && result.current.value.observation?.state).toBe('finished');
    expect(onFinished).toHaveBeenCalledTimes(1);

    await interval();
    expect(callsOf(request, 'modernization.parity.observation')).toHaveLength(3);
    expect(onFinished).toHaveBeenCalledTimes(1);
  });

  it('a observação que já chegou terminada não consulta de novo nem avisa término', async () => {
    const { client, request } = queuedClient({ 'modernization.parity.observation': [finished] });
    const onFinished = vi.fn();

    renderHook(() => useParityObservation(client, PAIR, onFinished));
    await settle();
    await interval();

    expect(callsOf(request, 'modernization.parity.observation')).toHaveLength(1);
    expect(onFinished).not.toHaveBeenCalled();
  });

  it('sem observação nenhuma não há o que acompanhar', async () => {
    const { client, request } = queuedClient({ 'modernization.parity.observation': [none] });

    const { result } = renderHook(() => useParityObservation(client, PAIR, vi.fn()));
    await settle();
    await interval();

    expect(result.current.status === 'ready' && result.current.value.observation).toBeNull();
    expect(callsOf(request, 'modernization.parity.observation')).toHaveLength(1);
  });
});
