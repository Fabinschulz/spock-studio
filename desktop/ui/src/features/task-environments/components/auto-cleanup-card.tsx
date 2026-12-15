import type { EngineClient } from '@/shared/api';
import { ErrorState, InlineNotice, LoadingState } from '@/shared/components';
import { SurfaceCard } from '@/shared/components/ui';
import { Checkbox, SelectField } from '@mariliz/ui-kit';
import { useId } from 'react';

import { describeLastRun } from '../domain/auto-cleanup';
import { AUTO_IDLE_DAYS_OPTIONS } from '../domain/auto-cleanup';
import { useAutoCleanup } from '../hooks/use-auto-cleanup';
import styles from './environment-cleanup.module.scss';

const OPTIONS = AUTO_IDLE_DAYS_OPTIONS.map((days) => ({ label: `${days} dias`, value: days }));

/**
 * "Limpar sozinho": desligado de partida. Ligado, o app pede a limpeza ao abrir, no máximo uma vez por dia, e só saem ambientes de
 * tarefa abandonados e seguros (sem alteração por commitar, com todos os commits no servidor). Cópias de repositório não saem sozinhas.
 */
export function AutoCleanupCard({ client }: { client: EngineClient }) {
  const titleId = useId();
  const auto = useAutoCleanup(client);
  const { state } = auto;

  return (
    <SurfaceCard as="section" aria-labelledby={titleId} className={styles.root} data-testid="auto-cleanup">
      <h2 id={titleId} className={styles.title}>
        Limpeza automática
      </h2>
      <p className={styles.hint}>
        Desligada, nada sai sozinho. Ligada, ao abrir o Spock (no máximo uma vez por dia) saem os ambientes de tarefa
        parados há pelo menos o tempo escolhido, só os seguros: sem alterações por commitar e com todos os commits já no
        servidor. As cópias de repositório que o Spock baixou ficam; limpe-as à mão acima.
      </p>

      {auto.error && !state ? <ErrorState>{auto.error}</ErrorState> : null}
      {!state && !auto.error ? <LoadingState>Lendo a escolha…</LoadingState> : null}
      {state ? (
        <>
          <Checkbox
            label={state.settings.enabled ? 'Ligada' : 'Desligada'}
            checked={state.settings.enabled}
            disabled={auto.busy}
            onChange={(_, next) => void auto.change({ enabled: next })}
          />
          <SelectField
            label="Parados há pelo menos"
            size="small"
            fullWidth={false}
            sx={{ minWidth: '12rem' }}
            value={state.settings.minIdleDays}
            disabled={auto.busy}
            onChange={(event) => void auto.change({ minIdleDays: Number(event.target.value) })}
            options={OPTIONS}
          />
          {auto.error ? <InlineNotice tone="danger">{auto.error}</InlineNotice> : null}
          <p className={styles.hint} data-testid="auto-cleanup-last">
            {describeLastRun(state.lastRun)}
          </p>
        </>
      ) : null}
    </SurfaceCard>
  );
}
