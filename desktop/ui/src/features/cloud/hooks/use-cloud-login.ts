import { errorMessage, openAuthorizationPage } from '@/shared/api';
import type { CloudLoginCompleted, CloudLoginPrompt } from '@/shared/schema';
import { useCallback, useEffect, useRef, useState } from 'react';

import type { CloudApi, CloudLoginEvent } from '../service/cloud-api';

/** `starting` é o motor preparando o CLI; `waiting`, a pessoa confirmando o código (ou o CLI abrindo o navegador por conta própria). */
export type CloudLoginPhase = 'idle' | 'starting' | 'waiting';

export interface CloudLoginState {
  phase: CloudLoginPhase;
  /** A conexão que está entrando; o painel só aparece no cartão dela. */
  connectionId: string | null;
  /** O comando que o motor está rodando, como a pessoa o digitaria no terminal. */
  command: string | null;
  /** A página e o código, quando o CLI os mostrou. Provedores que abrem o navegador sozinhos nunca os têm. */
  prompt: CloudLoginPrompt | null;
  /** A página não abriu sozinha: a pessoa abre pelo botão ou copia o endereço. */
  pageNotOpened: boolean;
  /** Por que o último login não terminou, para aparecer no cartão da conexão que tentava entrar. */
  error: string | null;
}

const IDLE: CloudLoginState = {
  phase: 'idle',
  connectionId: null,
  command: null,
  prompt: null,
  pageNotOpened: false,
  error: null
};

const FAILED = 'O login não terminou. Entre de novo.';

/** O aviso de término pode se perder (o motor reiniciou): a tela desiste um pouco depois do prazo do motor. */
const GRACE_MS = 15_000;

/** O AWS CLI manda a página, o código e a página que preenche o código em linhas seguidas: espera a última antes de abrir. */
const OPEN_DELAY_MS = 600;

interface Attempt {
  connectionId: string;
  loginId: string | null;
  /** Avisos que chegaram antes de a resposta do pedido trazer o `loginId`. */
  early: CloudLoginEvent[];
  latest: CloudLoginPrompt | null;
  opened: boolean;
  stopListening: (() => void) | null;
  openTimer: ReturnType<typeof setTimeout> | null;
  giveUpTimer: ReturnType<typeof setTimeout> | null;
}

/**
 * Entrar na conta de nuvem pelo CLI do provedor, a pedido da pessoa: o motor roda o comando, a tela mostra o código e abre a página
 * de confirmação no navegador do sistema, e o aviso de término diz se a conexão voltou a valer. Só um login por vez. Cancelar, sair
 * da tela ou passar do prazo soltam a espera e encerram o CLI no motor.
 */
export function useCloudLogin(api: CloudApi, onFinished: (completed: CloudLoginCompleted) => void) {
  const [state, setState] = useState<CloudLoginState>(IDLE);
  const attempt = useRef<Attempt | null>(null);
  const finished = useRef(onFinished);
  useEffect(() => {
    finished.current = onFinished;
  });

  const release = useCallback(() => {
    const current = attempt.current;
    attempt.current = null;
    if (current?.openTimer) clearTimeout(current.openTimer);
    if (current?.giveUpTimer) clearTimeout(current.giveUpTimer);
    current?.stopListening?.();
    return current;
  }, []);

  const begin = useCallback(
    async (connectionId: string) => {
      if (attempt.current) return;
      const mine: Attempt = {
        connectionId,
        loginId: null,
        early: [],
        latest: null,
        opened: false,
        stopListening: null,
        openTimer: null,
        giveUpTimer: null
      };
      attempt.current = mine;
      const failed = (message: string): CloudLoginState => ({ ...IDLE, connectionId, error: message });
      setState({ ...IDLE, phase: 'starting', connectionId });

      const handle = (event: CloudLoginEvent) => {
        if (attempt.current !== mine) return;
        if (event.type === 'prompt') {
          mine.latest = event.data;
          setState((now) => ({ ...now, prompt: event.data }));
          if (!mine.opened && mine.openTimer === null) {
            mine.openTimer = setTimeout(() => {
              mine.openTimer = null;
              const page = mine.latest;
              if (attempt.current !== mine || !page) return;
              mine.opened = true;
              void openAuthorizationPage(page.url).then((opened) => {
                if (attempt.current === mine && !opened) setState((now) => ({ ...now, pageNotOpened: true }));
              });
            }, OPEN_DELAY_MS);
          }
          return;
        }
        release();
        if (event.data.status === 'connected') {
          setState(IDLE);
          finished.current(event.data);
        } else if (event.data.status === 'cancelled') {
          setState(IDLE);
        } else {
          setState(failed(event.data.message ?? FAILED));
        }
      };

      try {
        const stopListening = await api.onLoginEvent((event) => {
          if (mine.loginId === null) mine.early.push(event);
          else if (event.data.loginId === mine.loginId) handle(event);
        });
        if (attempt.current !== mine) {
          stopListening();
          return;
        }
        mine.stopListening = stopListening;
        const started = await api.beginLogin(connectionId);
        if (attempt.current !== mine) {
          // A pessoa cancelou enquanto o motor ainda preparava o login: ele existe agora e precisa ser desfeito.
          await api.cancelLogin(started.loginId).catch(() => undefined);
          return;
        }
        mine.loginId = started.loginId;
        setState((now) => ({ ...now, phase: 'waiting', command: started.command }));
        for (const event of mine.early.filter((entry) => entry.data.loginId === started.loginId)) handle(event);
        if (attempt.current !== mine) return;

        const wait = Math.max(0, Date.parse(started.expiresAt) - Date.now()) + GRACE_MS;
        mine.giveUpTimer = setTimeout(() => {
          if (attempt.current !== mine) return;
          release();
          void api.cancelLogin(started.loginId).catch(() => undefined);
          setState(failed('O login não foi concluído a tempo. Entre de novo.'));
        }, wait);
      } catch (cause) {
        if (attempt.current !== mine) return;
        release();
        setState(failed(errorMessage(cause, 'Não foi possível iniciar o login da nuvem.')));
      }
    },
    [api, release]
  );

  const cancel = useCallback(() => {
    const current = release();
    setState(IDLE);
    if (current?.loginId) void api.cancelLogin(current.loginId).catch(() => undefined);
  }, [api, release]);

  // Sair da tela com o login pendente encerra o CLI: ninguém mais está olhando o código.
  useEffect(
    () => () => {
      const current = attempt.current;
      release();
      if (current?.loginId) void api.cancelLogin(current.loginId).catch(() => undefined);
    },
    [api, release]
  );

  return { state, begin, cancel };
}
