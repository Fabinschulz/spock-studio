import { useReloadable } from '@/shared/hooks';
import type { SelectedProject } from '@/features/project-selection';
import { errorMessage, type EngineClient } from '@/shared/api';
import { AppIcon, Disclosure, ErrorState, InlineNotice, Page, SkeletonCards, StatusChip } from '@/shared/components';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useEffect, useMemo, useState } from 'react';
import { useSearchParams } from 'react-router';

import { ConnectionsSection } from './components/connections/connections-section';
import { IntegrationsOverview } from './components/integrations-overview';
import { ProjectIntegrationsSection, type ManageRequest } from './components/project/project-integrations-section';
import { needsAttention, viewCatalog } from './domain/catalog-view';
import { formatConnectionsMeta } from './domain/labels';
import { createIntegrationApi } from './service/integration-api';

export function IntegrationsPage({ client, project }: { client: EngineClient; project: SelectedProject | null }) {
  const api = useMemo(() => createIntegrationApi(client), [client]);
  const load = useCallback(async () => {
    // O resumo é um complemento: se ele falhar, a central continua inteira e cada conexão diz que não conseguiu mostrá-lo.
    const [catalog, connections, reach] = await Promise.all([
      api.catalog(),
      api.connections(),
      api.reach().catch(() => null)
    ]);
    return { catalog, connections, reach };
  }, [api]);
  const hub = useReloadable(load);
  // O cartão «Conectar» da Visão geral chega aqui com `?conectar=<serviço>`: o formulário abre direto e o pedido sai do endereço.
  const [searchParams, setSearchParams] = useSearchParams();
  const [connectProvider] = useState(() => searchParams.get('conectar'));
  useEffect(() => {
    if (connectProvider !== null) setSearchParams({}, { replace: true });
  }, [connectProvider, setSearchParams]);
  // Cada clique em «Gerenciar vínculo» é um pedido novo, mesmo para a mesma conexão: o número faz o repetido valer de novo.
  const [manage, setManage] = useState<ManageRequest | null>(null);
  const manageLinks = useCallback((connectionId: string) => {
    setManage((previous) => ({ connectionId, nonce: (previous?.nonce ?? 0) + 1 }));
  }, []);
  // «Adicionar integração» leva aos serviços que faltam; cada clique vale de novo, como o de gerenciar vínculo.
  const [addRequest, setAddRequest] = useState(0);

  const projectSection = hub.value ? (
    <ProjectIntegrationsSection
      api={api}
      project={project}
      catalog={hub.value.catalog}
      connections={hub.value.connections}
      manage={manage}
      onChanged={hub.reload}
    />
  ) : null;

  return (
    <Page
      title="Serviços"
      width="wide"
      meta={
        hub.value ? (
          <>
            Inteligência · {formatConnectionsMeta(hub.value.connections)}
            {hub.value.connections.length > 0 ? (
              <>
                {' · '}
                {hub.value.connections.some(needsAttention) ? (
                  <StatusChip tone="warning">Requer atenção</StatusChip>
                ) : (
                  <StatusChip tone="success">Tudo funcionando</StatusChip>
                )}
              </>
            ) : null}
          </>
        ) : (
          'Inteligência'
        )
      }
      description="Serviços externos e vínculos com o projeto aberto."
      actions={
        hub.value ? (
          <Button
            type="button"
            variant="contained"
            startIcon={<AppIcon name="add" size="sm" />}
            onClick={() => setAddRequest((current) => current + 1)}
          >
            Adicionar integração
          </Button>
        ) : undefined
      }
      details="As credenciais ficam só neste computador, no cofre do sistema, e não aparecem em nenhuma tela."
    >
      {!hub.settled ? <SkeletonCards label="Lendo as integrações…" cards={6} /> : null}
      {hub.settled && hub.value === null ? (
        <ErrorState onRetry={hub.reload}>{errorMessage(hub.error, 'Não foi possível ler as integrações.')}</ErrorState>
      ) : null}

      {hub.value ? (
        <>
          {/* O que destrava o fluxo do projeto aberto vem antes de tudo: quem chega daqui quase não rola a página. */}
          {project ? projectSection : null}
          {!hub.value.catalog.vaultAvailable ? (
            <InlineNotice tone="warning" title="Armazenamento protegido indisponível">
              O Spock Studio não encontrou um cofre do sistema para guardar credenciais com proteção. Para não gravá-las
              em texto puro, novas conexões com token ou com login pela conta ficam desativadas. Conexões que usam o
              login do gh, que não guardam nada, seguem disponíveis.
              {hub.value.catalog.vaultHint ? ` ${hub.value.catalog.vaultHint}` : ''}
            </InlineNotice>
          ) : (
            <Disclosure summary={`Cofre: ${hub.value.catalog.vaultName}`}>
              As credenciais ficam protegidas neste computador, no cofre do sistema.
            </Disclosure>
          )}
          <IntegrationsOverview
            connections={hub.value.connections}
            availableCount={
              viewCatalog(hub.value.catalog.connectors, hub.value.connections, '', 'todas').counts.disponiveis
            }
          />
          <ConnectionsSection
            api={api}
            catalog={hub.value.catalog}
            connections={hub.value.connections}
            reach={hub.value.reach}
            projectId={project?.projectId ?? null}
            onManageLinks={manageLinks}
            onChanged={hub.reload}
            addRequest={addRequest}
            initialConnect={connectProvider}
          />
          {project ? null : projectSection}
        </>
      ) : null}
    </Page>
  );
}
