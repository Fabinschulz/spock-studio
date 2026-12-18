import type { EngineClient } from '@/shared/api';
import { AppIcon, ConfirmGate, DiffView, InlineNotice, StatusBadge, SurfaceCard } from '@/shared/components';
import { useCopyToClipboard } from '@/shared/hooks';
import type { GitIgnorePlan, GitIgnoreResult, GitIgnoreState, GitIgnoreTracked } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useId, useMemo } from 'react';

import { useGitIgnore, type GitIgnoreAction } from '../hooks/use-gitignore';
import { createGitIgnoreApi, type GitIgnoreApi } from '../service/gitignore-api';
import styles from './gitignore-card.module.scss';

const VISIBLE_RULES = 8;

const count = (value: number, one: string, many: string) => `${value} ${value === 1 ? one : many}`;

const KIND_LABEL: Record<GitIgnoreTracked['kind'], string> = {
  generated: 'gerado',
  secret: 'sensível',
  local: 'local'
};

function stateBadge(plan: GitIgnorePlan): {
  tone: 'success' | 'info' | 'warning';
  label: string;
  icon: 'check' | 'file' | 'warning';
} {
  const states: Record<GitIgnoreState, ReturnType<typeof stateBadge>> = {
    ok: { tone: 'success', label: 'Protegido', icon: 'check' },
    create: { tone: 'info', label: 'Será criado', icon: 'file' },
    complement: {
      tone: 'info',
      label: `Será complementado com ${count(plan.added.length, 'regra', 'regras')}`,
      icon: 'file'
    },
    blocked: { tone: 'warning', label: 'Não mexo neste arquivo', icon: 'warning' }
  };
  return states[plan.state];
}

interface GitIgnoreCardProps {
  client: EngineClient;
  projectId: string;
}

/** O `.gitignore` do projeto: o que o Spock completaria, a diferença para aprovar e o que o git já versiona indevidamente. */
export function GitIgnoreCard({ client, projectId }: GitIgnoreCardProps) {
  const api = useMemo(() => createGitIgnoreApi(client), [client]);
  return <GitIgnoreView api={api} projectId={projectId} />;
}

function GitIgnoreView({ api, projectId }: { api: GitIgnoreApi; projectId: string }) {
  const { plan, action, review, close, apply, revert } = useGitIgnore(api, projectId);
  const titleId = useId();

  // Sem resposta do motor o cartão fica discreto: o resto da tela não depende dele.
  if (plan.status === 'loading') return null;
  if (plan.status === 'error') {
    return (
      <p className={styles.quiet} role="status">
        Não foi possível consultar o .gitignore agora.{' '}
        <Button type="button" variant="text" size="small" onClick={plan.reload}>
          Tentar de novo
        </Button>
      </p>
    );
  }

  const value = plan.value;
  const badge = stateBadge(value);
  const busy = action.status === 'applying' || action.status === 'reverting';
  const reviewable = value.change !== null && value.planId !== '';

  return (
    <SurfaceCard as="section" tone="quiet" aria-labelledby={titleId} aria-busy={plan.refreshing || busy}>
      <div className={styles.head}>
        <h3 id={titleId} className={styles.title}>
          .gitignore
        </h3>
        <StatusBadge tone={badge.tone} icon={<AppIcon name={badge.icon} size="inherit" />}>
          {badge.label}
        </StatusBadge>
      </div>
      <p className={styles.note}>{value.message}</p>

      {value.stacks.length > 0 ? (
        <p className={styles.note}>Stacks vistas: {value.stacks.map((stack) => stack.label).join(', ')}.</p>
      ) : null}

      {value.added.length > 0 ? <Rules rules={value.added} /> : null}

      <ActionArea
        action={action}
        plan={value}
        reviewable={reviewable}
        onReview={review}
        onClose={close}
        onApply={() => void apply(value.planId)}
        onRevert={(result) => void revert(result)}
      />

      {value.tracked.length > 0 ? <Tracked plan={value} /> : null}
      {!value.trackedRead ? (
        <p className={styles.quiet}>Não foi possível consultar o git para ver o que já está versionado.</p>
      ) : null}
    </SurfaceCard>
  );
}

function Rules({ rules }: { rules: readonly string[] }) {
  const shown = rules.slice(0, VISIBLE_RULES);
  return (
    <div className={styles.rules}>
      <p className={styles.label}>Regras que entram</p>
      <ul className={styles.ruleList} aria-label="Regras que entram">
        {shown.map((rule) => (
          <li key={rule}>
            <code>{rule}</code>
          </li>
        ))}
      </ul>
      {rules.length > shown.length ? (
        <p className={styles.note}>e mais {count(rules.length - shown.length, 'regra', 'regras')}.</p>
      ) : null}
    </div>
  );
}

