import type { EngineClient } from '@/shared/api';
import { InlineNotice, PageSection, ResourceView, StatusChip } from '@/shared/components';
import { useCopyToClipboard } from '@/shared/hooks';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';

import { executionStateLabel, executionTone, shortHash } from '../../domain/labels';
import { useReport } from '../../hooks/use-assessments';
import styles from './report.module.scss';
import commonStyles from '../common/common.module.scss';
import { PublicationPanel } from './publication-panel';

interface ReportPanelProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
}

/**
 * O relatório da última execução, em Markdown, do jeito que o motor o gravou na pasta da avaliação. A tela só o mostra e o
 * copia: nada é refeito aqui, e ler o relatório de novo, depois, não traz a senha de teste, que nunca foi gravada.
 */
export function ReportPanel({ client, projectId, assessmentId }: ReportPanelProps) {
  const resource = useReport(client, projectId, assessmentId);
  const clipboard = useCopyToClipboard({ resetAfterMs: 4000 });

  return (
    <div className={commonStyles.stack}>
      <ResourceView resource={resource} loading="Lendo o relatório…" fallbackError="Não foi possível ler o relatório.">
        {(report) =>
          report ? (
            <>
              <PageSection
                title="Relatório da última execução"
                action={
                  <Button
                    type="button"
                    variant="outlined"
                    size="small"
                    onClick={() => void clipboard.copy(report.markdown)}
                  >
                    Copiar como Markdown
                  </Button>
                }
              >
                <div className={commonStyles.counts}>
                  <StatusChip tone={executionTone(report.state)}>{executionStateLabel(report.state)}</StatusChip>
                  <StatusChip>{`Plano ${shortHash(report.planHash)}`}</StatusChip>
                  {report.finishedAt ? (
                    <StatusChip>{`Terminou ${formatEngineDate(report.finishedAt)}`}</StatusChip>
                  ) : null}
                </div>
                <p className={commonStyles.muted} role="status">
                  {clipboard.state === 'copied'
                    ? 'Relatório copiado.'
                    : clipboard.state === 'failed'
                      ? 'Não foi possível copiar. Selecione o texto da tela e copie à mão.'
                      : ''}
                </p>
                {/* eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex -- região rolável e rotulada: o foco é o que deixa rolar pelo teclado. */}
                <pre className={styles.reportText} role="region" tabIndex={0} aria-label="Texto do relatório">
                  {report.markdown}
                </pre>
              </PageSection>
              <PublicationPanel client={client} projectId={projectId} assessmentId={assessmentId} />
            </>
          ) : (
            <InlineNotice tone="info">
              Ainda não há relatório. Ele é gravado quando a execução termina, inclusive quando é cancelada ou falha.
              Aprove um plano na aba Plano para começar.
            </InlineNotice>
          )
        }
      </ResourceView>
    </div>
  );
}
