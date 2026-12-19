import { AppIcon, EmptyPanel, PageSection } from '@/shared/components';
import { executionPath, pathTo } from '@/shared/routing';
import type { RunSummary } from '@/shared/schema';
import { formatRecentDateTime, runKindLabel } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { Link, useNavigate } from 'react-router';

import { runRowText } from '../../domain/run-labels';
import styles from '../../project-page.module.scss';

function formatRunDate(startedAt: string): string {
  const ms = Date.parse(startedAt);
  return Number.isNaN(ms) ? startedAt : formatRecentDateTime(ms);
}

export function RunsSection({ runs }: { runs: RunSummary[] }) {
  const navigate = useNavigate();

  return (
    <PageSection variant="panel" title="Execuções" description="Pedidos e configurações recentes deste projeto.">
      {runs.length === 0 ? (
        <EmptyPanel
          compact
          icon={<AppIcon name="run" size="lg" />}
          title="Nenhuma execução ainda"
          actions={
            <Button
              type="button"
              variant="contained"
              size="small"
              onClick={() => navigate(pathTo('engineeringRequest'))}
            >
              Iniciar um pedido
            </Button>
          }
        >
          Peça uma mudança ou configure o projeto: o acompanhamento aparece aqui.
        </EmptyPanel>
      ) : (
        <ul className={styles.rows} aria-label="Execuções">
          {runs.map((run) => (
            <li key={run.runId} className={styles.row}>
              <span>
                <Link to={executionPath(run.runId)} className={styles.rowTitle}>
                  {runKindLabel(run.kind)}
                </Link>
                <span className={styles.meta}> · {runRowText(run)}</span>
              </span>
              <span className={styles.end}>{formatRunDate(run.startedAt)}</span>
            </li>
          ))}
        </ul>
      )}
    </PageSection>
  );
}
