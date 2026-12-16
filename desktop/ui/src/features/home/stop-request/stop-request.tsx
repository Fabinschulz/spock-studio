import { Button } from '@mariliz/ui-kit';
import { useState, type ReactNode } from 'react';

import styles from './stop-request.module.scss';

interface StopRequestProps {
  /** Pede ao motor para parar; falso quando não havia o que parar (o pedido já estava terminando). */
  onStop: () => Promise<boolean>;
  children: ReactNode;
}

/**
 * O andamento de um pedido com o botão de parar. Parar só pede: quem muda a tela é a resposta do próprio pedido, que chega
 * parada (turno sem resposta, Boot interrompido). Montado só enquanto o pedido roda, então o estado some com ele.
 */
export function StopRequest({ onStop, children }: StopRequestProps) {
  const [phase, setPhase] = useState<'idle' | 'stopping' | 'missed'>('idle');
  const stop = async () => {
    setPhase('stopping');
    setPhase((await onStop()) ? 'stopping' : 'missed');
  };
  return (
    <div className={styles.running}>
      {children}
      <div className={styles.actions}>
        <Button variant="outlined" size="small" onClick={() => void stop()} disabled={phase === 'stopping'}>
          {phase === 'stopping' ? 'Parando…' : 'Parar'}
        </Button>
        {phase === 'missed' ? (
          <span className={styles.note} role="status">
            Não deu para parar: o pedido já estava terminando.
          </span>
        ) : null}
      </div>
    </div>
  );
}
