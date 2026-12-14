import type { SelectedProject } from '@/features/project-selection';
import { NoProjectState } from '@/features/project-selection';
import type { EngineClient } from '@/shared/api';
import {
  InlineNotice,
  Page,
  PageSection,
  ResourceView,
  SkeletonList,
  TabStrip,
  tabId,
  tabPanelId,
  type TabStripItem
} from '@/shared/components';
import { useLocale } from '@/shared/i18n';
import { executionPath } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';

import { RoutineEditor } from './components/routine-editor';
import { RoutineList } from './components/routine-list';
import { RoutineRuns } from './components/routine-runs';
import { TemplateCatalog } from './components/template-catalog';
import { toDraft } from './domain/draft';
import { displayRunState } from './domain/labels';
import { useRoutinesHub, type RoutinesTab } from './hooks/use-routines-hub';
import styles from './routines-page.module.scss';

const STRIP = 'rotinas';

export function RoutinesPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const { t } = useLocale();
  if (!project) {
    return (
      <Page title={t('routines.title')}>
        <NoProjectState />
      </Page>
    );
  }
  return <ProjectRoutines key={project.projectId} client={client} project={project} />;
}

function ProjectRoutines({ client, project }: { client: EngineClient; project: SelectedProject }) {
  const { t } = useLocale();
  const ctrl = useRoutinesHub(client, project.projectId);
  const { hub, action, api, draft, setDraft, tab, setTab, lastRun, setLastRun, removingId, setRemovingId } = ctrl;

  const tabs: TabStripItem<RoutinesTab>[] = [
    {
      id: 'templates',
      label: t('routines.tabTemplates'),
      badge: hub.status === 'ready' ? hub.value.templates.length : undefined
    },
    {
      id: 'mine',
      label: t('routines.tabMine'),
      badge: hub.status === 'ready' ? hub.value.routines.length : undefined
    },
    {
      id: 'runs',
      label: t('routines.tabRuns'),
      badge: hub.status === 'ready' ? hub.value.stats.total : undefined
    }
  ];

  return (
    <Page
      title={t('routines.title')}
      width="wide"
      meta={t('routines.meta', { name: project.displayName })}
      description={t('routines.description', { name: project.displayName })}
      details={t('routines.details')}
    >
      {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      {lastRun ? (
        <InlineNotice
          tone={lastRun.state === 'failed' ? 'danger' : lastRun.state.startsWith('completed') ? 'success' : 'info'}
        >
          {t('routines.runFinished', { state: displayRunState({ state: lastRun.state, interrupted: false }) })}{' '}
          <Button type="button" variant="text" size="small" href={executionPath(lastRun.runId)}>
            {t('routines.openRun')}
          </Button>
        </InlineNotice>
      ) : null}

      <TabStrip id={STRIP} aria-label={t('routines.tabs')} tabs={tabs} value={tab} onChange={setTab} />

      <ResourceView
        resource={hub}
        loading={t('routines.loading')}
        fallbackError={t('routines.loadError')}
        skeleton={<SkeletonList label={t('routines.loading')} rows={6} />}
      >
        {(value) => (
          <>
            <div
              role="tabpanel"
              id={tabPanelId(STRIP, 'templates')}
              aria-labelledby={tabId(STRIP, 'templates')}
              hidden={tab !== 'templates'}
              className={styles.panel}
            >
              {tab === 'templates' ? (
                <TemplateCatalog
                  templates={value.templates}
                  steps={value.steps}
                  busy={action.busy}
                  onUse={(template) =>
                    void action.run(
                      async () => {
                        const routine = await api.fromTemplate(project.projectId, template.id);
                        setDraft(toDraft(routine));
                        setTab('mine');
                        return routine;
                      },
                      t('routines.useTemplateError'),
                      {
                        name: 'fromTemplate',
                        success: (routine) => t('routines.useTemplateSuccess', { name: routine.name })
                      }
                    )
                  }
                />
              ) : null}
            </div>

            <div
              role="tabpanel"
              id={tabPanelId(STRIP, 'mine')}
              aria-labelledby={tabId(STRIP, 'mine')}
              hidden={tab !== 'mine'}
              className={styles.panel}
            >
              {tab === 'mine' ? (
                <>
                  <PageSection title={t('routines.sectionEditor')}>
                    <RoutineEditor
                      draft={draft}
                      steps={value.steps}
                      busy={action.busy}
                      onChange={setDraft}
                      onSave={() =>
                        void action.run(
                          async () => {
                            const saved = await api.save(project.projectId, draft);
                            setDraft(toDraft(saved));
                            return saved;
                          },
                          t('routines.saveError'),
                          { name: 'save', success: () => t('routines.saveSuccess') }
                        )
                      }
                      onReset={ctrl.resetDraft}
                    />
                  </PageSection>
                  <PageSection title={t('routines.sectionRun')}>
                    <RoutineList
                      routines={value.routines}
                      steps={value.steps}
                      busy={action.busy}
                      running={action.running}
                      removingId={removingId}
                      onBrowseTemplates={() => setTab('templates')}
                      onEdit={ctrl.editRoutine}
                      onRun={(routine) =>
                        void action.run(
                          async () => {
                            const result = await api.run(project.projectId, routine.id);
                            setLastRun(result);
                            return result;
                          },
                          t('routines.runError'),
                          {
                            name: 'run',
                            target: routine.id,
                            success: () => t('routines.runStarted', { name: routine.name })
                          }
                        )
                      }
                      onToggle={(routine) =>
                        void action.run(
                          () => api.setEnabled(project.projectId, routine.id, !routine.enabled),
                          t('routines.toggleError'),
                          {
                            name: 'toggle',
                            target: routine.id,
                            success: () => (routine.enabled ? t('routines.pausedNotice') : t('routines.enabledNotice'))
                          }
                        )
                      }
                      onDuplicate={(routine) =>
                        void action.run(
                          () => api.duplicate(project.projectId, routine.id),
                          t('routines.duplicateError'),
                          {
                            name: 'duplicate',
                            target: routine.id,
                            success: (copy) => t('routines.duplicateSuccess', { name: copy.name })
                          }
                        )
                      }
                      onAskRemove={(routine) => setRemovingId(routine.id)}
                      onCancelRemove={() => setRemovingId(null)}
                      onConfirmRemove={(routine) =>
                        void action.run(
                          async () => {
                            await api.remove(project.projectId, routine.id);
                            setRemovingId(null);
                            if (draft.id === routine.id) ctrl.resetDraft();
                          },
                          t('routines.removeError'),
                          { name: 'remove', target: routine.id, success: () => t('routines.removeSuccess') }
                        )
                      }
                    />
                  </PageSection>
                </>
              ) : null}
            </div>

            <div
              role="tabpanel"
              id={tabPanelId(STRIP, 'runs')}
              aria-labelledby={tabId(STRIP, 'runs')}
              hidden={tab !== 'runs'}
              className={styles.panel}
            >
              {tab === 'runs' ? <RoutineRuns runs={value.runs} stats={value.stats} /> : null}
            </div>
          </>
        )}
      </ResourceView>
    </Page>
  );
}
