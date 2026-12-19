import { useAction, useReloadable } from '@/shared/hooks';
import type { SelectedProject } from '@/features/project-selection';
import { errorMessage } from '@/shared/api';
import { pathTo } from '@/shared/routing';
import type { Connection, IntegrationCatalog } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';

import { EmptyState, ErrorState, InlineNotice, LoadingState, PageSection, Term } from '@/shared/components';
import styles from '../../integrations-page.module.scss';
import type { IntegrationApi } from '../../service/integration-api';
import { Feedback } from '../feedback';
import { IntegrationRow } from './integration-row';
import { LinkForm } from './link-form';
import { ProjectSummary } from './project-summary';

/**
 * Enquanto uma sincronização anda, o motor avisa por evento e a lista se atualiza na hora. Esta leitura periódica é só a
 * rede de segurança, para um aviso perdido (a janela foi suspensa, por exemplo) não deixar a tela presa em "Sincronizando".
 */
const SYNC_FALLBACK_POLL_MS = 15_000;

/** O pedido de quem clicou em «Gerenciar vínculo» no cartão de uma conexão. O número muda a cada clique, mesmo na mesma conexão. */
export interface ManageRequest {
  connectionId: string;
  nonce: number;
}

interface ProjectIntegrationsSectionProps {
  api: IntegrationApi;
  project: SelectedProject | null;
  catalog: IntegrationCatalog;
  connections: Connection[];
  manage: ManageRequest | null;
  onChanged: () => void;
}

/** O que a seção diz a quem pediu para gerenciar o vínculo: o que aconteceu na tela e o que fazer em seguida. */
interface Guide {
  title: string;
  text: string;
}

export function ProjectIntegrationsSection({ project, ...rest }: ProjectIntegrationsSectionProps) {
  if (!project)
    return (
      <PageSection title="Neste projeto" description={SECTION_DESCRIPTION}>
        <EmptyState
          title="Nenhum projeto aberto"
          action={
            <Button type="button" variant="outlined" size="small" href={pathTo('home')}>
              Abrir a Home
            </Button>
          }
        >
          Escolha uma pasta na Home para vincular conexões a ela.
        </EmptyState>
      </PageSection>
    );

  // A chave remonta a lista ao trocar de projeto: nenhum vínculo de um projeto aparece, nem por um instante, em outro.
  return <ProjectIntegrations key={project.projectId} project={project} {...rest} />;
}

const SECTION_DESCRIPTION = 'O que este projeto pode ler de cada conexão. Fora do recorte marcado, nada é consultado.';

