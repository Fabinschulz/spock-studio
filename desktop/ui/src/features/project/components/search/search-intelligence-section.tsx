import type { EngineClient } from '@/shared/api';
import { CollapsibleSection, InlineNotice, PageSection, ResourceView } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useState } from 'react';

import { readSearchOverview } from '../../service/search-executions-api';
import { SearchEvalsSection } from './search-evals';
import { SearchExecutionDetail } from './search-execution-detail';
import { SearchExecutionsTable } from './search-executions-table';
import { SearchMetricsGuide } from './search-metrics-guide';
import { SearchSettings } from './search-settings';
import { SearchSummaryView } from './search-summary';
import styles from './search.module.scss';

/**
 * A área Busca: como o Spock procurou no conhecimento do projeto. Mostra só o que o motor gravou de cada busca por texto
 * que passou por ele; as buscas que os fluxos internos fazem direto no índice não entram, e a tela diz isso.
 */
export function SearchIntelligenceSection({ client, projectId }: { client: EngineClient; projectId: string }) {
  const overview = useAsyncResource(
    useCallback(() => readSearchOverview(client, projectId), [client, projectId]),
    { keepPrevious: true }
  );
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const { reload } = overview;

  const cleared = useCallback(() => {
    setSelectedId(null);
    reload();
  }, [reload]);

  return (
    <PageSection
      title="Busca"
      description="Como o Spock procurou no conhecimento deste projeto e o quanto a busca acha o que deveria."
      action={
        <Button type="button" variant="outlined" size="small" onClick={reload}>
          Ler de novo
        </Button>
      }
    >
      <ResourceView
        resource={overview}
        loading="Lendo as buscas guardadas…"
        fallbackError="Não foi possível ler as buscas guardadas."
      >
        {({ summary, executions, preferences }) => (
          <div className={styles.stack}>
            {summary.executions === 0 ? (
              <InlineNotice tone="info" title="Nenhuma busca guardada">
                Quando uma IDE ou o aplicativo procurar no conhecimento deste projeto, a busca aparece aqui com o que
                foi pedido, como foi resolvida e o que foi entregue.
              </InlineNotice>
            ) : (
              <>
                <SearchSummaryView summary={summary} />
                <CollapsibleSection
                  defaultOpen
                  title="Buscas guardadas"
                  count={summary.executions}
                  countLabel="buscas guardadas"
                >
                  <SearchExecutionsTable
                    executions={executions}
                    stored={summary.executions}
                    selectedId={selectedId}
                    onInspect={setSelectedId}
                  />
                  {selectedId ? (
                    <SearchExecutionDetail
                      client={client}
                      projectId={projectId}
                      executionId={selectedId}
                      onClose={() => setSelectedId(null)}
                    />
                  ) : null}
                </CollapsibleSection>
              </>
            )}
            <SearchEvalsSection client={client} projectId={projectId} />
            <SearchMetricsGuide />
            <SearchSettings
              client={client}
              projectId={projectId}
              preferences={preferences}
              stored={summary.executions}
              retention={summary.retention}
              onChanged={reload}
              onCleared={cleared}
            />
          </div>
        )}
      </ResourceView>
    </PageSection>
  );
}
