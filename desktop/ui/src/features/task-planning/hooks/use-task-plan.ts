import { EngineError, errorMessage } from '@/shared/api';
import type { OpenWorkItem, PlanVersion } from '@/shared/schema';
import { useCallback, useEffect, useRef, useState } from 'react';

import { planInputOf } from '../domain/plan-input';
import type { PlanningApi } from '../service/planning-api';

export type TaskPlanState =
  | { status: 'loading'; previous: PlanVersion | null }
  | { status: 'ready'; plan: PlanVersion; created: boolean }
  | { status: 'error'; message: string; code: string | null; previous: PlanVersion | null };

export interface TaskPlan {
  state: TaskPlanState;
  /** Aprovação em curso ou recusada; separada do estado do plano para a análise continuar na tela. */
  approval: { busy: boolean; error: string | null };
  adjust: (change: { add?: readonly OpenWorkItem[]; remove?: readonly string[] }) => Promise<boolean>;
  approve: () => Promise<boolean>;
  /** Sem plano ainda: analisa de novo. Com um plano na tela (um ajuste falhou): volta a ele, que continua valendo. */
  retry: () => void;
}

const FALLBACK = 'O Spock não conseguiu analisar a seleção. Tente de novo.';
const versionKey = (plan: PlanVersion) => `${plan.planId}:${plan.version}`;

/**
 * Analisa a seleção ao abrir e guarda a versão do plano que a tela mostra. Ajustar parte sempre da versão que está na tela: se outra
 * já a substituiu, o motor recusa e a pessoa vê o motivo em vez de um plano trocado em silêncio. Respostas antigas são descartadas.
 */
export function useTaskPlan(api: PlanningApi, projectId: string, initial: readonly OpenWorkItem[]): TaskPlan {
  const [state, setState] = useState<TaskPlanState>({ status: 'loading', previous: null });
  const [approval, setApproval] = useState<TaskPlan['approval']>({ busy: false, error: null });
  const current = useRef<PlanVersion | null>(null);
  const request = useRef(0);
  const first = useRef(initial);
  // A análise é idempotente: se a mesma seleção sai duas vezes (o efeito montado de novo), a 1ª resposta cria a versão e a 2ª diz
  // que ela já existia. Quem criou foi esta tela, então a versão criada vale mesmo quando a resposta dela foi descartada.
  const createdHere = useRef(new Set<string>());

  const fail = useCallback((error: unknown, ticket: number) => {
    if (ticket !== request.current) return;
    setState({
      status: 'error',
      message: errorMessage(error, FALLBACK),
      code: error instanceof EngineError ? error.code : null,
      previous: current.current
    });
  }, []);

  const succeed = useCallback((plan: PlanVersion, created: boolean, ticket: number) => {
    if (created) createdHere.current.add(versionKey(plan));
    const createdByThisScreen = createdHere.current.has(versionKey(plan));
    if (ticket !== request.current) {
      if (createdByThisScreen)
        setState((shown) =>
          shown.status === 'ready' && versionKey(shown.plan) === versionKey(plan) ? { ...shown, created: true } : shown
        );
      return;
    }
    current.current = plan;
    setApproval({ busy: false, error: null });
    setState({ status: 'ready', plan, created: createdByThisScreen });
  }, []);

  const analyze = useCallback(() => {
    const ticket = ++request.current;
    setState({ status: 'loading', previous: current.current });
    api.analyze(projectId, first.current.map(planInputOf)).then(
      ({ plan, created }) => succeed(plan, created, ticket),
      (error: unknown) => fail(error, ticket)
    );
  }, [api, projectId, succeed, fail]);

  useEffect(() => {
    analyze();
    return () => {
      request.current += 1;
    };
  }, [analyze]);

  const adjust = useCallback<TaskPlan['adjust']>(
    async ({ add = [], remove = [] }) => {
      const base = current.current;
      if (!base) return false;
      const ticket = ++request.current;
      setState({ status: 'loading', previous: base });
      try {
        const { plan, created } = await api.adjust(projectId, base.planId, base.version, {
          add: add.map(planInputOf),
          remove
        });
        succeed(plan, created, ticket);
        return ticket === request.current;
      } catch (error) {
        fail(error, ticket);
        return false;
      }
    },
    [api, projectId, succeed, fail]
  );

  const approve = useCallback(async () => {
    const plan = current.current;
    if (!plan) return false;
    const ticket = request.current;
    setApproval({ busy: true, error: null });
    try {
      const { plan: approved } = await api.approve(projectId, plan.planId, plan.version, plan.contentHash);
      if (ticket !== request.current) return false;
      current.current = approved;
      setApproval({ busy: false, error: null });
      setState({ status: 'ready', plan: approved, created: false });
      return true;
    } catch (error) {
      if (ticket === request.current)
        setApproval({ busy: false, error: errorMessage(error, 'Não foi possível aprovar este plano.') });
      return false;
    }
  }, [api, projectId]);

  const retry = useCallback(() => {
    const plan = current.current;
    if (!plan) return analyze();
    request.current += 1;
    setState({ status: 'ready', plan, created: false });
  }, [analyze]);

  return { state, approval, adjust, approve, retry };
}
