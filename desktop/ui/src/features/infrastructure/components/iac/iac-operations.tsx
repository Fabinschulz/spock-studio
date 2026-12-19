import { formatEngineDate } from '@/shared/utils';
import { useAction, useReloadable } from '@/shared/hooks';
import type { SelectedProject } from '@/features/project-selection';
import { errorMessage } from '@/shared/api';
import {
  ErrorState,
  InlineNotice,
  InputField,
  LoadingState,
  Radio,
  StatusChip,
  SuccessState
} from '@/shared/components';
import type { CloudConnection, IacOperation } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useState } from 'react';

import styles from '../../infrastructure-page.module.scss';
import { LINKED_UNREADABLE } from '../../domain/linked-connections';
import { PlanApproval } from './plan-approval';
import { DriftSchedule } from './drift-schedule';
import { PlanCost } from './plan-cost';
import type { IacApi } from '../../service/iac-api';
import { KIND_LABEL, OperationResult, UnlockLock } from './iac-operation-results';

interface IacOperationsProps {
  api: IacApi;
  project: SelectedProject;
  /** Lidas uma vez pela página; `null` quando a leitura falhou. */
  linked: CloudConnection[] | null;
  /** Sem ferramenta pronta para o projeto, validar e planejar ficam desligados. */
  ready: boolean;
}

