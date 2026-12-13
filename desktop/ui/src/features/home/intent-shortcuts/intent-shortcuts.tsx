import type { AskKind } from '@/features/ask';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';

import styles from './intent-shortcuts.module.scss';

interface IntentShortcutsProps {
  onStarter: (kind: AskKind) => void;
  /** As duas modalidades do mesmo estado: pedir aqui e usar na IDE. A IDE só aparece quando há modelo ou agente. */
  showIde: boolean;
}

/** Três caminhos no máximo: preenchem o pedido ou abrem a IDE. O menu não se repete aqui. */
export function IntentShortcuts({ onStarter, showIde }: IntentShortcutsProps) {
  return (
    <section className={styles.row} aria-label="O que o Spock faz por você">
      <Button type="button" variant="contained" onClick={() => onStarter('request')}>
        Pedir uma mudança
      </Button>
      <Button type="button" variant="outlined" color="inherit" onClick={() => onStarter('agent')}>
        Entender o código
      </Button>
      {showIde ? (
        <Button variant="outlined" color="inherit" href={pathTo('agentsIde')}>
          Usar na IDE
        </Button>
      ) : null}
    </section>
  );
}
