import type { EngineClient } from '@/shared/api';
import {
  EmptyPanel,
  InlineNotice,
  MetricGrid,
  MetricItem,
  PageSection,
  ResourceView,
  SkeletonList,
  StatusBadge
} from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import type { McpInventory } from '@/shared/schema';
import { FileIcon, SecureLockIcon, ServerIcon, ShieldCheckIcon, ShieldWarningIcon } from '@mariliz/ui-kit';
import { useCallback } from 'react';

import { reachBreakdown, summarizeMcp } from '../domain/mcp-summary';
import { readMcp } from '../service/project-api';
import { McpServerCard } from './mcp-server-card';
import styles from './mcp.module.scss';

/**
 * Só leitura: o Spock Studio não grava esse arquivo, e o motor nunca devolve valores de variáveis, argumentos ou
 * cabeçalhos, só onde há uma credencial escrita no arquivo. A lista é o que o arquivo declara: o Spock Studio não testa
 * se cada servidor está de fato conectado.
 */
export function McpSection({ client, projectId }: { client: EngineClient; projectId: string }) {
  const load = useCallback(() => readMcp(client, projectId), [client, projectId]);
  const inventory = useAsyncResource(load);

  return (
    <PageSection
      title="Servidores MCP"
      description={
        <>
          Servidores declarados no <span className={styles.mono}>.mcp.json</span> do projeto. A lista mostra o que está
          escrito no arquivo, não se cada servidor está conectado.
        </>
      }
      action={<StatusBadge icon={<SecureLockIcon fontSize="inherit" />}>Somente leitura</StatusBadge>}
    >
      <ResourceView
        resource={inventory}
        loading="Lendo os servidores MCP…"
        fallbackError="Não foi possível ler os servidores MCP."
        skeleton={<SkeletonList label="Lendo os servidores MCP…" metrics={3} rows={3} />}
      >
        {(value) => <McpBody inventory={value} />}
      </ResourceView>
    </PageSection>
  );
}

function McpBody({ inventory }: { inventory: McpInventory }) {
  if (!inventory.present) {
    return (
      <EmptyPanel icon={<FileIcon />} title="Nenhum servidor MCP declarado" compact>
        Este projeto não tem .mcp.json: nenhum servidor MCP declarado.
      </EmptyPanel>
    );
  }
  if (!inventory.readable) {
    return (
      <InlineNotice tone="warning">
        O .mcp.json existe, mas não é um JSON válido, então os servidores não puderam ser listados. Corrija o arquivo e
        leia de novo.
      </InlineNotice>
    );
  }
  if (inventory.servers.length === 0) {
    return (
      <EmptyPanel icon={<ServerIcon />} title="Nenhum servidor MCP declarado" compact>
        O .mcp.json não declara nenhum servidor.
      </EmptyPanel>
    );
  }

  return (
    <div className={styles.body}>
      <McpMetrics servers={inventory.servers} />
      <p className={styles.notice}>
        <ShieldCheckIcon sx={{ fontSize: 16 }} aria-hidden="true" />
        <span>
          O Spock Studio só lê o <span className={styles.mono}>.mcp.json</span>: não o grava e nunca mostra valores de
          variáveis, argumentos ou cabeçalhos. Servidores da sua conta pessoal não aparecem aqui.
        </span>
      </p>
      <ul className={styles.grid} aria-label="Servidores MCP">
        {inventory.servers.map((server) => (
          <McpServerCard key={server.name} server={server} />
        ))}
      </ul>
    </div>
  );
}

function McpMetrics({ servers }: { servers: McpInventory['servers'] }) {
  const summary = summarizeMcp(servers);
  const exposed = summary.withLiteralSecrets > 0;

  return (
    <MetricGrid aria-label="Resumo dos servidores MCP" density="compact">
      <MetricItem
        label="Servidores"
        value={summary.total}
        hint={reachBreakdown(summary)}
        icon={<ServerIcon fontSize="inherit" />}
      />
      <MetricItem
        label="Credenciais no arquivo"
        value={summary.withLiteralSecrets}
        hint={
          exposed
            ? `${summary.withLiteralSecrets === 1 ? 'servidor com' : 'servidores com'} credencial escrita no arquivo`
            : 'nenhuma credencial escrita no arquivo'
        }
        tone={exposed ? 'warning' : 'success'}
        icon={exposed ? <ShieldWarningIcon fontSize="inherit" /> : <ShieldCheckIcon fontSize="inherit" />}
      />
      <MetricItem
        label="Origem"
        value={<span className={styles.mono}>.mcp.json</span>}
        hint="Arquivo do projeto, só leitura"
        icon={<FileIcon fontSize="inherit" />}
      />
    </MetricGrid>
  );
}
