import { runningOn, useAction, useReloadable, useReturnFocus } from '@/shared/hooks';
import type { SelectedProject } from '@/features/project-selection';
import { errorMessage, type EngineClient } from '@/shared/api';
import {
  CatalogCard,
  EmptyState,
  ErrorState,
  InlineNotice,
  Page,
  PageSection,
  ProviderLogo,
  SkeletonCards,
  SuccessState
} from '@/shared/components';
import type { CloudProvider, CloudRead } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useEffect, useMemo, useState } from 'react';
import { useSearchParams } from 'react-router';

import styles from './cloud-page.module.scss';
import { CloudConnectionForm } from './components/cloud-connection-form';
import { CloudConnectionRow } from './components/cloud-connection-row';
import { CloudProjectLinks } from './components/cloud-project-links';
import { useCloudLogin } from './hooks/use-cloud-login';
import { formatCloudMeta, providerBlurb } from './domain/labels';
import { createCloudApi } from './service/cloud-api';

export function CloudPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const api = useMemo(() => createCloudApi(client), [client]);
  const load = useCallback(async () => {
    const [providers, connections] = await Promise.all([api.catalog(), api.connections()]);
    return { providers, connections };
  }, [api]);
  const hub = useReloadable(load);
  const action = useAction(hub.reload);
  // O login volta como aviso do motor, não como resposta: a lista é relida quando ele termina, com a conexão já validada.
  const login = useCloudLogin(api, () => {
    hub.reload();
    action.announce('Login concluído: a conexão foi validada.');
  });
  const [adding, setAdding] = useState<CloudProvider | null>(null);
  const triggerRef = useReturnFocus(adding?.provider ?? null);
  // O «Conectar» da Visão geral chega com `?conectar=<provedor>`: o formulário abre assim que o catálogo carrega.
  const [searchParams, setSearchParams] = useSearchParams();
  const [wanted, setWanted] = useState(() => searchParams.get('conectar'));
  const providers = hub.value?.providers;
  if (wanted !== null && providers) {
    setWanted(null);
    setAdding(providers.find((entry) => entry.provider === wanted) ?? null);
  }
  const consumed = wanted === null;
  useEffect(() => {
    if (consumed && searchParams.has('conectar')) setSearchParams({}, { replace: true });
  }, [consumed, searchParams, setSearchParams]);

  const read = useCallback(
    async (connectionId: string, capability: string): Promise<CloudRead | null> => {
      let result: CloudRead | null = null;
      await action.run(async () => {
        result = await api.read({ connectionId, capability, limit: 50 });
      }, 'Não foi possível ler este recurso.');
      return result;
    },
    [action, api]
  );

  return (
    <Page
      title="Nuvem"
      meta={hub.value ? `Inteligência · ${formatCloudMeta(hub.value.connections)}` : 'Inteligência'}
      description="Contas AWS, Azure ou Google Cloud para leituras do projeto."
      details="Usa os mecanismos oficiais de cada provedor. Você decide, projeto a projeto, o que pode ser lido. Só leitura: nada é criado, alterado ou apagado nas contas."
    >
      {!hub.settled ? <SkeletonCards label="Lendo as conexões cloud…" cards={6} /> : null}
      {hub.settled && hub.value === null ? (
        <ErrorState onRetry={hub.reload}>
          {errorMessage(hub.error, 'Não foi possível ler as conexões cloud.')}
        </ErrorState>
      ) : null}

      {hub.value ? (
        <>
          <PageSection
            title="Provedores"
            description="Escolha um provedor e adicione a conexão com o mecanismo oficial."
          >
            {adding ? (
              <CloudConnectionForm
                key={adding.provider}
                provider={adding}
                busy={action.busy}
                onCancel={() => setAdding(null)}
                onSubmit={(input) =>
                  void action
                    .run(() => api.create(input), 'Não foi possível criar a conexão.', {
                      success: (connection) => `Conexão gravada: ${connection.health.label}.`
                    })
                    .then((ok) => ok && setAdding(null))
                }
              />
            ) : (
              <ul className={styles.cards} aria-label="Provedores cloud disponíveis">
                {hub.value.providers.map((provider) => (
                  <li key={provider.provider}>
                    <CatalogCard
                      icon={<ProviderLogo provider={provider.provider} />}
                      title={provider.name}
                      description={providerBlurb(provider)}
                      action={
                        <Button
                          ref={triggerRef(provider.provider)}
                          type="button"
                          variant="outlined"
                          disabled={action.busy}
                          onClick={() => setAdding(provider)}
                        >
                          Adicionar conexão {provider.name}
                        </Button>
                      }
                    />
                  </li>
                ))}
              </ul>
            )}
          </PageSection>

          <PageSection title="Conexões" description="Contas já ligadas e o que cada identidade pode ler.">
            {action.error ? (
              <InlineNotice tone="danger" title="Não foi possível concluir">
                {action.error}
              </InlineNotice>
            ) : null}
            {action.notice ? <SuccessState>{action.notice.text}</SuccessState> : null}
            {hub.value.connections.length === 0 ? (
              <EmptyState title="Nenhuma conexão cloud">
                Escolha um provedor na seção acima para gravar a primeira conexão. A credencial fica no mecanismo
                oficial, fora do Spock.
              </EmptyState>
            ) : (
              <ul className={styles.rows}>
                {hub.value.connections.map((connection) => (
                  <CloudConnectionRow
                    key={connection.id}
                    connection={connection}
                    provider={hub.value?.providers.find((provider) => provider.provider === connection.provider)}
                    busy={action.busy}
                    running={runningOn(action.running, connection.id)}
                    login={login.state}
                    onLogin={() => void login.begin(connection.id)}
                    onCancelLogin={login.cancel}
                    onValidate={() =>
                      void action.run(() => api.validate(connection.id), 'Não foi possível validar.', {
                        name: 'validate',
                        target: connection.id,
                        success: (updated) => `${updated.name}: ${updated.health.label}.`
                      })
                    }
                    onPermissions={() =>
                      void action.run(
                        () => api.permissions(connection.id),
                        'Não foi possível verificar as permissões.',
                        {
                          name: 'permissions',
                          target: connection.id,
                          success: (updated) => `Permissões de ${updated.name} verificadas.`
                        }
                      )
                    }
                    onRemove={() =>
                      void action.run(() => api.remove(connection.id), 'Não foi possível remover a conexão.', {
                        name: 'remove',
                        target: connection.id
                      })
                    }
                    onRead={(capability) => read(connection.id, capability)}
                  />
                ))}
              </ul>
            )}
          </PageSection>

          <CloudProjectLinks
            api={api}
            project={project}
            providers={hub.value.providers}
            connections={hub.value.connections}
            onChanged={hub.reload}
          />
        </>
      ) : null}
    </Page>
  );
}