function ProjectIntegrations({
  api,
  project,
  catalog,
  connections,
  manage,
  onChanged
}: ProjectIntegrationsSectionProps & { project: SelectedProject }) {
  const { projectId } = project;
  const load = useCallback(() => api.integrations(projectId), [api, projectId]);
  const list = useReloadable(load);
  const reloadList = list.reload;
  const reload = useCallback(() => {
    reloadList();
    onChanged();
  }, [reloadList, onChanged]);
  const action = useAction(reload);
  const { busy, error, notice } = action;
  const [linking, setLinking] = useState<string | null>(null);
  const [guide, setGuide] = useState<Guide | null>(null);
  // Uma ação nova (sincronizar, mudar o recorte, vincular) responde por conta própria: a orientação anterior sai da frente.
  const run: typeof action.run = (...args) => {
    setGuide(null);
    return action.run(...args);
  };
  // Qual pedido já foi atendido, para a seção atender cada clique uma vez. Um pedido anterior à seção (troca de projeto) não conta.
  const [handled, setHandled] = useState(manage?.nonce ?? 0);
  // Cada atendimento do pedido ganha um número: ele destaca a área de novo e leva o foco até ela.
  const [attention, setAttention] = useState(0);
  const area = useRef<HTMLDivElement>(null);

  const integrations = list.value;

  // O clique em «Gerenciar vínculo» tem de mudar o que a pessoa vê: abre o formulário de quem ainda não tem vínculo e
  // aponta os vínculos de quem já tem. Só rolar a tela não basta: com a seção já à vista, nada parecia acontecer.
  if (manage && manage.nonce !== handled && integrations !== null) {
    setHandled(manage.nonce);
    const connection = connections.find((entry) => entry.id === manage.connectionId);
    if (connection?.status === 'connected') {
      const linked = integrations.filter((integration) => integration.connectionId === connection.id);
      if (linked.length === 0) {
        setLinking(connection.id);
        setGuide({
          title: `Vincular ${connection.name} a este projeto`,
          text: 'Informe o recurso que o projeto vai ler e marque os dados permitidos. Fora desse recorte, nada é consultado. Depois de vincular, sincronize para trazer os dados.'
        });
      } else {
        setLinking(null);
        setGuide({
          title: `Vínculos de ${connection.name} neste projeto`,
          text: `${linked.length === 1 ? 'Há 1 vínculo' : `Há ${linked.length} vínculos`} abaixo. Em cada um você muda o recorte, sincroniza ou desvincula. Para ligar outro recurso, use «Vincular ${connection.name}».`
        });
      }
      setAttention((current) => current + 1);
    }
  }

  useEffect(() => {
    if (attention === 0 || !area.current) return;
    const target = area.current;
    if (typeof target.scrollIntoView === 'function') target.scrollIntoView({ behavior: 'smooth', block: 'start' });
    // O formulário recém-aberto recebe o foco no primeiro campo; sem formulário, a própria área o recebe.
    (target.querySelector<HTMLElement>('form input') ?? target).focus({ preventScroll: true });
  }, [attention]);

  useEffect(() => {
    let stop: (() => void) | undefined;
    let active = true;
    api
      .onSyncEvent((event) => {
        if (event.data.projectId === projectId) reload();
      })
      .then(
        (unlisten) => {
          if (active) stop = unlisten;
          else unlisten();
        },
        () => undefined
      );
    return () => {
      active = false;
      stop?.();
    };
  }, [api, projectId, reload]);

  const syncing = integrations?.some((integration) => integration.syncing) ?? false;
  useEffect(() => {
    if (!syncing) return;
    const timer = setTimeout(reload, SYNC_FALLBACK_POLL_MS);
    return () => clearTimeout(timer);
  }, [syncing, integrations, reload]);

  const title = `Neste projeto: ${project.displayName}`;
  // A mesma moldura nos três estados (lendo, falhou, pronto): a seção não é refeita quando os vínculos chegam.
  const frame = (children: ReactNode) => (
    <div ref={area} tabIndex={-1} className={styles.area}>
      {attention > 0 ? <span key={attention} className={styles.attention} aria-hidden="true" /> : null}
      {children}
    </div>
  );
  if (!list.settled)
    return frame(
      <PageSection title={title} description={SECTION_DESCRIPTION}>
        <LoadingState>Lendo os vínculos do projeto…</LoadingState>
      </PageSection>
    );
  if (integrations === null)
    return frame(
      <PageSection title={title} description={SECTION_DESCRIPTION}>
        <ErrorState onRetry={reloadList}>
          {errorMessage(list.error, 'Não foi possível ler os vínculos do projeto.')}
        </ErrorState>
      </PageSection>
    );

  const linkable = connections.filter((connection) => connection.status === 'connected');
  const linkingConnection = linkable.find((connection) => connection.id === linking);
  const linkingConnector = catalog.connectors.find((connector) => connector.provider === linkingConnection?.provider);

  // O projeto sem vínculo e com conexão pronta é o que trava o fluxo: o convite vai ao topo da tela, num painel.
  const needsLink = integrations.length === 0 && linkable.length > 0;

  return frame(
    <PageSection
      title={needsLink ? 'Vincule uma ferramenta a este projeto' : title}
      variant={needsLink ? 'panel' : 'plain'}
      description={
        needsLink ? (
          <>
            Este projeto ainda não lê dados de nenhuma ferramenta. Escolha uma conexão ativa para criar o{' '}
            <Term id="projectLink" />: você indica o recurso e quais dados ele pode ler.
          </>
        ) : (
          SECTION_DESCRIPTION
        )
      }
    >
      <ProjectSummary project={project} integrations={integrations} connectors={catalog.connectors} />
      {guide ? (
        <InlineNotice tone="info" title={guide.title} role="status">
          {guide.text}
        </InlineNotice>
      ) : null}
      {notice ? <Feedback kind="success">{notice.text}</Feedback> : null}
      {error ? <Feedback kind="error">{error}</Feedback> : null}
      {integrations.length === 0 && !needsLink ? <p>Nenhuma conexão vinculada a este projeto.</p> : null}
      {integrations.length > 0 ? (
        <ul className={styles.rows}>
          {integrations.map((integration) => (
            <IntegrationRow
              key={integration.id}
              integration={integration}
              connector={catalog.connectors.find((connector) => connector.provider === integration.provider)}
              busy={busy}
              onSync={() => void run(() => api.sync(projectId, integration.id), 'Não foi possível sincronizar.')}
              onConfigure={(change) =>
                void run(
                  () => api.configure({ projectId, integrationId: integration.id, ...change }),
                  'Não foi possível mudar o recorte.'
                )
              }
              onUnlink={() =>
                void run(() => api.unlink(projectId, integration.id), 'Não foi possível desvincular.', {
                  success: () => `Vínculo com ${integration.scope.resourceName} removido.`
                })
              }
              loadHistory={() => api.history(projectId, integration.id)}
            />
          ))}
        </ul>
      ) : null}

      {linkingConnection && linkingConnector ? (
        <LinkForm
          key={linkingConnection.id}
          connection={linkingConnection}
          connector={linkingConnector}
          busy={busy}
          onCancel={() => {
            setLinking(null);
            setGuide(null);
          }}
          onSubmit={(resource, dataKinds) =>
            void run(
              () => api.link({ projectId, connectionId: linkingConnection.id, resource, dataKinds }),
              'Não foi possível vincular.',
              {
                success: (linked) =>
                  `${linked.scope.resourceName} vinculado a este projeto. Sincronize para trazer os dados.`
              }
            ).then((ok) => {
              if (ok) setLinking(null);
            })
          }
        />
      ) : linkable.length > 0 ? (
        <div className={styles.actions}>
          {linkable.map((connection) => (
            <Button
              key={connection.id}
              type="button"
              variant="outlined"
              disabled={busy}
              onClick={() => setLinking(connection.id)}
            >
              Vincular {connection.name}
            </Button>
          ))}
        </div>
      ) : (
        <p className={styles.meta}>Para vincular, é preciso ter uma conexão ativa: conecte um serviço logo abaixo.</p>
      )}
    </PageSection>
  );
}
