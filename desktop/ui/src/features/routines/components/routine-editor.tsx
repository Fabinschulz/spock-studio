import { InlineNotice, OptionCard, OptionCardGroup, PrimaryActionFooter } from '@/shared/components';
import { useLocale } from '@/shared/i18n';
import type { RoutineStepOption } from '@/shared/schema';
import { Button, NotificationIcon, PlayIcon, SelectField, TextField, TimeOClockIcon } from '@mariliz/ui-kit';

import { draftIsReady } from '../domain/draft';
import { triggerDescription } from '../domain/labels';
import type { RoutineDraftInput } from '../service/routine-api';
import styles from '../routines-page.module.scss';

type Trigger = NonNullable<RoutineDraftInput['trigger']>;

export function RoutineEditor({
  draft,
  steps,
  busy,
  onChange,
  onSave,
  onReset
}: {
  draft: RoutineDraftInput;
  steps: RoutineStepOption[];
  busy: boolean;
  onChange: (next: RoutineDraftInput) => void;
  onSave: () => void;
  onReset: () => void;
}) {
  const { t } = useLocale();
  const trigger = draft.trigger ?? 'manual';
  const ready = draftIsReady(draft);

  const setTrigger = (value: Trigger) => {
    onChange({
      ...draft,
      trigger: value,
      intervalHours: value === 'interval' ? (draft.intervalHours ?? 24) : null,
      eventKind: value === 'event' ? (draft.eventKind ?? 'sync.finished') : null
    });
  };

  return (
    <form
      className={styles.editor}
      aria-label={draft.id ? t('routines.editorEdit') : t('routines.editorNew')}
      onSubmit={(event) => {
        event.preventDefault();
        if (ready && !busy) onSave();
      }}
    >
      <TextField
        label={t('routines.name')}
        value={draft.name}
        required
        onChange={(event) => onChange({ ...draft, name: event.target.value })}
      />
      <TextField
        label={t('routines.descriptionLabel')}
        value={draft.description ?? ''}
        onChange={(event) => onChange({ ...draft, description: event.target.value })}
      />

      <OptionCardGroup legend={t('routines.trigger')} hint={t('routines.triggerHint')}>
        <OptionCard
          name="routine-trigger"
          value="manual"
          checked={trigger === 'manual'}
          onSelect={(value) => setTrigger(value as Trigger)}
          icon={<PlayIcon fontSize="inherit" />}
          title={t('routines.triggerManual')}
          description={triggerDescription('manual', t)}
          disabled={busy}
        />
        <OptionCard
          name="routine-trigger"
          value="interval"
          checked={trigger === 'interval'}
          onSelect={(value) => setTrigger(value as Trigger)}
          icon={<TimeOClockIcon fontSize="inherit" />}
          title={t('routines.triggerInterval')}
          description={triggerDescription('interval', t)}
          disabled={busy}
        />
        <OptionCard
          name="routine-trigger"
          value="event"
          checked={trigger === 'event'}
          onSelect={(value) => setTrigger(value as Trigger)}
          icon={<NotificationIcon fontSize="inherit" />}
          title={t('routines.triggerEvent')}
          description={triggerDescription('event', t)}
          disabled={busy}
        />
      </OptionCardGroup>

      {trigger === 'interval' ? (
        <SelectField
          label={t('routines.interval')}
          value={String(draft.intervalHours ?? 24)}
          onChange={(event) => onChange({ ...draft, intervalHours: Number(event.target.value) })}
          options={[
            { value: '1', label: t('routines.interval1h') },
            { value: '6', label: t('routines.interval6h') },
            { value: '12', label: t('routines.interval12h') },
            { value: '24', label: t('routines.interval24h') },
            { value: '168', label: t('routines.interval7d') }
          ]}
        />
      ) : null}

      {trigger === 'event' ? (
        <SelectField
          label={t('routines.event')}
          value={draft.eventKind ?? 'sync.finished'}
          onChange={(event) =>
            onChange({
              ...draft,
              eventKind: String(event.target.value) as NonNullable<RoutineDraftInput['eventKind']>
            })
          }
          options={[
            { value: 'sync.finished', label: t('routines.eventSync') },
            { value: 'iac.drift.found', label: t('routines.eventDrift') },
            { value: 'run.failed', label: t('routines.eventRunFailed') },
            { value: 'run.completed', label: t('routines.eventRunCompleted') }
          ]}
        />
      ) : null}

      <InlineNotice tone="info">{t('routines.bindingHint')}</InlineNotice>

      <div className={styles.steps} role="group" aria-label={t('routines.steps')}>
        {draft.steps.map((step, index) => (
          <div key={`${step.capabilityId}-${index}`} className={styles.stepRow}>
            <SelectField
              label={t('routines.stepN', { n: String(index + 1) })}
              value={step.capabilityId}
              onChange={(event) =>
                onChange({
                  ...draft,
                  steps: draft.steps.map((item, itemIndex) =>
                    itemIndex === index ? { ...item, capabilityId: String(event.target.value) } : item
                  )
                })
              }
              options={steps.map((option) => ({ value: option.capabilityId, label: option.name }))}
            />
            <SelectField
              label={t('routines.onFailure')}
              value={step.onFailure ?? 'stop'}
              onChange={(event) =>
                onChange({
                  ...draft,
                  steps: draft.steps.map((item, itemIndex) =>
                    itemIndex === index
                      ? {
                          ...item,
                          onFailure: String(event.target.value) as NonNullable<
                            RoutineDraftInput['steps'][number]['onFailure']
                          >,
                          retryLimit: String(event.target.value) === 'retry' ? (item.retryLimit ?? 1) : 0
                        }
                      : item
                  )
                })
              }
              options={[
                { value: 'stop', label: t('routines.onFailureStop') },
                { value: 'continue', label: t('routines.onFailureContinue') },
                { value: 'retry', label: t('routines.onFailureRetry') }
              ]}
            />
            <Button
              type="button"
              variant="text"
              color="inherit"
              disabled={busy}
              onClick={() =>
                onChange({
                  ...draft,
                  steps: draft.steps.filter((_, itemIndex) => itemIndex !== index)
                })
              }
            >
              {t('routines.removeStep')}
            </Button>
          </div>
        ))}
      </div>

      <div className={styles.actions}>
        <Button
          type="button"
          variant="outlined"
          color="inherit"
          disabled={busy || steps.length === 0}
          onClick={() =>
            onChange({
              ...draft,
              steps: [...draft.steps, { capabilityId: steps[0]!.capabilityId }]
            })
          }
        >
          {t('routines.addStep')}
        </Button>
      </div>

      <PrimaryActionFooter hint={!ready ? t('routines.saveHint') : undefined}>
        <Button type="submit" disabled={busy || !ready}>
          {busy ? t('routines.saving') : t('routines.save')}
        </Button>
        {draft.id ? (
          <Button type="button" variant="text" color="inherit" disabled={busy} onClick={onReset}>
            {t('routines.newRoutine')}
          </Button>
        ) : null}
      </PrimaryActionFooter>
    </form>
  );
}
