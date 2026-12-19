import { ConfirmAction, LoadingBar, StatusChip, SurfaceCard } from '@/shared/components';
import type { LocalModel } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import { describeFit, formatBytes, pullPercent, pullText } from '../../domain/local-model-labels';
import type { Feedback } from '../../hooks/use-model-settings';
import { ActionFeedback } from '../action-feedback';
import styles from './local-model-card.module.scss';

interface LocalModelCardProps {
  model: LocalModel;
  busy: boolean;
  /** Sem o motor, nada se baixa; o que já está instalado segue gerenciável. */
  engineAvailable: boolean;
  feedback: Feedback | null;
  onPull: (model: LocalModel) => void;
  onCancel: (model: LocalModel) => void;
  onRemove: (model: LocalModel) => void;
  onActivate: (model: LocalModel) => void;
  onDeactivate: (model: LocalModel) => void;
}

export function LocalModelCard({
  model,
  busy,
  engineAvailable,
  feedback,
  onPull,
  onCancel,
  onRemove,
  onActivate,
  onDeactivate
}: LocalModelCardProps) {
  const [removing, setRemoving] = useState(false);
  const fit = describeFit(model.fit);
  const { state, pull } = model;
  const percent = pull ? pullPercent(pull) : null;

  return (
    <li>
      <SurfaceCard className={styles.card}>
        <div className={styles.header}>
          <h3 className={styles.name}>{model.name}</h3>
          <div className={styles.badges}>
            {model.recommended ? <StatusChip tone="info">Recomendado</StatusChip> : null}
            {state === 'active' ? <StatusChip tone="success">Em uso</StatusChip> : null}
            {state === 'installed' ? <StatusChip tone="neutral">Instalado</StatusChip> : null}
          </div>
        </div>

        <p className={styles.description}>{model.description}</p>
        <p className={styles.meta}>
          {formatBytes(model.sizeBytes)} no disco · {model.ramGb} GB de memória
          {fit ? <StatusChip tone={fit.tone}>{fit.label}</StatusChip> : null}
        </p>

        {state === 'downloading' && pull ? (
          <div className={styles.progress}>
            <LoadingBar
              variant={percent === null ? 'indeterminate' : 'determinate'}
              value={percent ?? undefined}
              aria-label={`Download de ${model.name}`}
            />
            <p className={styles.meta} aria-live="polite">
              {pullText(pull)}
            </p>
          </div>
        ) : null}

        {state === 'available' && model.error ? <p className={styles.error}>{model.error}</p> : null}

        <div className={styles.actions}>
          {state === 'available' ? (
            <Button
              type="button"
              variant="contained"
              disabled={busy || !engineAvailable}
              aria-label={`Instalar ${model.name}`}
              onClick={() => onPull(model)}
            >
              Instalar
            </Button>
          ) : null}
          {state === 'downloading' ? (
            <Button
              type="button"
              variant="outlined"
              disabled={busy}
              aria-label={`Cancelar o download de ${model.name}`}
              onClick={() => onCancel(model)}
            >
              Cancelar
            </Button>
          ) : null}
          {state === 'installed' || state === 'active' ? (
            <Button
              type="button"
              variant="outlined"
              disabled={busy || removing}
              aria-label={`Remover ${model.name}`}
              onClick={() => setRemoving(true)}
            >
              Remover
            </Button>
          ) : null}
          {state === 'installed' ? (
            <Button
              type="button"
              variant="contained"
              disabled={busy}
              aria-label={`Usar ${model.name}`}
              onClick={() => onActivate(model)}
            >
              Usar este modelo
            </Button>
          ) : null}
          {state === 'active' ? (
            <Button
              type="button"
              variant="outlined"
              disabled={busy}
              aria-label={`Parar de usar ${model.name}`}
              onClick={() => onDeactivate(model)}
            >
              Parar de usar
            </Button>
          ) : null}
        </div>

        {removing ? (
          <ConfirmAction
            label={`Remover ${model.name}`}
            confirmLabel="Remover modelo"
            busy={busy}
            onConfirm={() => {
              setRemoving(false);
              onRemove(model);
            }}
            onCancel={() => setRemoving(false)}
          >
            O arquivo de {formatBytes(model.sizeBytes)} sai deste computador. Para voltar a usar este modelo é preciso
            baixá-lo de novo.
          </ConfirmAction>
        ) : null}
        <ActionFeedback feedback={feedback} target={`local:${model.ref}`} />
      </SurfaceCard>
    </li>
  );
}
