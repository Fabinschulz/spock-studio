import { ASK_OPTIONS, type AskKind } from '@/features/ask';
import type { EngineClient } from '@/shared/api';
import { handoffState } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useId, useState } from 'react';
import { useNavigate } from 'react-router';

import type { AskRegion } from '../../domain/brain/brain-ask';
import { blindSpotsTitle, focusCutText, focusSizeText } from '../../domain/brain/brain-focus-text';
import { useContextFocus, type FocusState } from '../../hooks/use-context-focus';
import styles from './brain.module.scss';

/** Os dois caminhos que fazem sentido para uma região de código: ler e responder, ou analisar o impacto de um pedido. */
const DESTINATIONS: readonly AskKind[] = ['agent', 'request'];

const WHY_NOT: Partial<Record<FocusState['status'], string>> = {
  unavailable: 'A inteligência local está desligada ou não respondeu: sem ela o motor não monta o texto.',
  notIndexed: 'O índice do projeto ainda não foi montado: sem ele o motor não monta o texto.'
};

const PARTIAL =
  'Parte do mapa não respondeu a tempo: este texto pode estar sem quem depende do foco. Tente de novo antes de tirar conclusão.';

interface AskMenuProps {
  client: EngineClient;
  projectId: string;
  region: AskRegion;
  /** A chave do índice: quando ele muda, o texto de antes não vale mais. */
  indexToken: string;
}

/**
 * Leva a pergunta sobre o nó escolhido a uma tela de pedido que já existe, com o campo preenchido pelo texto que o motor monta. Nada é enviado
 * daqui: a pessoa lê o texto, ajusta e envia na tela de destino, que é quem decide o que fazer com ele.
 */
export function BrainAskMenu({ client, projectId, region, indexToken }: AskMenuProps) {
  const navigate = useNavigate();
  const [open, setOpen] = useState(false);
  const [attempt, setAttempt] = useState(0);
  const state = useContextFocus(client, projectId, region, open, `${indexToken}:${attempt}`);
  const optionsId = useId();

  const failure = state.status === 'error' ? state.message : WHY_NOT[state.status];
  const partial = state.status === 'ready' && !state.focus.complete;
  const warning = partial ? PARTIAL : failure;

  return (
    <div className={styles.ask}>
      <Button
        type="button"
        variant="outlined"
        size="small"
        aria-expanded={open}
        aria-controls={open ? optionsId : undefined}
        onClick={() => {
          // Reabrir depois de uma falha ou de um texto pela metade pergunta de novo.
          if (!open && warning) setAttempt(attempt + 1);
          setOpen(!open);
        }}
      >
        Perguntar ao Spock
      </Button>
      {open ? (
        <div id={optionsId} role="group" aria-label="Levar a pergunta para" className={styles.askOptions}>
          {state.status === 'loading' ? (
            <p className={`${styles.text} ${styles.muted}`} role="status">
              Montando o texto com o que o mapa sabe…
            </p>
          ) : null}
          {warning ? (
            <>
              <p className={`${styles.text} ${styles.warning}`} role="status">
                {warning}
              </p>
              <Button type="button" variant="outlined" size="small" onClick={() => setAttempt(attempt + 1)}>
                Tentar de novo
              </Button>
            </>
          ) : null}
          {state.status === 'ready' ? (
            <>
              {DESTINATIONS.map((kind) => (
                <Button
                  key={kind}
                  type="button"
                  variant="text"
                  size="small"
                  title={ASK_OPTIONS[kind].description}
                  onClick={() => navigate(ASK_OPTIONS[kind].to, { state: handoffState(state.text) })}
                >
                  {ASK_OPTIONS[kind].label}
                </Button>
              ))}
              <p className={`${styles.text} ${styles.muted}`}>{focusSizeText(state.focus)}</p>
              {state.focus.omitted > 0 ? (
                <p className={`${styles.text} ${styles.warning}`}>{focusCutText(state.focus.omitted)}</p>
              ) : null}
              {state.focus.blindSpots.length > 0 ? (
                <details className={styles.askSpots}>
                  <summary>{blindSpotsTitle(state.focus.blindSpots.length)}</summary>
                  <ul className={styles.list}>
                    {state.focus.blindSpots.map((spot) => (
                      <li key={spot}>{spot}</li>
                    ))}
                  </ul>
                </details>
              ) : null}
              <p className={`${styles.text} ${styles.muted}`}>
                O texto abre pronto para você editar. Vão nele caminhos, contagens e os limites do mapa, nenhum conteúdo
                de arquivo, e nada é enviado antes de você enviar.
              </p>
            </>
          ) : null}
        </div>
      ) : null}
    </div>
  );
}
