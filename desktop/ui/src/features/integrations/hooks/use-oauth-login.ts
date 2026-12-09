import { errorMessage, openAuthorizationPage } from '@/shared/api';
import type { OAuthCompleted } from '@/shared/schema';
import { useCallback, useEffect, useRef, useState } from 'react';

import type { IntegrationApi, NewOAuthLogin } from '../service/integration-api';

/** `starting` é o motor preparando o login e o navegador abrindo; `waiting`, a pessoa no navegador. */
export type OAuthPhase = 'idle' | 'starting' | 'waiting';

export interface OAuthState {
  phase: OAuthPhase;
  /** A conexão que está entrando de novo; nulo quando o login cria uma conexão nova. */
  connectionId: string | null;
  /** Até quando o motor espera o retorno do navegador. */
  expiresAt: string | null;
  /** Por que o último login não terminou, para aparecer onde a pessoa está olhando. */
  error: string | null;
}

const IDLE: OAuthState = { phase: 'idle', connectionId: null, expiresAt: null, error: null };

const NOT_OPENED =
  'Não foi possível abrir o navegador do sistema. Confira se há um navegador padrão neste computador e tente entrar de novo.';
const NOT_RETURNED = 'O navegador não voltou com a autorização a tempo. Tente entrar de novo.';
const FAILED = 'O login com a conta não terminou. Tente entrar de novo.';

/** O aviso de término pode se perder (o motor reiniciou): a tela desiste um pouco depois do prazo do motor. */
const GRACE_MS = 15_000;

interface Attempt {
  loginId: string | null;
  /** Um término que chegou antes de a resposta do pedido trazer o `loginId`. */
  early: OAuthCompleted | null;
  stopListening: (() => void) | null;
  timer: ReturnType<typeof setTimeout> | null;
}

/**
 * O login com a conta do provedor: pede o endereço ao motor, abre a página no navegador do sistema e espera o aviso de término.
 * Só um por vez, como no motor. Cancelar, trocar de tela ou passar do prazo soltam a espera; a conexão aparece na lista quando o
 * motor a grava, e `onConnected` serve para a tela relê-la e dizer que deu certo.
 */
export function useOAuthLogin(api: IntegrationApi, onConnected: (completed: OAuthCompleted) => void) {
  const [state, setState] = useState<OAuthState>(IDLE);
  const attempt = useRef<Attempt | null>(null);
  const connected = useRef(onConnected);
  useEffect(() => {
    connected.current = onConnected;
  });

  const release = useCallback(() => {
    const current = attempt.current;
    attempt.current = null;
    if (current?.timer) clearTimeout(current.timer);
    current?.stopListening?.();
    return current;
  }, []);

  const begin = useCallback(
    async (input: NewOAuthLogin) => {
      if (attempt.current) return;
      const mine: Attempt = { loginId: null, early: null, stopListening: null, timer: null };
      attempt.current = mine;
      // O motivo de uma falha fica com a conexão que tentava entrar de novo: é o cartão dela que o mostra.
      const target = 'connectionId' in input ? input.connectionId : null;
      const failed = (message: string): OAuthState => ({ ...IDLE, connectionId: target, error: message });
      setState({ phase: 'starting', connectionId: target, expiresAt: null, error: null });

      const finish = (completed: OAuthCompleted) => {
        if (attempt.current !== mine) return;
        release();
        if (completed.status === 'connected') {
          setState(IDLE);
          connected.current(completed);
        } else if (completed.status === 'cancelled') {
          setState(IDLE);
        } else {
          setState(failed(completed.message ?? FAILED));
        }
      };

      try {
        const stopListening = await api.onOAuthCompleted((completed) => {
          if (mine.loginId === null) mine.early = completed;
          else if (completed.loginId === mine.loginId) finish(completed);
        });
        if (attempt.current !== mine) {
          stopListening();
          return;
        }
        mine.stopListening = stopListening;
        const started = await api.beginOAuth(input);
        if (attempt.current !== mine) {
          // A pessoa cancelou enquanto o motor ainda preparava o login: ele existe agora e precisa ser desfeito.
          await api.cancelOAuth(started.loginId).catch(() => undefined);
          return;
        }
        mine.loginId = started.loginId;
        if (mine.early?.loginId === started.loginId) {
          finish(mine.early);
          return;
        }

        if (!(await openAuthorizationPage(started.authorizationUrl))) {
          if (attempt.current !== mine) return;
          release();
          await api.cancelOAuth(started.loginId).catch(() => undefined);
          setState(failed(NOT_OPENED));
          return;
        }
        if (attempt.current !== mine) return;

        const wait = Math.max(0, Date.parse(started.expiresAt) - Date.now()) + GRACE_MS;
        mine.timer = setTimeout(
          () =>
            finish({
              loginId: started.loginId,
              status: 'failed',
              connectionId: null,
              error: 'INTEGRATION_OAUTH_TIMEOUT',
              message: NOT_RETURNED
            }),
          wait
        );
        setState((current) => ({ ...current, phase: 'waiting', expiresAt: started.expiresAt }));
      } catch (cause) {
        if (attempt.current !== mine) return;
        release();
        setState(failed(errorMessage(cause, 'Não foi possível iniciar o login com a conta.')));
      }
    },
    [api, release]
  );

  const cancel = useCallback(async () => {
    const current = release();
    if (!current) return;
    setState(IDLE);
    if (current.loginId) await api.cancelOAuth(current.loginId).catch(() => undefined);
  }, [api, release]);

  // Sair da tela com o login esperando solta a porta de retorno no motor, em vez de deixá-la aberta até o prazo.
  useEffect(
    () => () => {
      const current = release();
      if (current?.loginId) void api.cancelOAuth(current.loginId).catch(() => undefined);
    },
    [api, release]
  );

  return { state, begin, cancel };
}
