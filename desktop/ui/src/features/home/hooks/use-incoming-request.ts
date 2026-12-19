import type { ComposerRequest } from '@/features/ask';
import { suggestAskKind } from '@/features/ask';
import { paths, readHandoff } from '@/shared/routing';
import { useEffect, useRef, useState } from 'react';
import { useLocation, useNavigate } from 'react-router';

interface IncomingRequestOptions {
  projectId: string | null;
  engineReady: boolean;
  /** O motor já disse se há modelo; sem isso o pedido espera um pouco, mas não para sempre. */
  modelKnown: boolean;
  onRequest: (request: ComposerRequest) => Promise<boolean>;
}

const WAIT_FOR_MODEL_MS = 2500;

/**
 * Um pedido escrito na paleta de comandos chega por aqui e segue o mesmo caminho da entrada: o Boot (ou o turno de conversa, com
 * modelo) decide o que fazer, não uma heurística da interface.
 */
export function useIncomingRequest({ projectId, engineReady, modelKnown, onRequest }: IncomingRequestOptions) {
  const navigate = useNavigate();
  const location = useLocation();
  // Só vale na própria Home: o estado de outra rota é de quem o recebe.
  const incoming = location.pathname === paths.home ? readHandoff(location.state) : null;
  const [modelWaited, setModelWaited] = useState(false);
  const handled = useRef<string | null>(null);

  useEffect(() => {
    if (!incoming) return;
    const timer = window.setTimeout(() => setModelWaited(true), WAIT_FOR_MODEL_MS);
    return () => window.clearTimeout(timer);
  }, [incoming]);

  const ready = Boolean(incoming && projectId && engineReady && (modelKnown || modelWaited));
  useEffect(() => {
    if (!incoming || !projectId || !ready || handled.current === location.key) return;
    handled.current = location.key;
    // O texto não fica no histórico de navegação: voltar a esta tela não reenvia o pedido.
    navigate(location.pathname, { replace: true, state: null });
    void onRequest({ projectId, text: incoming, kind: suggestAskKind(incoming), explicit: false });
  });
}