interface ActionAreaProps {
  action: GitIgnoreAction;
  plan: GitIgnorePlan;
  reviewable: boolean;
  onReview: () => void;
  onClose: () => void;
  onApply: () => void;
  onRevert: (result: GitIgnoreResult) => void;
}

function ActionArea({ action, plan, reviewable, onReview, onClose, onApply, onRevert }: ActionAreaProps) {
  switch (action.status) {
    case 'applying':
      return (
        <p className={styles.note} role="status">
          Gravando o .gitignore…
        </p>
      );
    case 'reverting':
      return (
        <p className={styles.note} role="status">
          Desfazendo a gravação…
        </p>
      );
    case 'failed':
      return (
        <InlineNotice tone="danger" title="Não foi possível concluir">
          {action.message}
        </InlineNotice>
      );
    case 'reverted':
      return (
        <InlineNotice tone="info" title="Gravação desfeita">
          O .gitignore voltou ao que era antes.
        </InlineNotice>
      );
    case 'applied':
      return (
        <InlineNotice tone="success" title=".gitignore gravado">
          {count(action.result.files.length, 'arquivo gravado', 'arquivos gravados')}. Uma cópia do anterior ficou
          guardada.
          <div className={styles.actions}>
            <ConfirmGate
              label="Desfazer a gravação do .gitignore"
              confirmLabel="Desfazer"
              message="O .gitignore volta ao que era antes."
              onConfirm={() => onRevert(action.result)}
            >
              {(ask) => (
                <Button type="button" variant="outlined" color="inherit" size="small" onClick={ask}>
                  Desfazer
                </Button>
              )}
            </ConfirmGate>
          </div>
        </InlineNotice>
      );
    case 'reviewing':
      return plan.change ? (
        <div className={styles.review}>
          <p className={styles.label}>
            {plan.change.path} · {plan.change.op === 'create' ? 'arquivo novo' : 'alterado'}
          </p>
          <DiffView diff={plan.change.diff} label={`Diferenças em ${plan.change.path}`} />
          <ConfirmGate
            label="Aplicar o .gitignore"
            confirmLabel="Aplicar"
            message="O arquivo muda como mostrado acima. Uma cópia fica guardada e dá para desfazer depois."
            onConfirm={onApply}
          >
            {(ask) => (
              <div className={styles.actions}>
                <Button type="button" variant="contained" size="small" onClick={ask}>
                  Aplicar o .gitignore
                </Button>
                <Button type="button" variant="outlined" color="inherit" size="small" onClick={onClose}>
                  Agora não
                </Button>
              </div>
            )}
          </ConfirmGate>
        </div>
      ) : null;
    case 'idle':
      return reviewable ? (
        <div className={styles.actions}>
          <Button type="button" variant="contained" size="small" onClick={onReview}>
            Revisar e aplicar
          </Button>
        </div>
      ) : null;
  }
}

function Tracked({ plan }: { plan: GitIgnorePlan }) {
  const { state, copy } = useCopyToClipboard({ resetAfterMs: 2500 });
  const headingId = useId();
  const command = plan.removeCommand;
  return (
    <section className={styles.tracked} aria-labelledby={headingId}>
      <h4 id={headingId} className={styles.trackedTitle}>
        Já versionado e devia estar ignorado
      </h4>
      <ul className={styles.trackedList} aria-label="Já versionado e devia estar ignorado">
        {plan.tracked.map((item) => (
          <li key={item.path} className={styles.trackedRow}>
            <code className={styles.path}>{item.path}</code>
            <span className={styles.note}>
              regra <code>{item.rule}</code> · {KIND_LABEL[item.kind]} · {count(item.files, 'arquivo', 'arquivos')}
            </span>
          </li>
        ))}
      </ul>
      {command ? (
        <div className={styles.command}>
          <pre className={styles.code} aria-label="Comando para tirar do git">
            {command}
          </pre>
          <Button type="button" variant="outlined" color="inherit" size="small" onClick={() => void copy(command)}>
            {state === 'copied' ? 'Copiado' : 'Copiar comando'}
          </Button>
          {state === 'failed' ? (
            <p role="alert" className={styles.note}>
              Não consegui copiar. Selecione o comando acima e copie à mão.
            </p>
          ) : null}
        </div>
      ) : null}
      <p className={styles.note}>O Spock não remove nada do git por você: rode o comando só depois de conferir.</p>
    </section>
  );
}
