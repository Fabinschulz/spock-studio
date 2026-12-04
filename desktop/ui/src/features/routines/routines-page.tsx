import type { SelectedProject } from '@/features/project-selection';
import { NoProjectState } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import {
  ConfirmAction,
  EmptyState,
  InlineNotice,
  Page,
  PageSection,
  ResourceView,
  StatusChip,
  SurfaceCard
} from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { executionPath } from '@/shared/routing';
import { useLocale } from '@/shared/i18n';
import { cn } from '@/shared/utils';
import type { Routine, RoutineStepOption, RoutineTemplate } from '@/shared/schema';
import { runListSchema } from '@/shared/schema';
import { Button, SelectField, TextField } from '@mariliz/ui-kit';
import { useCallback, useMemo, useState } from 'react';
import { Link } from 'react-router';

import styles from './routines-page.module.scss';
import { createRoutineApi, type RoutineApi, type RoutineDraftInput } from './service/routine-api';

type Hub = {
  routines: Routine[];
  templates: RoutineTemplate[];
  steps: RoutineStepOption[];
  stats: { total: number; completed: number; failed: number; origins: Record<string, number> };
};

export function RoutinesPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const api = useMemo(() => createRoutineApi(client), [client]);
  const { t } = useLocale();
  if (!project) {
    return (
      <Page title={t('routines.title')}>
        <NoProjectState />
      </Page>
    );
  }
  return <ProjectRoutines key={project.projectId} api={api} client={client} project={project} />;
}

