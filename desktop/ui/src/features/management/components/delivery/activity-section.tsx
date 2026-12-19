import { Disclosure, EmptyState, MetricGrid, MetricItem, PageSection } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { ProjectIntegration } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useNavigate } from 'react-router';

import { summarizeActivity } from '../../domain/activity-summary';
import styles from '../../management.module.scss';

/** Só conta o que foi sincronizado: fonte sem sincronização não entra como zero atividade. */
export function ActivitySection({ integrations }: { integrations: ProjectIntegration[] }) {
  const navigate = useNavigate();
  const summary = summarizeActivity(integrations);

  return (
    <PageSection title="Atividades">
      {summary.total === 0 ? (
        <EmptyState
          action={
            <Button type="button" variant="contained" onClick={() => navigate(pathTo('integrations'))}>
              Sincronizar em Conexões
            </Button>
          }
        >
          Não há dados de atividades: as fontes vinculadas ainda não trouxeram nenhum item.
        </EmptyState>
      ) : (
        <>
          <MetricGrid aria-label="Atividades por categoria" density="compact">
            {summary.byCategory.map((entry) => (
              <MetricItem key={entry.category} label={entry.label} value={entry.count} />
            ))}
          </MetricGrid>
          {summary.oldestReadAt ? (
            <p className={styles.muted}>Leitura mais antiga: {formatEngineDate(summary.oldestReadAt)}.</p>
          ) : null}
          <Disclosure className={styles.method} summary="Como as atividades são contadas">
            <p>
              É a contagem do que foi sincronizado. No GitHub, issue aberta conta como a fazer e pull request aberto
              como em andamento; no Jira vale a categoria do status.
            </p>
          </Disclosure>
        </>
      )}
    </PageSection>
  );
}
