import { useCopyToClipboard } from '@/shared/hooks';
import type { RunDetail, RunItem } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';

import { formatRunReport } from '../../domain/run-failure';
import styles from '../../runs-page.module.scss';

/** O texto para o suporte, que a pessoa cola onde precisar; nada sai do computador sozinho. */
export function CopyRunReport({ run, detail }: { run: RunItem; detail: RunDetail | null }) {
  const { state, copy } = useCopyToClipboard({ resetAfterMs: 4000 });

  return (
    <div className={styles.reportRow}>
      <Button type="button" variant="outlined" size="small" onClick={() => void copy(formatRunReport(run, detail))}>
        Copiar relatório
      </Button>
      <span className={styles.meta} role="status">
        {state === 'copied' ? 'Relatório copiado. Não inclui nome do projeto, pedido nem credencial.' : null}
        {state === 'failed' ? 'Não foi possível copiar. Selecione o motivo e copie à mão.' : null}
      </span>
    </div>
  );
}
