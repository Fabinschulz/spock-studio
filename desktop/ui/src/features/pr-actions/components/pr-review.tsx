import { InlineNotice, StatusChip } from '@/shared/components/ui';
import type { PrProposal } from '@/shared/schema';

import { PRECONDITION_MARK } from '../domain/labels';
import styles from './pr-actions.module.scss';

function untilText(expiresAt: string | null): string | null {
  if (!expiresAt) return null;
  const date = new Date(expiresAt);
  if (Number.isNaN(date.getTime())) return null;
  return date.toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' });
}

/** As pré-condições com o motivo de cada uma: pendente tem saída (esperar, atualizar), bloqueada não muda sozinha. */
export function PreconditionList({ items }: { items: PrProposal['preconditions'] }) {
  return (
    <ul className={styles.preconditions} aria-label="Pré-condições">
      {items.map((item) => {
        const mark = PRECONDITION_MARK[item.status];
        return (
          <li key={item.id}>
            <StatusChip tone={mark.tone}>{mark.label}</StatusChip>
            <span>
              <strong>{item.label}.</strong> {item.detail}
            </span>
          </li>
        );
      })}
    </ul>
  );
}

function MergeSummary({ summary }: { summary: NonNullable<PrProposal['mergeSummary']> }) {
  const { checks } = summary;
  return (
    <dl className={styles.facts} aria-label="Resumo do merge">
      <div>
        <dt>Vai para</dt>
        <dd className={styles.mono}>{summary.base}</dd>
      </div>
      <div>
        <dt>Vem de</dt>
        <dd className={styles.mono}>
          {summary.head} ({summary.headSha.slice(0, 7)})
        </dd>
      </div>
      <div>
        <dt>Método</dt>
        <dd>{summary.method}</dd>
      </div>
      <div>
        <dt>Estado</dt>
        <dd>{summary.mergeableState}</dd>
      </div>
      <div>
        <dt>Checks</dt>
        <dd>
          {checks.read
            ? `${checks.passed} passaram, ${checks.failed} falharam, ${checks.pending} pendentes (de ${checks.total})`
            : 'Não consegui ler os checks'}
        </dd>
      </div>
      <div>
        <dt>Aprovações</dt>
        <dd>{summary.approvals.length > 0 ? summary.approvals.join(', ') : 'Nenhuma'}</dd>
      </div>
      {summary.changesRequested.length > 0 ? (
        <div>
          <dt>Pedem alterações</dt>
          <dd>{summary.changesRequested.join(', ')}</dd>
        </div>
      ) : null}
    </dl>
  );
}

/**
 * Tudo o que o motor vai fazer, como ele devolveu: o repositório, o pull request, o texto exato que seguirá ao provedor, as pré-condições e o efeito.
 * Nada aqui é recalculado na tela, para que o que a pessoa lê seja o que a confirmação autoriza.
 */
export function ProposalReview({ proposal }: { proposal: PrProposal }) {
  const { target, content } = proposal;
  const until = untilText(proposal.expiresAt);
  const hasContent = content.title !== null || (content.text !== null && content.text !== '');

  return (
    <div className={styles.review}>
      {proposal.generated ? (
        <InlineNotice tone="info">
          Rascunho montado pelo Spock a partir da tarefa e das evidências do ciclo. Leia e edite antes de criar.
        </InlineNotice>
      ) : null}

      <dl className={styles.facts} aria-label="Onde será feito">
        <div>
          <dt>Repositório</dt>
          <dd className={styles.mono}>{proposal.repository}</dd>
        </div>
        <div>
          <dt>Pull request</dt>
          <dd>{target.number === null ? 'Novo' : `#${target.number}`}</dd>
        </div>
        {target.head && target.base ? (
          <div>
            <dt>Branches</dt>
            <dd className={styles.mono}>
              {target.head} → {target.base}
            </dd>
          </div>
        ) : null}
      </dl>

      <section aria-label="O que será enviado" className={styles.sent}>
        <h4 className={styles.sectionTitle}>O que será enviado ao provedor</h4>
        {hasContent ? (
          <>
            {content.title !== null ? <p className={styles.sentTitle}>{content.title}</p> : null}
            {content.text !== null && content.text !== '' ? (
              <p className={styles.text} data-testid="pr-sent-text">
                {content.text}
              </p>
            ) : null}
            {proposal.action === 'create' ? (
              <p className={styles.meta}>
                {content.draft ? 'Será criado como rascunho.' : 'Será criado pronto para revisão.'}
              </p>
            ) : null}
          </>
        ) : (
          <p className={styles.meta}>Nenhum texto é enviado: só esta ação.</p>
        )}
      </section>

      {proposal.mergeSummary ? <MergeSummary summary={proposal.mergeSummary} /> : null}

      <section aria-label="Pré-condições" className={styles.sent}>
        <h4 className={styles.sectionTitle}>Pré-condições</h4>
        <PreconditionList items={proposal.preconditions} />
      </section>

      <p className={styles.effect}>{proposal.effect}</p>
      <p className={styles.distinction}>{proposal.distinction}</p>
      {until ? <p className={styles.meta}>Esta confirmação vale até {until} e só pode ser usada uma vez.</p> : null}
    </div>
  );
}