/** Validar e planejar: rodam numa cópia da configuração na pasta do Spock e nunca mudam a nuvem nem o projeto. */
export function IacOperations({ api, project, linked: read, ready }: IacOperationsProps) {
  const projectId = project.projectId;
  const load = useCallback(async () => {
    const [layout, operations, schedule] = await Promise.all([
      api.layout(projectId),
      api.operations(projectId),
      api.driftSchedule(projectId).catch(() => null)
    ]);
    return { layout, operations, schedule };
  }, [api, projectId]);
  const hub = useReloadable(load);
  const action = useAction(hub.reload);
  const [folder, setFolder] = useState<string | null>(null);
  const [workspace, setWorkspace] = useState('');
  const [connectionId, setConnectionId] = useState('');
  const [shown, setShown] = useState<string | null>(null);

  if (!hub.settled) return <LoadingState>Procurando a configuração de infraestrutura do projeto…</LoadingState>;
  if (hub.value === null)
    return (
      <ErrorState onRetry={hub.reload}>
        {errorMessage(hub.error, 'Não foi possível ler a infraestrutura do projeto.')}
      </ErrorState>
    );

  const { layout, operations, schedule } = hub.value;
  if (layout.folders.length === 0) return <p className={styles.meta}>Este projeto não tem arquivos .tf nem .tofu.</p>;

  const chosenFolder =
    folder ?? (layout.root !== null && layout.folders.includes(layout.root) ? layout.root : layout.folders[0]!);
  const linked = read ?? [];
  const current = operations.find((operation) => operation.id === shown) ?? operations[0] ?? null;
  // O motor diz quais planos podem ser aplicados agora (o mais recente da pasta e do ambiente, no prazo, não aplicado).
  const approval =
    current?.applyRequirements && current.summary
      ? { requirements: current.applyRequirements, summary: current.summary }
      : null;

  const validate = () =>
    void action
      .run(() => api.validate(projectId), 'A validação não rodou.', {
        name: 'validate',
        success: (operation) =>
          operation.status === 'succeeded' ? 'Configuração válida e formatada.' : 'A validação encontrou problemas.'
      })
      .then(() => setShown(null));

  const target = {
    projectId,
    folder: chosenFolder,
    ...(workspace.trim() ? { workspace: workspace.trim() } : {}),
    ...(connectionId ? { connectionId } : {})
  };

  const plan = () =>
    void action
      .run(() => api.plan(target), 'O plano não rodou.', {
        name: 'plan',
        success: (operation) => (operation.status === 'succeeded' ? 'Plano gerado e guardado.' : 'O plano falhou.')
      })
      .then(() => setShown(null));

  const drift = () =>
    void action
      .run(() => api.drift(target), 'A verificação de drift não rodou.', {
        name: 'drift',
        success: (operation) =>
          operation.status !== 'succeeded'
            ? 'A verificação de drift falhou.'
            : `${operation.drift && operation.drift.length > 0 ? `Drift em ${operation.drift.length} recurso(s)` : 'Sem drift'}` +
              (operation.unmanaged && operation.unmanaged.length > 0
                ? `; ${operation.unmanaged.length} na conta fora do state.`
                : '.')
      })
      .then(() => setShown(null));

  const apply = (
    operationId: string,
    planId: string,
    confirmations: { destroyConfirmed: boolean; risksAccepted: boolean; workspaceConfirmation?: string }
  ) =>
    void action
      .run(() => api.apply({ projectId, operationId, planId, ...confirmations }), 'Nada foi aplicado.', {
        success: (operation) =>
          operation.apply?.verified
            ? 'Plano aplicado e verificado: o plano seguinte não tem mudanças.'
            : operation.apply?.applied
              ? 'Plano aplicado, mas a verificação encontrou diferenças.'
              : 'O apply falhou; veja o que ficou pendente.'
      })
      .then(() => setShown(null));

  const unlock = (target: IacOperation) =>
    void action
      .run(
        () =>
          api.unlock({
            projectId,
            lockId: target.lockId!,
            ...(target.folder !== null ? { folder: target.folder } : {}),
            ...(target.workspace && target.workspace !== 'default' ? { workspace: target.workspace } : {})
          }),
        'A trava não foi liberada.',
        { success: () => 'Trava liberada. Gere o plano de novo.' }
      )
      .then(() => setShown(null));

  // O alerta vale para a verificação mais recente, feita pelo botão ou pelo agendamento.
  const lastDrift = operations.find((operation) => operation.kind === 'drift' && operation.status === 'succeeded');
  const driftAlert = lastDrift && (lastDrift.hasChanges || (lastDrift.unmanaged?.length ?? 0) > 0) ? lastDrift : null;

  return (
    <div className={styles.panel}>
      <p className={styles.hint}>
        Validar, planejar e verificar drift não mudam a nuvem, o state nem o projeto: rodam numa cópia da configuração
        na pasta do Spock. Só aplicar muda a nuvem, e só com a sua aprovação daquele plano.
      </p>
      {driftAlert ? (
        <p role="status" aria-label="Alerta de drift">
          <StatusChip tone="warning">Alerta de drift</StatusChip>{' '}
          {driftAlert.requestedBy === 'schedule' ? 'A verificação automática' : 'A última verificação'} de{' '}
          {formatEngineDate(driftAlert.finishedAt)} achou {driftAlert.drift?.length ?? 0} recurso(s) mudado(s) por fora
          e {driftAlert.unmanaged?.length ?? 0} na conta fora do state.{' '}
          <Button type="button" variant="text" onClick={() => setShown(driftAlert.id)}>
            Ver
          </Button>
        </p>
      ) : null}

      <section className={styles.consent} aria-label="Alvo do plano">
        <div className={styles.formGrid}>
          <fieldset className={`${styles.choices} ${styles.formSpan}`}>
            <legend>Pasta do plano</legend>
            {layout.folders.map((option) => (
              <Radio
                key={option}
                name="iac-folder"
                value={option}
                checked={chosenFolder === option}
                disabled={action.busy}
                onChange={() => setFolder(option)}
                label={option || 'raiz do projeto'}
              />
            ))}
          </fieldset>
          <InputField
            label="Ambiente (workspace)"
            fullWidth
            value={workspace}
            disabled={action.busy}
            onChange={(event) => setWorkspace(event.target.value)}
            helperText="Vazio usa o workspace default. O Spock só seleciona workspaces que já existem."
            slotProps={{ htmlInput: { spellCheck: false } }}
          />
          {linked.length > 0 ? (
            <fieldset className={styles.choices}>
              <legend>Credenciais do plano</legend>
              <Radio
                name="iac-connection"
                value=""
                checked={connectionId === ''}
                disabled={action.busy}
                onChange={() => setConnectionId('')}
                label="As da máquina, como o projeto configura"
              />
              {linked.map((connection) => (
                <Radio
                  key={connection.id}
                  name="iac-connection"
                  value={connection.id}
                  checked={connectionId === connection.id}
                  disabled={action.busy}
                  onChange={() => setConnectionId(connection.id)}
                  label={`Conexão ${connection.name} (${connection.provider})`}
                />
              ))}
            </fieldset>
          ) : (
            <p className={styles.hint}>
              {read === null ? LINKED_UNREADABLE : 'Sem conexão vinculada: usa as da máquina.'}
            </p>
          )}
        </div>
      </section>

      <div className={styles.actions}>
        <Button type="button" variant="outlined" disabled={!ready || action.busy} onClick={validate}>
          {action.running?.name === 'validate' ? 'Validando…' : 'Validar'}
        </Button>
        <Button type="button" disabled={!ready || action.busy} onClick={plan}>
          {action.running?.name === 'plan' ? 'Gerando o plano…' : 'Gerar plano'}
        </Button>
        <Button type="button" variant="outlined" disabled={!ready || action.busy} onClick={drift}>
          {action.running?.name === 'drift' ? 'Verificando drift…' : 'Verificar drift'}
        </Button>
      </div>
      {schedule ? (
        <DriftSchedule
          api={api}
          projectId={projectId}
          view={schedule}
          target={target}
          disabled={!ready || action.busy}
          onSaved={hub.reload}
        />
      ) : null}
      {!ready ? <p className={styles.hint}>Instale ou escolha a ferramenta acima para validar e planejar.</p> : null}
      {action.busy ? <LoadingState>Rodando… o init pode baixar providers na primeira vez.</LoadingState> : null}
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
      {action.notice ? <SuccessState>{action.notice.text}</SuccessState> : null}

      {current ? (
        <OperationResult
          operation={current}
          unlock={
            current.lockId ? (
              <UnlockLock lockId={current.lockId} busy={action.busy} onConfirm={() => unlock(current)} />
            ) : null
          }
          approval={
            approval ? (
              <PlanApproval
                key={`approval-${current.id}`}
                plan={current}
                summary={approval.summary}
                requirements={approval.requirements}
                busy={action.busy}
                onApply={(confirmations) => apply(current.id, approval.requirements.planId, confirmations)}
              />
            ) : null
          }
          cost={
            current.kind === 'plan' &&
            current.status === 'succeeded' &&
            current.billables &&
            current.billables.length > 0 ? (
              <PlanCost
                key={`cost-${current.id}`}
                api={api}
                projectId={projectId}
                plan={current}
                connection={
                  linked.find((c) => c.id === current.connectionId && c.provider === 'aws') ??
                  linked.find((c) => c.provider === 'aws') ??
                  null
                }
              />
            ) : null
          }
        />
      ) : null}

      {operations.length > 1 ? (
        <ul className={styles.rows} aria-label="Operações anteriores">
          {operations.slice(0, 10).map((operation) => (
            <li key={operation.id} className={styles.row}>
              <div className={styles.rowHead}>
                <Button type="button" variant="text" onClick={() => setShown(operation.id)}>
                  {KIND_LABEL[operation.kind]} de {formatEngineDate(operation.finishedAt)}
                </Button>
                <StatusChip tone={operation.status === 'succeeded' ? 'success' : 'danger'}>
                  {operation.status === 'succeeded' ? 'Concluída' : 'Falhou'}
                </StatusChip>
              </div>
            </li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}
