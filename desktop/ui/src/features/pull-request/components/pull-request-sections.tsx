import { openExternalLink } from '@/shared/api';
import { DiffView, Disclosure, EmptyState, InlineNotice, LinkButton, StatusChip } from '@/shared/components/ui';
import type {
  InspectedCheck,
  InspectedComment,
  InspectedCommit,
  InspectedFile,
  PullRequestInspection
} from '@/shared/schema';

import {
  checkOutcome,
  fileStatusLabel,
  formatWhen,
  gapTitle,
  groupComments,
  patchNote,
  reviewLabel,
  safeHref
} from '../domain/labels';
import styles from './pull-request-panel.module.scss';

/** O texto é de terceiros: vai como texto puro, com as quebras de linha, e nunca como marcação. */
function Text({ children }: { children: string }) {
  return <p className={styles.text}>{children}</p>;
}

export function GapNotices({ pullRequest }: { pullRequest: PullRequestInspection }) {
  if (pullRequest.gaps.length === 0 && pullRequest.limitations.length === 0) return null;
  return (
    <div className={styles.notices}>
      {pullRequest.gaps.map((gap, index) => (
        <InlineNotice key={`${gap.section}:${gap.code}:${index}`} tone="warning" title={gapTitle(gap)}>
          {gap.message}
        </InlineNotice>
      ))}
      {pullRequest.limitations.length > 0 ? (
        <InlineNotice tone="info" title="Lido só em parte">
          <ul className={styles.plain}>
            {pullRequest.limitations.map((limitation) => (
              <li key={limitation}>{limitation}</li>
            ))}
          </ul>
        </InlineNotice>
      ) : null}
    </div>
  );
}

export function CommitsSection({ commits, total }: { commits: readonly InspectedCommit[]; total: number }) {
  if (commits.length === 0) return <EmptyState>Este pull request não tem commits.</EmptyState>;
  return (
    <>
      <ul className={styles.rows}>
        {commits.map((commit) => (
          <li key={commit.sha}>
            <div className={styles.line}>
              <span>{commit.message}</span>
              <span className={styles.mono}>{commit.sha.slice(0, 7)}</span>
            </div>
            <p className={styles.meta}>{[commit.author, formatWhen(commit.date)].filter(Boolean).join(' · ')}</p>
          </li>
        ))}
      </ul>
      {total > commits.length ? (
        <p className={styles.meta}>
          Mostrando {commits.length} de {total} commits.
        </p>
      ) : null}
    </>
  );
}

function FileRow({ file, comments }: { file: InspectedFile; comments: readonly InspectedComment[] }) {
  const note = patchNote(file);
  const name = file.previousPath ? `${file.previousPath} → ${file.path}` : file.path;
  return (
    <li>
      <div className={styles.line}>
        <span className={styles.mono}>{name}</span>
        <span className={styles.chips}>
          <StatusChip>{fileStatusLabel(file.status)}</StatusChip>
          <span className={styles.added}>+{file.additions}</span>
          <span className={styles.removed}>−{file.deletions}</span>
        </span>
      </div>
      {file.patch ? (
        <Disclosure
          summary={comments.length > 0 ? `Ver diferenças (${comments.length} comentários)` : 'Ver diferenças'}
        >
          <DiffView diff={file.patch} label={`Diferenças em ${file.path}`} />
        </Disclosure>
      ) : null}
      {note ? <p className={styles.meta}>{note}</p> : null}
    </li>
  );
}

export function FilesSection({
  files,
  total,
  comments
}: {
  files: readonly InspectedFile[];
  total: number;
  comments: readonly InspectedComment[];
}) {
  if (files.length === 0) return <EmptyState>Este pull request não mudou nenhum arquivo.</EmptyState>;
  return (
    <>
      <ul className={styles.rows}>
        {files.map((file) => (
          <FileRow key={file.path} file={file} comments={comments.filter((comment) => comment.path === file.path)} />
        ))}
      </ul>
      {total > files.length ? (
        <p className={styles.meta}>
          Mostrando {files.length} de {total} arquivos.
        </p>
      ) : null}
    </>
  );
}

