import { MetricGrid, MetricItem } from '@/shared/components';
import type { SecurityReport } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { FileIcon, SeverityErrorIcon, SeverityWarningIcon, TimeOClockIcon } from '@mariliz/ui-kit';

import { ALL, summarize, type FindingView } from '../domain/finding-view';

interface SecuritySummaryProps {
  report: SecurityReport;
  severity: FindingView['severity'];
  onSeverity: (severity: FindingView['severity']) => void;
}

const plural = (value: number, one: string, many: string) => `${value} ${value === 1 ? one : many}`;

/** O tamanho do problema numa linha. Os números de gravidade são filtros: clicar mostra só o que eles contam. */
export function SecuritySummary({ report, severity, onSeverity }: SecuritySummaryProps) {
  const summary = summarize(report.findings);
  const toggle = (value: 'high' | 'medium') => onSeverity(severity === value ? ALL : value);

  return (
    <MetricGrid aria-label="Resumo da varredura" density="compact">
      <MetricItem
        label="Achados"
        icon={<FileIcon fontSize="inherit" />}
        iconTone="info"
        value={summary.total}
        hint={`${summary.fixable} o Spock corrige`}
        onSelect={() => onSeverity(ALL)}
        selected={severity === ALL}
        actionLabel="Mostrar todos os achados"
      />
      <MetricItem
        label="Graves"
        icon={<SeverityErrorIcon fontSize="inherit" />}
        value={summary.high}
        tone={summary.high > 0 ? 'danger' : 'neutral'}
        iconTone={summary.high > 0 ? 'danger' : 'info'}
        onSelect={() => toggle('high')}
        selected={severity === 'high'}
        actionLabel={severity === 'high' ? 'Voltar a mostrar todos' : 'Mostrar só os graves'}
      />
      <MetricItem
        label="Atenção"
        icon={<SeverityWarningIcon fontSize="inherit" />}
        value={summary.medium}
        tone={summary.medium > 0 ? 'warning' : 'neutral'}
        iconTone={summary.medium > 0 ? 'warning' : 'info'}
        onSelect={() => toggle('medium')}
        selected={severity === 'medium'}
        actionLabel={severity === 'medium' ? 'Voltar a mostrar todos' : 'Mostrar só os de atenção'}
      />
      <MetricItem
        label="Arquivos afetados"
        icon={<FileIcon fontSize="inherit" />}
        iconTone="info"
        value={summary.files}
        hint={`de ${plural(report.filesScanned, 'lido', 'lidos')}`}
      />
      <MetricItem
        label="Última varredura"
        icon={<TimeOClockIcon fontSize="inherit" />}
        value={<time dateTime={report.scannedAt}>{formatEngineDate(report.scannedAt)}</time>}
        hint={report.truncated ? 'Parte do projeto ficou de fora' : 'O projeto inteiro foi lido'}
        tone={report.truncated ? 'warning' : 'neutral'}
        iconTone={report.truncated ? 'warning' : 'info'}
      />
    </MetricGrid>
  );
}
