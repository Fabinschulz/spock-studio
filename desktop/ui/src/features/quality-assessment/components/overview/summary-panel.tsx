import type { EngineClient } from '@/shared/api';
import { ConfirmAction, InlineNotice, InputField, PageSection, StatusChip } from '@/shared/components';
import { RefreshButton } from '@/shared/components/ui/molecules';
import { useAction } from '@/shared/hooks';
import type { AssessmentView } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useState, type FormEvent } from 'react';

import {
  authenticationHint,
  kindLabel,
  sourceLabel,
  stageLabel,
  stageStateLabel,
  stageTone
} from '../../domain/labels';
import { discardCredentials, recheckAssessment, removeAssessment, setCredentials } from '../../service/assessment-api';
import styles from '../common/common.module.scss';

interface SummaryPanelProps {
  client: EngineClient;
  projectId: string;
  view: AssessmentView;
  /** Chamado depois de cada ação que muda a avaliação, para a tela ler de novo. */
  onChanged: () => void;
  onRemoved: () => void;
}

const noSpell = { spellCheck: false } as const;

/** O ambiente, a versão do código, as credenciais de teste e as etapas da avaliação, com o que cada uma sabe e não sabe. */
export function SummaryPanel({ client, projectId, view, onChanged, onRemoved }: SummaryPanelProps) {
  const { assessment, credentials } = view;
  const closed = assessment.state !== 'open';
  const { check, environment, source } = assessment;
  const action = useAction(onChanged);
  // Apagar não relê a avaliação: ela deixou de existir.
  const removal = useAction(() => undefined);
  const [confirming, setConfirming] = useState(false);
  const hint = authenticationHint(check.authenticationHint);

  const remove = async () => {
    const removed = await removal.run(
      () => removeAssessment(client, projectId, assessment.id),
      'Não foi possível apagar a avaliação.'
    );
    if (removed) onRemoved();
  };

  return (
    <div className={styles.stack}>
      {(action.error ?? removal.error) ? (
        <InlineNotice tone="danger">{action.error ?? removal.error}</InlineNotice>
      ) : null}
      {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
      {closed ? (
        <InlineNotice tone="info">Esta avaliação foi cancelada: nada mais roda nela. Dá para apagá-la.</InlineNotice>
      ) : null}

      <PageSection
        title="Ambiente"
        action={
          <RefreshButton
            label="Conferir de novo"
            disabled={action.busy || closed}
            onClick={() =>
              void action.run(
                () => recheckAssessment(client, projectId, assessment.id),
                'Não foi possível conferir o endereço.',
                {
                  success: () => 'Endereço conferido de novo.'
                }
              )
            }
          />
        }
      >
        <dl className={styles.facts}>
          <dt>Tipo</dt>
          <dd>{kindLabel(environment.kind)}</dd>
          <dt>Endereço</dt>
          <dd className={styles.mono}>{environment.baseUrl}</dd>
          <dt>Origens permitidas</dt>
          <dd className={styles.mono}>{environment.allowedOrigins.join(', ')}</dd>
          {environment.readOnlyOrigins.length > 0 ? (
            <>
              <dt>Só leitura</dt>
              <dd className={styles.mono}>{environment.readOnlyOrigins.join(', ')}</dd>
            </>
          ) : null}
          <dt>Rede interna</dt>
          <dd>{environment.allowPrivateNetwork ? 'Autorizada' : 'Não autorizada'}</dd>
          <dt>Conferência</dt>
          <dd>
            {check.reachable ? (
              <StatusChip tone="success">{`Respondeu${check.status === null ? '' : ` (${check.status})`}`}</StatusChip>
            ) : (
              <StatusChip tone="danger">Não respondeu</StatusChip>
            )}{' '}
            <span className={styles.muted}>{formatEngineDate(check.at)}</span>
          </dd>
        </dl>
        {check.problem ? <InlineNotice tone="warning">{check.problem}</InlineNotice> : null}
        {check.redirects.length > 0 ? (
          <p className={styles.muted}>
            Foi redirecionada {check.redirects.length} {check.redirects.length === 1 ? 'vez' : 'vezes'} até{' '}
            <span className={styles.mono}>{check.finalUrl}</span>.
          </p>
        ) : null}
        {hint ? <p className={styles.muted}>{hint}</p> : null}
      </PageSection>

      <PageSection title="Versão do código">
        <dl className={styles.facts}>
          <dt>Pasta do projeto</dt>
          <dd>{sourceLabel(source.state)}</dd>
          {source.branch ? (
            <>
              <dt>Branch</dt>
              <dd className={styles.mono}>{source.branch}</dd>
            </>
          ) : null}
          {source.commit ? (
            <>
              <dt>Commit</dt>
              <dd className={styles.mono}>{source.commit}</dd>
            </>
          ) : null}
          {source.dirty === null ? null : (
            <>
              <dt>Alterações locais</dt>
              <dd>{source.dirty ? 'Há alteração sem commit' : 'Nenhuma'}</dd>
            </>
          )}
        </dl>
      </PageSection>

      <CredentialsCard
        client={client}
        projectId={projectId}
        assessmentId={assessment.id}
        provided={credentials.provided}
        expiresAt={credentials.expiresAt}
        disabled={closed}
        onChanged={onChanged}
      />

      <PageSection title="Etapas">
        <ul className={styles.list}>
          {assessment.stages.map((stage) => (
            <li key={stage.name} className={styles.row}>
              <span>{stageLabel(stage.name)}</span>
              <StatusChip tone={stageTone(stage.state)}>{stageStateLabel(stage.state)}</StatusChip>
              {stage.reason ? <span className={styles.muted}>{stage.reason}</span> : null}
            </li>
          ))}
        </ul>
      </PageSection>

      {assessment.limitations.length > 0 ? (
        <PageSection title="O que esta avaliação não garante">
          <ul className={styles.list}>
            {assessment.limitations.map((limit) => (
              <li key={limit} className={styles.muted}>
                {limit}
              </li>
            ))}
          </ul>
        </PageSection>
      ) : null}

      <div className={styles.actions}>
        {confirming ? (
          <ConfirmAction
            label="Apagar a avaliação"
            confirmLabel="Apagar"
            busy={removal.busy}
            onConfirm={() => void remove()}
            onCancel={() => setConfirming(false)}
          >
            Apagar esta avaliação remove o registro, o mapa, o plano e as evidências guardadas. Não dá para desfazer.
          </ConfirmAction>
        ) : (
          <Button
            type="button"
            variant="outlined"
            size="small"
            disabled={action.busy}
            onClick={() => setConfirming(true)}
          >
            Apagar avaliação
          </Button>
        )}
      </div>
    </div>
  );
}

interface CredentialsCardProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
  provided: boolean;
  expiresAt: string | null;
  disabled: boolean;
  onChanged: () => void;
}

