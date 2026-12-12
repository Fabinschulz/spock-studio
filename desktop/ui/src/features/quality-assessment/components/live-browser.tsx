import { SectionCard, StatusChip } from '@/shared/components';
import type { LiveFrame } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';

import { STEP_KIND_LABELS } from '../domain/plan-draft';
import styles from './assessment.module.scss';

interface LiveBrowserProps {
  frame: LiveFrame | null;
  /** A pessoa pediu para acompanhar a página nesta execução. */
  requested: boolean;
  running: boolean;
}

/**
 * A página que o Spock está testando, vista como o navegador a mostra depois de cada passo. É só para acompanhar: o quadro vem da
 * memória do motor, com os campos de texto cobertos, e não entra no relatório nem nas evidências.
 */
export function LiveBrowser({ frame, requested, running }: LiveBrowserProps) {
  if (!frame && !(requested && running)) return null;
  return (
    <SectionCard
      title="Navegador ao vivo"
      aside={<StatusChip tone={running ? 'success' : 'neutral'}>{running ? 'Ao vivo' : 'Último quadro'}</StatusChip>}
    >
      {frame ? (
        <figure className={styles.frameFigure}>
          <img
            className={styles.frame}
            src={`data:${frame.mime};base64,${frame.data}`}
            alt={`A página depois do passo ${frame.stepIndex + 1} do cenário ${frame.scenarioId}`}
          />
          <figcaption className={styles.muted}>
            {`Cenário ${frame.scenarioId} · passo ${frame.stepIndex + 1} (${STEP_KIND_LABELS[frame.stepKind] ?? frame.stepKind}) · ${formatEngineDate(frame.at)}`}
          </figcaption>
        </figure>
      ) : (
        <p className={styles.muted}>Aguardando o primeiro quadro da página…</p>
      )}
      <p className={styles.muted}>
        Os campos de texto saem cobertos e os quadros ficam só na memória do Spock: nada disso é gravado nem entra no
        relatório.
      </p>
    </SectionCard>
  );
}