function ProjectRoutines({
  api,
  client,
  project
}: {
  api: RoutineApi;
  client: EngineClient;
  project: SelectedProject;
}) {
  const { t } = useLocale();
  const load = useCallback(async (): Promise<Hub> => {
    const [routines, templates, steps, runs] = await Promise.all([
      api.list(project.projectId),
      api.templates(),
      api.stepCatalog(),
      client.request(
        'run.list',
        { projectId: project.projectId, kinds: ['routine'], limit: 50 },
        runListSchema
      )
    ]);
    const origins: Record<string, number> = {};
    let completed = 0;
    let failed = 0;
    for (const run of runs.runs) {
      const origin = run.triggerDetail || run.trigger || 'manual';
      origins[origin] = (origins[origin] ?? 0) + 1;
      if (run.state.startsWith('completed')) completed += 1;
      if (run.state === 'failed') failed += 1;
    }
    return {
      routines,
      templates,
      steps,
      stats: { total: runs.runs.length, completed, failed, origins }
    };
  }, [api, client, project.projectId]);
  const hub = useAsyncResource(load);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [draft, setDraft] = useState<RoutineDraftInput>({
    name: '',
    description: '',
    enabled: true,
    trigger: 'manual',
    steps: []
  });
  const [lastRunId, setLastRunId] = useState<string | null>(null);
  const [removingId, setRemovingId] = useState<string | null>(null);

  const reload = hub.reload ?? (() => undefined);

  const run = async (action: () => Promise<void>, failure: string) => {
    setBusy(true);
    setError(null);
    setMessage(null);
    try {
      await action();
      reload();
    } catch (err) {
      setError(err instanceof Error ? err.message : failure);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Page
      title={t('routines.title')}
      description={t('routines.description', { name: project.displayName })}
      details={t('routines.details')}
    >
      {message ? <InlineNotice tone="success">{message}</InlineNotice> : null}
      {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}
      {lastRunId ? (
        <InlineNotice tone="info">
          Execução iniciada. <Link to={executionPath(lastRunId)}>Abrir o acompanhamento</Link>
        </InlineNotice>
      ) : null}

      <ResourceView resource={hub} loading="Lendo as rotinas…" fallbackError="Não foi possível ler as rotinas.">
        {(value) => (
          <>
            <PageSection
              title={t('routines.sectionTemplates')}
              description="Comece por um modelo pronto ou monte os passos abaixo."
            >
              <ul className={cn(styles.cardList, styles.templateGrid)}>
                {value.templates.map((template) => (
                  <li key={template.id} className={styles.cardItem}>
                    <SurfaceCard className={cn(styles.card, styles.templateCard)}>
                      <div className={styles.cardBody}>
                        <strong>{template.name}</strong>
                        <p>{template.description}</p>
                        <span className={styles.meta}>
                          {template.steps.length} etapa{template.steps.length === 1 ? '' : 's'}
                        </span>
                      </div>
                      <Button
                        type="button"
                        variant="outlined"
                        color="inherit"
                        disabled={busy}
                        onClick={() =>
                          void run(async () => {
                            const routine = await api.fromTemplate(project.projectId, template.id);
                            setDraft(toDraft(routine));
                            setMessage(`${routine.name} está pronta para revisar e executar.`);
                          }, 'Não foi possível usar o modelo.')
                        }
                      >
                        Usar modelo
                      </Button>
                    </SurfaceCard>
                  </li>
                ))}
              </ul>
            </PageSection>

            <PageSection
              title={t('routines.sectionEditor')}
              description="Dê um nome, escolha o gatilho e os passos. Intervalo e eventos só disparam com o aplicativo aberto."
            >
              <form
                className={styles.editor}
                onSubmit={(event) => {
                  event.preventDefault();
                  void run(async () => {
                    const saved = await api.save(project.projectId, draft);
                    setDraft(toDraft(saved));
                    setMessage('Rotina salva.');
                  }, 'Não foi possível salvar a rotina.');
                }}
              >
                <TextField
                  label="Nome da rotina"
                  value={draft.name}
                  onChange={(event) => setDraft((current) => ({ ...current, name: event.target.value }))}
                  required
                />
                <TextField
                  label="Descrição"
                  value={draft.description ?? ''}
                  onChange={(event) => setDraft((current) => ({ ...current, description: event.target.value }))}
                />
                <SelectField
                  label="Gatilho"
                  value={draft.trigger ?? 'manual'}
                  onChange={(event) =>
                    setDraft((current) => ({
                      ...current,
                      trigger: String(event.target.value) as RoutineDraftInput['trigger'],
                      intervalHours: String(event.target.value) === 'interval' ? (current.intervalHours ?? 24) : null,
                      eventKind: String(event.target.value) === 'event' ? (current.eventKind ?? 'sync.finished') : null
                    }))
                  }
                  options={[
                    { value: 'manual', label: t('routines.triggerManual') },
                    { value: 'interval', label: t('routines.triggerInterval') },
                    { value: 'event', label: t('routines.triggerEvent') }
                  ]}
                />
                {draft.trigger === 'interval' ? (
                  <SelectField
                    label="Intervalo"
                    value={String(draft.intervalHours ?? 24)}
                    onChange={(event) =>
                      setDraft((current) => ({ ...current, intervalHours: Number(event.target.value) }))
                    }
                    options={[
                      { value: '1', label: '1 hora' },
                      { value: '6', label: '6 horas' },
                      { value: '12', label: '12 horas' },
                      { value: '24', label: '24 horas' },
                      { value: '168', label: '7 dias' }
                    ]}
                  />
                ) : null}
                {draft.trigger === 'event' ? (
                  <SelectField
                    label="Evento"
                    value={draft.eventKind ?? 'sync.finished'}
                    onChange={(event) =>
                      setDraft((current) => ({
                        ...current,
                        eventKind: String(event.target.value) as NonNullable<RoutineDraftInput['eventKind']>
                      }))
                    }
                    options={[
                      { value: 'sync.finished', label: t('routines.eventSync') },
                      { value: 'iac.drift.found', label: t('routines.eventDrift') },
                      { value: 'run.failed', label: t('routines.eventRunFailed') },
                      { value: 'run.completed', label: t('routines.eventRunCompleted') }
                    ]}
                  />
                ) : null}
                <p className={styles.meta}>{t('routines.keepOpen')}</p>
                <InlineNotice tone="info">{t('routines.bindingHint')}</InlineNotice>
                <div className={styles.steps}>
                  {draft.steps.map((step, index) => (
                    <div key={`${step.capabilityId}-${index}`} className={styles.stepRow}>
                      <SelectField
                        label={`Passo ${index + 1}`}
                        value={step.capabilityId}
                        onChange={(event) =>
                          setDraft((current) => ({
                            ...current,
                            steps: current.steps.map((item, itemIndex) =>
                              itemIndex === index ? { ...item, capabilityId: String(event.target.value) } : item
                            )
                          }))
                        }
                        options={value.steps.map((option) => ({
                          value: option.capabilityId,
                          label: option.name
                        }))}
                      />
                      <SelectField
                        label={t('routines.onFailure')}
                        value={step.onFailure ?? 'stop'}
                        onChange={(event) =>
                          setDraft((current) => ({
                            ...current,
                            steps: current.steps.map((item, itemIndex) =>
                              itemIndex === index
                                ? {
                                    ...item,
                                    onFailure: String(event.target.value) as NonNullable<
                                      RoutineDraftInput['steps'][number]['onFailure']
                                    >,
                                    retryLimit:
                                      String(event.target.value) === 'retry' ? (item.retryLimit ?? 1) : 0
                                  }
                                : item
                            )
                          }))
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
                          setDraft((current) => ({
                            ...current,
                            steps: current.steps.filter((_, itemIndex) => itemIndex !== index)
                          }))
                        }
                      >
                        Remover
                      </Button>
                    </div>
                  ))}
                </div>
                <div className={styles.actions}>
                  <Button
                    type="button"
                    variant="outlined"
                    color="inherit"
                    disabled={busy || value.steps.length === 0}
                    onClick={() =>
                      setDraft((current) => ({
                        ...current,
                        steps: [...current.steps, { capabilityId: value.steps[0]!.capabilityId }]
                      }))
                    }
                  >
                    Adicionar passo
                  </Button>
                  <Button type="submit" disabled={busy || !draft.name.trim() || draft.steps.length === 0}>
                    {t('routines.save')}
                  </Button>
                  {draft.id ? (
                    <Button
                      type="button"
                      variant="text"
                      color="inherit"
                      disabled={busy}
                      onClick={() =>
                        setDraft({ name: '', description: '', enabled: true, trigger: 'manual', steps: [] })
                      }
                    >
                      Nova rotina
                    </Button>
                  ) : null}
                </div>
              </form>
            </PageSection>

            <PageSection title={t('routines.sectionStats')}>
              <p className={styles.meta}>
                {t('routines.statsRuns', { count: String(value.stats.total) })} ·{' '}
                {t('routines.statsSuccess', { count: String(value.stats.completed) })} ·{' '}
                {t('routines.statsFailed', { count: String(value.stats.failed) })}
              </p>
              {Object.keys(value.stats.origins).length > 0 ? (
                <ul className={styles.meta}>
                  {Object.entries(value.stats.origins).map(([origin, count]) => (
                    <li key={origin}>{t('routines.statsOrigin', { origin: `${origin} (${count})` })}</li>
                  ))}
                </ul>
              ) : null}
            </PageSection>

            <PageSection title={t('routines.sectionRun')} description="As rotinas salvas deste projeto.">
              {value.routines.length === 0 ? (
                <EmptyState title={t('routines.empty')}>{t('routines.emptyHint')}</EmptyState>
              ) : (
                <ul className={styles.cardList}>
                  {value.routines.map((routine) => (
                    <li key={routine.id} className={styles.cardItem}>
                      <SurfaceCard className={styles.card}>
                        <div className={styles.cardBody}>
                          <div className={styles.cardTitle}>
                            <strong>{routine.name}</strong>
                            <StatusChip tone={routine.enabled ? 'success' : 'neutral'}>
                              {routine.enabled ? 'Ativa' : 'Pausada'}
                            </StatusChip>
                          </div>
                          {routine.description ? <p>{routine.description}</p> : null}
                          <span className={styles.meta}>
                            {routine.steps.length} etapa{routine.steps.length === 1 ? '' : 's'} · versão{' '}
                            {routine.version} · {triggerLabel(routine)}
                          </span>
                        </div>
                        <div className={styles.cardActions}>
                          <Button
                            type="button"
                            disabled={busy || !routine.enabled}
                            onClick={() =>
                              void run(async () => {
                                const runId = await api.run(project.projectId, routine.id);
                                setLastRunId(runId);
                                setMessage(`Rotina “${routine.name}” em execução.`);
                              }, 'Não foi possível executar a rotina.')
                            }
                          >
                            {t('routines.run')}
                          </Button>
                          <Button
                            type="button"
                            variant="outlined"
                            color="inherit"
                            disabled={busy}
                            onClick={() => setDraft(toDraft(routine))}
                          >
                            {t('routines.edit')}
                          </Button>
                          <Button
                            type="button"
                            variant="outlined"
                            color="inherit"
                            disabled={busy}
                            onClick={() =>
                              void run(async () => {
                                await api.setEnabled(project.projectId, routine.id, !routine.enabled);
                                setMessage(routine.enabled ? 'Rotina pausada.' : 'Rotina ativada.');
                              }, 'Não foi possível alterar a rotina.')
                            }
                          >
                            {routine.enabled ? t('routines.pause') : t('routines.activate')}
                          </Button>
                          <Button
                            type="button"
                            variant="outlined"
                            color="inherit"
                            disabled={busy}
                            onClick={() =>
                              void run(async () => {
                                const copy = await api.duplicate(project.projectId, routine.id);
                                setMessage(`Cópia salva: ${copy.name}.`);
                              }, 'Não foi possível duplicar a rotina.')
                            }
                          >
                            {t('routines.duplicate')}
                          </Button>
                          {removingId === routine.id ? (
                            <ConfirmAction
                              label={`Excluir ${routine.name}`}
                              confirmLabel="Excluir rotina"
                              busy={busy}
                              onConfirm={() =>
                                void run(async () => {
                                  await api.remove(project.projectId, routine.id);
                                  setRemovingId(null);
                                  if (draft.id === routine.id) {
                                    setDraft({
                                      name: '',
                                      description: '',
                                      enabled: true,
                                      trigger: 'manual',
                                      steps: []
                                    });
                                  }
                                  setMessage('Rotina excluída.');
                                }, 'Não foi possível excluir a rotina.')
                              }
                              onCancel={() => setRemovingId(null)}
                            >
                              Excluir a rotina “{routine.name}”? Esta ação não desfaz execuções já registradas.
                            </ConfirmAction>
                          ) : (
                            <Button
                              type="button"
                              variant="text"
                              color="inherit"
                              disabled={busy}
                              onClick={() => setRemovingId(routine.id)}
                            >
                              {t('routines.remove')}
                            </Button>
                          )}
                        </div>
                      </SurfaceCard>
                    </li>
                  ))}
                </ul>
              )}
            </PageSection>
          </>
        )}
      </ResourceView>
    </Page>
  );
}

function toDraft(routine: Routine): RoutineDraftInput {
  return {
    id: routine.id,
    name: routine.name,
    description: routine.description,
    enabled: routine.enabled,
    trigger: routine.trigger,
    intervalHours: routine.intervalHours ?? null,
    eventKind: routine.eventKind ?? null,
    steps: routine.steps.map((step) => ({
      id: step.id,
      capabilityId: step.capabilityId,
      input: step.input,
      onFailure: step.onFailure,
      retryLimit: step.retryLimit
    }))
  };
}

function triggerLabel(routine: Routine): string {
  if (routine.trigger === 'interval') return `a cada ${routine.intervalHours ?? '?'} h`;
  if (routine.trigger === 'event') {
    if (routine.eventKind === 'sync.finished') return 'após sincronizar';
    if (routine.eventKind === 'iac.drift.found') return 'quando há desvio';
    if (routine.eventKind === 'run.failed') return 'quando uma execução falha';
    if (routine.eventKind === 'run.completed') return 'quando uma execução conclui';
    return 'por evento';
  }
  return 'manual';
}
