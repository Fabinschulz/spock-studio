import { ConfirmGate, DiffView, StatusChip, SuccessState } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { IacGeneratePlan } from '@/shared/schema';
import { ArrowBackIcon, Button, SaveIcon } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import pageStyles from '../infrastructure-page.module.scss';
import styles from './generate.module.scss';

type ReviewedChange = IacGeneratePlan['changes'][number];

/** O diff de cada arquivo que o motor montou, na ordem dele, com o caminho e se o arquivo é novo ou muda. */
export function ReviewedChanges({ changes }: { changes: ReviewedChange[] }) {
  return (
    <div className={styles.files}>
      {changes.map((change) => (
        <div key={change.path} className={styles.file}>
          <div className={styles.fileHead}>
            <code className={styles.filePath}>{change.path}</code>
            <StatusChip tone={change.op === 'create' ? 'success' : 'warning'}>
              {change.op === 'create' ? 'Arquivo novo' : 'Alterado'}
            </StatusChip>
          </div>
          <DiffView diff={change.diff} label={`Diferenças em ${change.path}`} />
        </div>
      ))}
    </div>
  );
}

interface SaveReviewedFilesProps {
  /** O que vai ser gravado, para o nome da confirmação: "os arquivos do bootstrap". */
  what: string;
  busy: boolean;
  /** Pode gravar: com verificação falhando, só o caminho de volta aparece. */
  canSave?: boolean;
  onSave: () => void;
  onBack: () => void;
  backLabel: string;
}

/** Gravar no projeto passa por uma confirmação que diz o que muda: só arquivos, nada na nuvem. */
export function SaveReviewedFiles({ what, busy, canSave = true, onSave, onBack, backLabel }: SaveReviewedFilesProps) {
  return (
    <ConfirmGate
      label={`Gravar ${what}`}
      confirmLabel="Gravar"
      busy={busy}
      message="Só arquivos vão para o projeto; nada é criado na nuvem agora. A gravação vira uma execução do Spock, que dá para desfazer."
      onConfirm={onSave}
    >
      {(ask) => (
        <div className={pageStyles.actions}>
          {canSave ? (
            <Button type="button" disabled={busy} startIcon={<SaveIcon aria-hidden="true" />} onClick={ask}>
              Gravar no projeto
            </Button>
          ) : null}
          <Button
            type="button"
            variant="outlined"
            disabled={busy}
            startIcon={<ArrowBackIcon aria-hidden="true" />}
            onClick={onBack}
          >
            {backLabel}
          </Button>
        </div>
      )}
    </ConfirmGate>
  );
}

/** A gravação virou uma execução do Spock: é por ela que se desfaz. */
export function SavedFiles({
  runId,
  what,
  next,
  action
}: {
  runId: string;
  what: string;
  next: string;
  /** O que dá para fazer a partir daqui, ao lado da confirmação. */
  action?: ReactNode;
}) {
  return (
    <div className={styles.saved}>
      <SuccessState>
        {what} na execução {runId} (dá para desfazer em Execuções). Próximo passo: {next}
      </SuccessState>
      <div className={pageStyles.actions}>
        <Button type="button" variant="outlined" size="small" href={pathTo('runs')}>
          Ver execuções
        </Button>
      </div>
      {action ? <div className={pageStyles.actions}>{action}</div> : null}
    </div>
  );
}
