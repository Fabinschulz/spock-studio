import type { EngineClient } from '@/shared/api';
import { PageSection, ResourceView, StatusChip } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useCallback } from 'react';

import { ideToolRows } from '../../domain/ide-tool-rows';
import styles from '../../project-page.module.scss';
import { readIdeDiagnostics } from '../../service/project-api';

/** As ferramentas de IA que chamam o Spock, com a última consulta de cada uma; a lista é a que o motor lê do registro de auditoria. */
export function IdeToolsSection({ client, projectId }: { client: EngineClient; projectId: string }) {
  const load = useCallback(() => readIdeDiagnostics(client, projectId), [client, projectId]);
  const diagnostics = useAsyncResource(load);

  return (
    <PageSection
      variant="panel"
      title="Spock nas ferramentas de IA"
      description="O que cada ferramenta consultou do Spock neste projeto, lido do registro de auditoria."
      action={
        <Button type="button" variant="outlined" href={pathTo('agentsIde')}>
          Conectar uma ferramenta
        </Button>
      }
    >
      <ResourceView
        resource={diagnostics}
        loading="Lendo as ferramentas de IA…"
        fallbackError="Não foi possível ler o uso do Spock nas ferramentas de IA."
      >
        {(value) => (
          <>
            <ul className={styles.rows} aria-label="Ferramentas de IA">
              {ideToolRows(value).map((row) => (
                <li key={row.id} className={styles.row}>
                  <span>
                    <span className={styles.rowTitle}>{row.name}</span>
                    <span className={styles.meta}> · {row.lastQuery}</span>
                    {row.divergences.length > 0 ? (
                      <ul className={styles.plainList} aria-label={`Divergências de ${row.name}`}>
                        {row.divergences.map((message) => (
                          <li key={message} className={styles.warning}>
                            {message}
                          </li>
                        ))}
                      </ul>
                    ) : null}
                  </span>
                  <StatusChip tone={row.configured ? 'success' : 'neutral'}>
                    {row.configured ? 'Conectada' : 'Não configurada'}
                  </StatusChip>
                </li>
              ))}
            </ul>
            {value.limitations.length > 0 ? (
              <ul className={styles.plainList} aria-label="Limites desta leitura">
                {value.limitations.map((limitation) => (
                  <li key={limitation} className={styles.meta}>
                    {limitation}
                  </li>
                ))}
              </ul>
            ) : null}
          </>
        )}
      </ResourceView>
    </PageSection>
  );
}
