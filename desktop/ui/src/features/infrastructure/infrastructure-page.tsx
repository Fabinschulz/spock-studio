import { useAction, useReloadable } from '@/shared/hooks';
import { createCloudApi } from '@/features/cloud';
import type { SelectedProject } from '@/features/project-selection';
import { errorMessage, type EngineClient } from '@/shared/api';
import {
  EmptyState,
  ErrorState,
  InlineNotice,
  LoadingState,
  Page,
  PageSection,
  SuccessState
} from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { IacEngine, IacRuntimeOffer, IacRuntimeSource } from '@/shared/schema';
import { useCallback, useMemo, useState } from 'react';
import { Link } from 'react-router';

import { GeneratePanel } from './components/generate-panel';
import { IacOperations } from './components/iac-operations';
import { LifecycleStrip } from './components/lifecycle-strip';
import { OverviewMetrics } from './components/overview-metrics';
import { StatePanel } from './components/state-panel';
import { ProjectRuntime } from './components/project-runtime';
import { RuntimePanel } from './components/runtime-panel';
import { WorkspaceTabs, type InfrastructureWorkspace } from './components/workspace-tabs';
import styles from './infrastructure-page.module.scss';
import { ENGINE_NAME } from './domain/labels';
import { linkedConnections } from './domain/linked-connections';
import { createIacApi } from './service/iac-api';

