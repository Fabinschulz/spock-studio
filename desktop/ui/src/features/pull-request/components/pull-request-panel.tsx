import { errorMessage, openExternalLink, type EngineClient } from '@/shared/api';
import { Button } from '@mariliz/ui-kit';
import { ErrorState, InlineNotice, LinkButton, SkeletonList, StatusChip, SurfaceCard } from '@/shared/components/ui';
import type { PullRequestView } from '@/shared/schema';
import { useId, type ReactNode } from 'react';

import { formatWhen, safeHref, stateChip } from '../domain/labels';
import { usePullRequest } from '../hooks/use-pull-request';
import {
  ChecksSection,
  CommentsSection,
  CommitsSection,
  FilesSection,
  GapNotices,
  ReviewsSection
} from './pull-request-sections';
import styles from './pull-request-panel.module.scss';

interface PullRequestPanelProps {
  client: EngineClient;
  projectId: string;
  /** O número do pull request no provedor. */
  number: string;
  integrationId?: string;
  /** A tarefa que o pull request deveria atender: o painel só a mostra ligada se a branch ou a chave comprovarem. */
  taskKey?: string | null;
  branch?: string | null;
  onClose?: () => void;
}

/**
 * O pull request como o Spock o leu agora no provedor: commits, arquivos com diff, checks, revisões e comentários. É só leitura:
 * o painel não comenta, não aprova e não mescla, e tudo que o provedor escreveu aparece como texto puro.
 */
export function PullRequestPanel({
  client,
  projectId,
  number,
  integrationId,
  taskKey,
  branch,
  onClose
}: PullRequestPanelProps) {
  const titleId = useId();
  const resource = usePullRequest(client, { projectId, number, integrationId, key: taskKey, branch });

  return (
    <SurfaceCard as="section" aria-labelledby={titleId} className={styles.panel}>
      <header className={styles.header}>
        <h2 id={titleId} className={styles.title}>
          Pull request {`#${number}`} no Spock
        </h2>
        <span className={styles.chips}>
          {resource.status === 'ready' ? (
            <Button variant="outlined" size="small" onClick={resource.reload} disabled={resource.refreshing}>
              {resource.refreshing ? 'Lendo…' : 'Ler de novo'}
            </Button>
          ) : null}
          {onClose ? (
            <Button variant="text" size="small" onClick={onClose}>
              Fechar
            </Button>
          ) : null}
        </span>
      </header>

      {resource.status === 'loading' ? <SkeletonList label="Lendo o pull request no provedor…" /> : null}
      {resource.status === 'error' ? (
        <ErrorState onRetry={resource.reload}>
          {errorMessage(resource.error, 'Não consegui ler o pull request no provedor.')}
        </ErrorState>
      ) : null}
      {resource.status === 'ready' ? <PullRequestBody view={resource.value} /> : null}
    </SurfaceCard>
  );
}

function PullRequestBody({ view }: { view: PullRequestView }) {
  const { pullRequest, tickets } = view;
  const state = stateChip(pullRequest.state);
  const href = safeHref(pullRequest.url);
  const comments = pullRequest.comments ?? [];

  return (
    <div className={styles.body}>
      <div className={styles.summary}>
        <p className={styles.prTitle}>{pullRequest.title}</p>
        <p className={styles.meta}>
          {pullRequest.repository} · #{pullRequest.number} · {pullRequest.author ?? 'autor desconhecido'}
        </p>
        <p className={styles.chips}>
          <StatusChip tone={state.tone}>{state.label}</StatusChip>
          <span className={styles.mono}>
            {pullRequest.headBranch} → {pullRequest.baseBranch}
          </span>
        </p>
        <p className={styles.meta}>
          {pullRequest.changedFiles} arquivos · <span className={styles.added}>+{pullRequest.additions}</span>{' '}
          <span className={styles.removed}>−{pullRequest.deletions}</span> · {pullRequest.commitsTotal} commits
          {pullRequest.mergeableState ? ` · estado de mesclagem: ${pullRequest.mergeableState}` : ''}
        </p>
        <p className={styles.meta}>Lido no provedor em {formatWhen(view.readAt) ?? view.readAt}.</p>
        {href ? <LinkButton onClick={() => void openExternalLink(href)}>Abrir no provedor</LinkButton> : null}
        {pullRequest.body ? (
          <>
            <p className={styles.text}>{pullRequest.body}</p>
            {pullRequest.bodyTruncated ? <p className={styles.meta}>Descrição cortada no limite do Spock.</p> : null}
          </>
        ) : null}
      </div>

      <InlineNotice tone="info">
        O Spock só lê este pull request. Aprovar a avaliação do Spock não aprova o pull request nem o mescla: isso é com
        a pessoa, no provedor.
      </InlineNotice>

      <GapNotices pullRequest={pullRequest} />

      <Section title="Tarefa ligada">
        {tickets.length === 0 ? (
          <p className={styles.meta}>Nenhuma tarefa comprovada pela branch ou pela chave deste pull request.</p>
        ) : (
          <ul className={styles.rows}>
            {tickets.map((ticket) => (
              <li key={ticket.key}>
                <div className={styles.line}>
                  <span>
                    <span className={styles.mono}>{ticket.key}</span>
                    {ticket.title ? ` ${ticket.title}` : ''}
                  </span>
                  {ticket.status ? <StatusChip>{ticket.status}</StatusChip> : null}
                </div>
                <p className={styles.meta}>
                  {ticket.matchedBy === 'branch'
                    ? 'Comprovada pela branch.'
                    : 'Comprovada pelo título do pull request.'}
                  {ticket.synced ? '' : ' A tarefa ainda não foi sincronizada no Spock.'}
                </p>
              </li>
            ))}
          </ul>
        )}
      </Section>

      {pullRequest.commits ? (
        <Section title="Commits">
          <CommitsSection commits={pullRequest.commits} total={pullRequest.commitsTotal} />
        </Section>
      ) : null}
      {pullRequest.files ? (
        <Section title="Arquivos">
          <FilesSection files={pullRequest.files} total={pullRequest.changedFiles} comments={comments} />
        </Section>
      ) : null}
      {pullRequest.checks ? (
        <Section title="Checks">
          <ChecksSection checks={pullRequest.checks} total={pullRequest.checksTotal} />
        </Section>
      ) : null}
      <Section title="Revisões">
        <ReviewsSection pullRequest={pullRequest} />
      </Section>
      {pullRequest.comments ? (
        <Section title="Comentários">
          <CommentsSection comments={pullRequest.comments} />
        </Section>
      ) : null}
    </div>
  );
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  const id = useId();
  return (
    <section aria-labelledby={id} className={styles.section}>
      <h3 id={id} className={styles.sectionTitle}>
        {title}
      </h3>
      {children}
    </section>
  );
}
