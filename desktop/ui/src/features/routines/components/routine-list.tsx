import { AppIcon, CatalogCard, ConfirmAction, EmptyState, StatusChip } from '@/shared/components';
import { runningOn, type RunningAction } from '@/shared/hooks';
import { useLocale } from '@/shared/i18n';
import type { Routine, RoutineStepOption } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useMemo } from 'react';

import { routineIconName, routineTone } from '../domain/categories';
import { triggerLabel } from '../domain/labels';
import styles from '../routines-page.module.scss';

export function RoutineList({
  routines,
  steps,
  busy,
  running,
  removingId,
  onRun,
  onEdit,
  onToggle,
  onDuplicate,
  onAskRemove,
  onConfirmRemove,
  onCancelRemove,
  onBrowseTemplates
}: {
  routines: Routine[];
  steps: RoutineStepOption[];
  busy: boolean;
  running: RunningAction | null;
  removingId: string | null;
  onRun: (routine: Routine) => void;
  onEdit: (routine: Routine) => void;
  onToggle: (routine: Routine) => void;
  onDuplicate: (routine: Routine) => void;
  onAskRemove: (routine: Routine) => void;
  onConfirmRemove: (routine: Routine) => void;
  onCancelRemove: () => void;
  onBrowseTemplates: () => void;
}) {
  const { t } = useLocale();
  const byCapability = useMemo(() => new Map(steps.map((step) => [step.capabilityId, step])), [steps]);

  if (routines.length === 0) {
    return (
      <EmptyState
        title={t('routines.empty')}
        action={
          <Button type="button" variant="outlined" color="inherit" onClick={onBrowseTemplates}>
            {t('routines.browseTemplates')}
          </Button>
        }
      >
        {t('routines.emptyHint')}
      </EmptyState>
    );
  }

  return (
    <ul className={styles.cardList}>
      {routines.map((routine) => {
        const isRunning = runningOn(running, routine.id) === 'run';
        return (
          <li key={routine.id} className={styles.cardItem}>
            <CatalogCard
              icon={<AppIcon name={routineIconName(routine.steps[0]?.capabilityId, byCapability)} size="inherit" />}
              iconTone={routineTone(routine.steps[0]?.capabilityId, byCapability)}
              title={routine.name}
              description={routine.description || undefined}
              badge={
                <StatusChip tone={routine.enabled ? 'success' : 'neutral'}>
                  {routine.enabled ? t('routines.enabled') : t('routines.paused')}
                </StatusChip>
              }
            >
              <p className={styles.meta}>
                {t('routines.stepCount', { count: String(routine.steps.length) })} ·{' '}
                {t('routines.version', { n: String(routine.version) })} · {triggerLabel(routine, t)}
              </p>
              <div className={styles.cardActions}>
                <Button type="button" disabled={busy || !routine.enabled} onClick={() => onRun(routine)}>
                  {isRunning ? t('routines.running') : t('routines.run')}
                </Button>
                <Button
                  type="button"
                  variant="outlined"
                  color="inherit"
                  disabled={busy}
                  onClick={() => onEdit(routine)}
                >
                  {t('routines.edit')}
                </Button>
                <Button
                  type="button"
                  variant="outlined"
                  color="inherit"
                  disabled={busy}
                  onClick={() => onToggle(routine)}
                >
                  {routine.enabled ? t('routines.pause') : t('routines.activate')}
                </Button>
                <Button
                  type="button"
                  variant="outlined"
                  color="inherit"
                  disabled={busy}
                  onClick={() => onDuplicate(routine)}
                >
                  {t('routines.duplicate')}
                </Button>
                {removingId === routine.id ? (
                  <ConfirmAction
                    label={t('routines.removeNamed', { name: routine.name })}
                    confirmLabel={t('routines.removeConfirm')}
                    busy={busy}
                    onConfirm={() => onConfirmRemove(routine)}
                    onCancel={onCancelRemove}
                  >
                    {t('routines.removeMessage', { name: routine.name })}
                  </ConfirmAction>
                ) : (
                  <Button
                    type="button"
                    variant="text"
                    color="inherit"
                    disabled={busy}
                    onClick={() => onAskRemove(routine)}
                  >
                    {t('routines.remove')}
                  </Button>
                )}
              </div>
            </CatalogCard>
          </li>
        );
      })}
    </ul>
  );
}