export function InfrastructurePage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const api = useMemo(() => createIacApi(client), [client]);
  const cloud = useMemo(() => createCloudApi(client), [client]);
  const projectId = project?.projectId;
  // A consulta não fala com a rede: só olha a pasta do Spock e pergunta a versão ao tofu e ao terraform da máquina. As
  // conexões vinculadas são lidas aqui uma vez para os três painéis (UI-18).
  const load = useCallback(async () => {
    const [runtime, connections, links] = await Promise.all([
      api.status(projectId),
      cloud.connections().catch(() => null),
      projectId ? cloud.links(projectId).catch(() => null) : Promise.resolve([])
    ]);
    return { runtime, connections, linked: linkedConnections(links, connections) };
  }, [api, cloud, projectId]);
  const hub = useReloadable(load);
  const action = useAction(hub.reload);
  const [offer, setOffer] = useState<IacRuntimeOffer | null>(null);
  const [workspace, setWorkspace] = useState<InfrastructureWorkspace>('overview');

  const requestOffer = (engine?: IacEngine) =>
    void action.run(
      async () => setOffer(await api.offer({ ...(projectId ? { projectId } : {}), ...(engine ? { engine } : {}) })),
      'Não foi possível consultar as versões publicadas.'
    );

  const install = (chosen: IacRuntimeOffer) =>
    void action
      .run(() => api.install(chosen), 'Nada foi instalado.', {
        success: () => `${chosen.engineName} ${chosen.version} instalado e verificado.`
      })
      .then((ok) => ok && setOffer(null));

  const pin = (choice: { engine: IacEngine; version: string; source: IacRuntimeSource } | null) => {
    if (!projectId) return;
    void action.run(() => api.pin(projectId, choice), 'Não foi possível trocar a ferramenta do projeto.', {
      success: () =>
        choice
          ? `Projeto fixado no ${ENGINE_NAME[choice.engine]} ${choice.version}.`
          : 'Projeto de volta à escolha automática.'
    });
  };

  const connected = hub.value?.connections?.filter((connection) => connection.status === 'connected').length ?? 0;

  return (
    <Page
      title="Infraestrutura"
      meta={
        hub.value ? `${connected} ${connected === 1 ? 'conexão cloud ligada' : 'conexões cloud ligadas'}` : undefined
      }
      description="Valide, planeje e aplique os arquivos de infraestrutura do projeto, com OpenTofu ou Terraform."
      details="O OpenTofu é gratuito e o padrão. Conectar uma conta não autoriza criar recursos; gerar arquivos não autoriza executá-los; um plano não autoriza a aplicação."
    >
      {!hub.settled ? <LoadingState>Procurando OpenTofu e Terraform nesta máquina…</LoadingState> : null}
      {hub.settled && hub.value === null ? (
        <ErrorState onRetry={hub.reload}>
          {errorMessage(hub.error, 'Não foi possível ler o estado da infraestrutura.')}
        </ErrorState>
      ) : null}

      {hub.value ? (
        <>
          <WorkspaceTabs value={workspace} onChange={setWorkspace} projectOpen={project !== null} />

          <div
            id="infra-panel-overview"
            role="tabpanel"
            className={styles.tabPanel}
            aria-labelledby="infra-tab-overview"
            hidden={workspace !== 'overview'}
          >
            <PageSection title="Resumo">
              <OverviewMetrics
                runtime={hub.value.runtime}
                connected={connected}
                connectionsTotal={hub.value.connections?.length ?? null}
                projectName={project?.displayName ?? null}
              />
            </PageSection>

            <PageSection title="Ciclo de uma mudança">
              <LifecycleStrip />
            </PageSection>

            <PageSection title="OpenTofu e Terraform">
              {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
              {action.notice ? <SuccessState>{action.notice.text}</SuccessState> : null}
              <RuntimePanel
                status={hub.value.runtime}
                offer={offer}
                busy={action.busy}
                onRequestOffer={requestOffer}
                onDiscardOffer={() => setOffer(null)}
                onInstall={install}
                onDecline={() =>
                  void action.run(() => api.decline(), 'Não foi possível registrar a recusa.', {
                    success: () =>
                      'Combinado: nada será instalado. A gestão de infraestrutura fica indisponível até você pedir.'
                  })
                }
                onAdopt={(engine, version) =>
                  void action.run(
                    () => api.adopt(engine, version),
                    'Não foi possível usar a instalação desta máquina.',
                    {
                      success: () => `O Spock vai usar o ${ENGINE_NAME[engine]} ${version} desta máquina.`
                    }
                  )
                }
                onRemove={(engine, version) =>
                  void action.run(() => api.remove(engine, version), 'A versão não foi removida.', {
                    success: () => `${ENGINE_NAME[engine]} ${version} removido da pasta do Spock.`
                  })
                }
              />
            </PageSection>

            <PageSection title="Projeto">
              {project ? (
                <ProjectRuntime project={project} status={hub.value.runtime} busy={action.busy} onPin={pin} />
              ) : (
                <EmptyState title="Nenhum projeto aberto">
                  Abra um projeto na <Link to={pathTo('home')}>tela inicial</Link> para ver o que os arquivos .tf exigem
                  e qual versão ele usa.
                </EmptyState>
              )}
            </PageSection>

            <PageSection title="Provedores">
              <p className={styles.meta}>
                {hub.value.connections === null
                  ? 'Não foi possível ler as conexões cloud.'
                  : `${hub.value.connections.length} ${hub.value.connections.length === 1 ? 'conexão' : 'conexões'} cloud, ${connected} ${connected === 1 ? 'conectada' : 'conectadas'}. `}
                As conexões identificam contas e leem recursos; o OpenTofu (ou o Terraform) declara e muda a
                infraestrutura. Uma não substitui a outra. <Link to={pathTo('cloud')}>Abrir Conexões › Nuvem</Link>
              </p>
            </PageSection>
          </div>

          <div
            id="infra-panel-design"
            role="tabpanel"
            className={styles.tabPanel}
            aria-labelledby="infra-tab-design"
            hidden={workspace !== 'design'}
          >
            {project ? (
              <PageSection title="Gerar infraestrutura">
                <GeneratePanel
                  key={`generate-${project.projectId}`}
                  client={client}
                  api={api}
                  project={project}
                  linked={hub.value.linked}
                />
              </PageSection>
            ) : (
              <EmptyState title="Abra um projeto">
                O desenho dos arquivos .tf precisa de um projeto aberto na <Link to={pathTo('home')}>tela inicial</Link>
                .
              </EmptyState>
            )}
          </div>

          <div
            id="infra-panel-operate"
            role="tabpanel"
            className={styles.tabPanel}
            aria-labelledby="infra-tab-operate"
            hidden={workspace !== 'operate'}
          >
            {project ? (
              <>
                <PageSection title="State">
                  <StatePanel
                    key={`state-${project.projectId}`}
                    api={api}
                    project={project}
                    linked={hub.value.linked}
                    ready={hub.value.runtime.project?.selected != null}
                  />
                </PageSection>

                <PageSection title="Validar e planejar">
                  <IacOperations
                    key={project.projectId}
                    api={api}
                    project={project}
                    linked={hub.value.linked}
                    ready={hub.value.runtime.project?.selected != null}
                  />
                </PageSection>
              </>
            ) : (
              <EmptyState title="Abra um projeto">
                Validar, planejar e aplicar precisam de um projeto aberto na{' '}
                <Link to={pathTo('home')}>tela inicial</Link>.
              </EmptyState>
            )}
          </div>
        </>
      ) : null}
    </Page>
  );
}
