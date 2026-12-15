import type { AskKind } from '@/features/ask';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';

import styles from './intent-shortcuts.module.scss';

export type ProjectBootShortcut = {
  text: string;
  capabilityId?: string;
};

interface IntentShortcutsProps {
  onStarter: (kind: AskKind) => void;
  /** Atalho que dispara o Boot no Centro (tarefas, etc.), sem depender do tipo AskKind. */
  onBoot?: (shortcut: ProjectBootShortcut) => void;
  /** As duas modalidades do mesmo estado: pedir aqui e usar na IDE. A IDE só aparece quando há modelo ou agente. */
  showIde: boolean;
}

/** Atalhos do bloco de trabalho do projeto: chat no Spock ou amplificação na IDE. */
export function IntentShortcuts({ onStarter, onBoot, showIde }: IntentShortcutsProps) {
  return (
    <section className={styles.row} aria-label="O que o Spock faz por você">
      <p className={styles.hint}>Só sobre este projeto: no Spock ou na IDE.</p>
      <div className={styles.actions}>
        <Button
          type="button"
          variant="outlined"
          color="inherit"
          onClick={() =>
            onBoot?.({ text: 'Liste as tarefas abertas do projeto', capabilityId: 'management.open_items' })
          }
        >
          Listar tarefas
        </Button>
        <Button type="button" variant="contained" onClick={() => onStarter('request')}>
          Pedir uma mudança
        </Button>
        <Button type="button" variant="outlined" color="inherit" onClick={() => onStarter('agent')}>
          Entender o código
        </Button>
        <Button variant="outlined" color="inherit" href={pathTo('configure')}>
          Configurar
        </Button>
        <Button variant="outlined" color="inherit" href={pathTo('quality')}>
          Qualidade
        </Button>
        {showIde ? (
          <Button variant="outlined" color="inherit" href={pathTo('agentsIde')}>
            Usar na IDE
          </Button>
        ) : null}
      </div>
    </section>
  );
}