export function ChecksSection({ checks, total }: { checks: readonly InspectedCheck[]; total: number }) {
  if (checks.length === 0) return <EmptyState>Nenhum check rodou neste pull request.</EmptyState>;
  return (
    <>
      <ul className={styles.rows}>
        {checks.map((check) => {
          const outcome = checkOutcome(check);
          const href = safeHref(check.url);
          return (
            <li key={`${check.name}:${check.completedAt ?? check.status}`}>
              <div className={styles.line}>
                <span>{check.name}</span>
                <StatusChip tone={outcome.tone}>{outcome.label}</StatusChip>
              </div>
              {href ? (
                <LinkButton onClick={() => void openExternalLink(href)}>Ver o check no provedor</LinkButton>
              ) : null}
            </li>
          );
        })}
      </ul>
      {total > checks.length ? (
        <p className={styles.meta}>
          Mostrando {checks.length} de {total} checks.
        </p>
      ) : null}
    </>
  );
}

function CommentItem({ comment }: { comment: InspectedComment }) {
  const where = comment.path ? `${comment.path}${comment.line ? `:${comment.line}` : ''}` : null;
  return (
    <li>
      <div className={styles.line}>
        <span className={styles.name}>{comment.author ?? 'Autor desconhecido'}</span>
        <span className={styles.chips}>
          {comment.reviewState ? (
            <StatusChip tone={reviewLabel(comment.reviewState).tone}>
              {reviewLabel(comment.reviewState).label}
            </StatusChip>
          ) : null}
          {comment.outdated ? <StatusChip tone="warning">Trecho já mudou</StatusChip> : null}
        </span>
      </div>
      <p className={styles.meta}>{[where, formatWhen(comment.createdAt)].filter(Boolean).join(' · ')}</p>
      <Text>{comment.body}</Text>
      {comment.truncated ? <p className={styles.meta}>Comentário cortado no limite do Spock.</p> : null}
    </li>
  );
}

export function ReviewsSection({ pullRequest }: { pullRequest: PullRequestInspection }) {
  const { reviews, requestedReviewers } = pullRequest;
  if (reviews.length === 0 && requestedReviewers.length === 0) {
    return <EmptyState>Ninguém revisou este pull request ainda.</EmptyState>;
  }
  return (
    <ul className={styles.rows}>
      {reviews.map((review) => {
        const label = reviewLabel(review.state);
        return (
          <li key={`${review.reviewer}:${review.submittedAt ?? review.state}`}>
            <div className={styles.line}>
              <span className={styles.name}>{review.reviewer}</span>
              <StatusChip tone={label.tone}>{label.label}</StatusChip>
            </div>
            <p className={styles.meta}>{formatWhen(review.submittedAt)}</p>
          </li>
        );
      })}
      {requestedReviewers.length > 0 ? (
        <li>
          <p className={styles.meta}>Revisão pedida a: {requestedReviewers.join(', ')}</p>
        </li>
      ) : null}
    </ul>
  );
}

export function CommentsSection({ comments }: { comments: readonly InspectedComment[] }) {
  if (comments.length === 0) return <EmptyState>Nenhum comentário neste pull request.</EmptyState>;
  const { inline, conversation } = groupComments(comments);
  return (
    <div className={styles.comments}>
      {inline.map((group) => (
        <section key={group.path} aria-label={`Comentários em ${group.path}`}>
          <p className={styles.mono}>{group.path}</p>
          <ul className={styles.rows}>
            {group.comments.map((comment) => (
              <CommentItem key={comment.id} comment={comment} />
            ))}
          </ul>
        </section>
      ))}
      {conversation.length > 0 ? (
        <section aria-label="Conversa do pull request">
          <ul className={styles.rows}>
            {conversation.map((comment) => (
              <CommentItem key={comment.id} comment={comment} />
            ))}
          </ul>
        </section>
      ) : null}
    </div>
  );
}