/**
 * O usuário e a senha de teste vão só para a memória do motor e somem sozinhos. Esta tela nunca os recebe de volta: depois de
 * enviar, o campo é limpo e só o estado ("informadas até…") fica.
 */
function CredentialsCard({
  client,
  projectId,
  assessmentId,
  provided,
  expiresAt,
  disabled,
  onChanged
}: CredentialsCardProps) {
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const action = useAction(onChanged);
  const ready = username.trim() !== '' && password !== '';

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!ready) return;
    const sent = await action.run(
      () => setCredentials(client, projectId, assessmentId, username.trim(), password),
      'Não foi possível guardar as credenciais.',
      { success: () => 'Credenciais guardadas na memória do motor.' }
    );
    if (sent) {
      setUsername('');
      setPassword('');
    }
  };

  return (
    <PageSection
      title="Credenciais de teste"
      action={
        provided ? (
          <Button
            type="button"
            variant="outlined"
            size="small"
            disabled={action.busy}
            onClick={() =>
              void action.run(
                () => discardCredentials(client, projectId, assessmentId),
                'Não foi possível descartar as credenciais.',
                {
                  success: () => 'Credenciais descartadas.'
                }
              )
            }
          >
            Descartar
          </Button>
        ) : null
      }
    >
      <p className={styles.muted}>
        Use uma conta de teste, nunca a sua. Ficam só na memória do motor, somem em algumas horas ou ao fechar o Spock,
        e não voltam para esta tela.
      </p>
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
      <p>
        {provided ? (
          <StatusChip tone="success">{`Informadas${expiresAt ? ` até ${formatEngineDate(expiresAt)}` : ''}`}</StatusChip>
        ) : (
          <StatusChip tone="neutral">Não informadas</StatusChip>
        )}
      </p>
      <form className={styles.fields} onSubmit={(event) => void submit(event)} aria-label="Credenciais de teste">
        <InputField
          label="Usuário de teste"
          fullWidth
          value={username}
          disabled={disabled || action.busy}
          autoComplete="off"
          onChange={(event) => setUsername(event.target.value)}
          slotProps={{ htmlInput: noSpell }}
        />
        <InputField
          label="Senha de teste"
          type="password"
          fullWidth
          value={password}
          disabled={disabled || action.busy}
          autoComplete="off"
          onChange={(event) => setPassword(event.target.value)}
          slotProps={{ htmlInput: noSpell }}
        />
        <div className={styles.actions}>
          <Button type="submit" variant="contained" size="small" disabled={disabled || action.busy || !ready}>
            {provided ? 'Trocar credenciais' : 'Guardar credenciais'}
          </Button>
        </div>
      </form>
    </PageSection>
  );
}
