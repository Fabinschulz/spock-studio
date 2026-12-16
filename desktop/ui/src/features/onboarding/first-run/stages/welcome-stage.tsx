import { Logo } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';

import styles from '../first-run.module.scss';
import { StageHeading } from './stage-heading';

export function WelcomeStage({ onStart, busy }: { onStart: () => void; busy: boolean }) {
  return (
    <div className={styles.welcome}>
      <span className={styles.emblem} data-reveal data-emblem aria-hidden="true">
        <Logo className={styles.emblemLogo} />
      </span>
      <StageHeading
        eyebrow="Boas-vindas ao Spock"
        title="Seu ambiente de engenharia com inteligência artificial"
        lead="Em dois passos o Spock se ajusta ao seu trabalho: você conta como vai usá-lo e ele prepara o resto."
      />
      <div className={styles.welcomeActions} data-reveal>
        <Button type="button" variant="contained" size="large" disabled={busy} onClick={onStart}>
          Começar
        </Button>
        <p className={styles.note}>Leva menos de um minuto. A escolha fica só neste computador.</p>
      </div>
    </div>
  );
}
