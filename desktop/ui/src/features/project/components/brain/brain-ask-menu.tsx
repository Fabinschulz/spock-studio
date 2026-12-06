import { ASK_OPTIONS, type AskKind } from '@/features/ask';
import { handoffState } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useId, useState } from 'react';
import { useNavigate } from 'react-router';

import styles from './brain.module.scss';

/** Os dois caminhos que fazem sentido para uma região de código: ler e responder, ou analisar o impacto de um pedido. */
const DESTINATIONS: readonly AskKind[] = ['agent', 'request'];

/**
 * Leva a pergunta sobre o nó escolhido a uma tela de pedido que já existe, com o campo preenchido. Nada é enviado daqui: a pessoa lê o
 * texto, ajusta e envia na tela de destino, que é quem decide o que fazer com ele.
 */
export function BrainAskMenu({ text }: { text: string }) {
  const navigate = useNavigate();
  const [open, setOpen] = useState(false);
  const optionsId = useId();

  return (
    <div className={styles.ask}>
      <Button
        type="button"
        variant="outlined"
        size="small"
        aria-expanded={open}
        aria-controls={open ? optionsId : undefined}
        onClick={() => setOpen(!open)}
      >
        Perguntar ao Spock
      </Button>
      {open ? (
        <div id={optionsId} role="group" aria-label="Levar a pergunta para" className={styles.askOptions}>
          {DESTINATIONS.map((kind) => (
            <Button
              key={kind}
              type="button"
              variant="text"
              size="small"
              title={ASK_OPTIONS[kind].description}
              onClick={() => navigate(ASK_OPTIONS[kind].to, { state: handoffState(text) })}
            >
              {ASK_OPTIONS[kind].label}
            </Button>
          ))}
          <p className={`${styles.text} ${styles.muted}`}>
            O texto abre pronto para você editar. Só caminhos e contagens do mapa vão nele, nenhum conteúdo de arquivo,
            e nada é enviado antes de você enviar.
          </p>
        </div>
      ) : null}
    </div>
  );
}
