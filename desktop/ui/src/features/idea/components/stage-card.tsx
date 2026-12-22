import { Disclosure, InlineNotice, PageSection, StatusChip } from '@/shared/components';
import type { IdeaDraft, IdeaStage } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';

import { brandError, savedTheme, themeProposals, type ThemeForm } from '../domain/theme-choice';
import { ArtifactView } from './artifact-view';
import styles from './stage.module.scss';
import { ThemeChoice } from './theme-choice';

export const STAGE_LABELS: Record<IdeaStage, string> = {
  specification: 'Especificação',
  architecture: 'Arquitetura',
  backlog: 'Backlog'
};

interface StageCardProps {
  index: number;
  draft: IdeaDraft;
  approved: boolean;
  /** Só aprova depois da etapa anterior: no modo Sessão as três chegam juntas. */
  canApprove?: boolean;
  /** No modo Sessão, quem escreveu foi o agente da pessoa: sem tentativas nem tokens do Spock, e refazer é ler de novo. */
  bySession?: boolean;
  busy: boolean;
  /** O tema que a pessoa escolheu nesta tela (só a etapa de arquitetura o usa). */
  theme?: ThemeForm | null;
  onThemeChange?: (theme: ThemeForm) => void;
  onApprove: () => void;
  onRetry: () => void;
}

export function StageCard({
  index,
  draft,
  approved,
  canApprove = true,
  bySession = false,
  busy,
  theme = null,
  onThemeChange,
  onApprove,
  onRetry
}: StageCardProps) {
  const chip: { tone: 'success' | 'info' | 'danger'; label: string } = approved
    ? { tone: 'success', label: 'Aprovada' }
    : draft.valid
      ? { tone: 'info', label: 'Passou nas verificações' }
      : { tone: 'danger', label: 'Não passou' };

  const proposals = draft.stage === 'architecture' && draft.artifact ? themeProposals(draft.artifact) : [];
  const chosen = theme ?? (draft.artifact ? savedTheme(draft.artifact) : null);
  // Sem a escolha (ou com cor de marca mal escrita), o motor recusaria a gravação: a aprovação espera aqui.
  const themeMissing = proposals.length > 0 && (chosen === null || brandError(chosen.brand) !== null);

  return (
    <PageSection
      className={styles.card}
      title={`${index}. ${STAGE_LABELS[draft.stage]}`}
      action={<StatusChip tone={chip.tone}>{chip.label}</StatusChip>}
    >
      <p className={styles.meta}>
        {bySession
          ? 'Escrita pelo agente da sua sessão, sem chamada de modelo do Spock.'
          : `${draft.attempts === 1 ? 'Gerada em 1 tentativa' : `Gerada em ${draft.attempts} tentativas`}, ${(
              draft.inputTokens + draft.outputTokens
            ).toLocaleString('pt-BR')} tokens.`}
      </p>
      <ChecksSummary checks={draft.checks} />
      {draft.valid ? null : bySession ? (
        <InlineNotice tone="warning" title="O agente não acertou esta etapa">
          Peça ao agente para corrigir o arquivo com spock_project_design_check e leia de novo.
        </InlineNotice>
      ) : (
        <InlineNotice tone="warning" title="O modelo não acertou esta etapa">
          Mesmo depois de receber o que faltava, a resposta não passou em todas as verificações. Gere de novo; se
          insistir, detalhe mais a ideia.
        </InlineNotice>
      )}
      {draft.artifact ? <ArtifactView stage={draft.stage} artifact={draft.artifact} /> : null}
      {proposals.length > 0 ? (
        <ThemeChoice
          proposals={proposals}
          value={chosen}
          disabled={busy || approved}
          onChange={(next) => onThemeChange?.(next)}
        />
      ) : null}
      {themeMissing && !approved && draft.valid ? (
        <p className={styles.meta}>Escolha o tema para aprovar a arquitetura.</p>
      ) : null}
      {approved ? null : (
        <div className={styles.actions}>
          <Button type="button" variant="outlined" color="inherit" disabled={busy} onClick={onRetry}>
            {bySession ? 'Ler de novo' : 'Gerar de novo'}
          </Button>
          {draft.valid ? (
            <Button
              type="button"
              variant="contained"
              disabled={busy || !canApprove || themeMissing}
              onClick={onApprove}
            >
              Aprovar e seguir
            </Button>
          ) : null}
        </div>
      )}
    </PageSection>
  );
}

/** Uma linha com o resultado e, por baixo, cada verificação: aberta só quando alguma falhou. */
function ChecksSummary({ checks }: { checks: IdeaDraft['checks'] }) {
  const failed = checks.filter((check) => !check.passed).length;
  const summary =
    failed === 0
      ? `${checks.length} ${checks.length === 1 ? 'verificação' : 'verificações'} do motor, todas passaram`
      : `${failed} de ${checks.length} verificações do motor falharam`;

  return (
    <Disclosure key={failed === 0 ? 'ok' : 'falhou'} summary={summary} defaultOpen={failed > 0}>
      <ul className={styles.checkList} aria-label="Verificações do motor">
        {checks.map((check) => (
          <li key={check.id} className={styles.check}>
            <span className={check.passed ? styles.passed : styles.failed} aria-hidden="true">
              {check.passed ? '✓' : '✕'}
            </span>
            <span className={styles.checkText}>
              {check.passed ? 'Passou' : 'Falhou'}: {check.label}
              {check.detail ? ` (${check.detail})` : ''}
            </span>
          </li>
        ))}
      </ul>
    </Disclosure>
  );
}
