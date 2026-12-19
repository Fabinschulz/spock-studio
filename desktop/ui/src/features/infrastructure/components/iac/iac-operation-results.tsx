import { formatEngineDate } from '@/shared/utils';
import { ConfirmGate, StatusChip } from '@/shared/components';
import type { IacDriftedResource, IacOperation } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { Fragment, type ReactNode } from 'react';

import styles from '../../infrastructure-page.module.scss';
import { ENGINE_NAME } from '../../domain/labels';

const ACTION_LABEL: Record<string, string> = {
  create: 'criar',
  update: 'alterar',
  replace: 'substituir',
  delete: 'destruir',
  read: 'ler'
};

export const KIND_LABEL: Record<IacOperation['kind'], string> = {
  validate: 'Validação',
  plan: 'Plano',
  apply: 'Aplicação',
  drift: 'Verificação de drift'
};

function outcome(operation: IacOperation): { label: string; tone: 'success' | 'warning' | 'danger' } {
  if (operation.kind === 'drift' && operation.status === 'succeeded')
    return operation.hasChanges
      ? { label: 'Com drift', tone: 'warning' }
      : operation.unmanaged && operation.unmanaged.length > 0
        ? { label: 'Fora do state', tone: 'warning' }
        : { label: 'Sem drift', tone: 'success' };
  if (operation.kind === 'apply') {
    if (operation.apply?.verified) return { label: 'Aplicado e verificado', tone: 'success' };
    if (operation.apply?.applied) return { label: 'Aplicado com divergência', tone: 'warning' };
    return { label: 'Falhou', tone: 'danger' };
  }
  return operation.status === 'succeeded'
    ? { label: 'Concluída', tone: 'success' }
    : { label: 'Falhou', tone: 'danger' };
}

export function UnlockLock({ lockId, busy, onConfirm }: { lockId: string; busy: boolean; onConfirm: () => void }) {
  return (
    <ConfirmGate
      label={`Liberar a trava ${lockId}`}
      confirmLabel="Liberar a trava"
      cancelLabel="Esperar"
      busy={busy}
      message="Só libere se ninguém estiver aplicando agora: liberar a trava de um apply em andamento pode corromper o state."
      onConfirm={onConfirm}
    >
      {(ask) => (
        <div className={styles.actions}>
          <Button type="button" variant="outlined" disabled={busy} onClick={ask}>
            Liberar a trava do state
          </Button>
        </div>
      )}
    </ConfirmGate>
  );
}

export function OperationResult({
  operation,
  approval,
  unlock,
  cost
}: {
  operation: IacOperation;
  approval: ReactNode;
  unlock?: ReactNode;
  cost?: ReactNode;
}) {
  const title = KIND_LABEL[operation.kind];
  const result = outcome(operation);
  return (
    <section className={styles.consent} aria-label={`${title} ${operation.id}`}>
      <div className={styles.rowHead}>
        <span className={styles.rowTitle}>
          {title} · {ENGINE_NAME[operation.engine]} {operation.version}
        </span>
        <StatusChip tone={result.tone}>{result.label}</StatusChip>
      </div>
      <p className={styles.hint}>
        {formatEngineDate(operation.finishedAt)}
        {operation.folder !== null ? ` · pasta ${operation.folder || 'raiz'}` : ''}
        {operation.workspace ? ` · ambiente ${operation.workspace}` : ''}
        {operation.planId ? ` · plano ${operation.planId}` : ''}
      </p>
      {operation.error ? <p className={styles.error}>{operation.error}</p> : null}
      {unlock}
      {operation.kind === 'plan' && operation.appliedBy ? (
        <p className={styles.hint}>Este plano já foi aplicado ({operation.appliedBy}).</p>
      ) : null}
      {operation.kind === 'plan' && operation.applyBlocker ? (
        <p className={styles.hint}>O Spock não aplica este plano: {operation.applyBlocker}</p>
      ) : null}
      {operation.apply ? <ApplyResult run={operation.apply} /> : null}
      {operation.drift ? <DriftResult drift={operation.drift} /> : null}
      {operation.unmanaged ? <UnmanagedResult operation={operation} /> : null}

      {operation.validation ? (
        <ul className={styles.rows} aria-label="Pastas validadas">
          {operation.validation.map((folder) => (
            <li key={folder.folder} className={styles.row}>
              <div className={styles.rowHead}>
                <code>{folder.folder || 'raiz'}</code>
                <StatusChip tone={folder.valid && folder.formatted ? 'success' : 'danger'}>
                  {!folder.valid ? 'Inválida' : folder.formatted ? 'Válida' : 'Fora do formato'}
                </StatusChip>
              </div>
              {folder.error ? <p className={styles.hint}>{folder.error}</p> : null}
              {folder.diagnostics.map((diagnostic, index) => (
                <p key={index} className={styles.hint}>
                  {diagnostic.severity}: {diagnostic.summary}
                  {diagnostic.file ? ` (${diagnostic.file}${diagnostic.line ? `:${diagnostic.line}` : ''})` : ''}
                </p>
              ))}
            </li>
          ))}
        </ul>
      ) : null}

      {operation.summary ? (
        <>
          <div className={styles.actions} aria-label="Resumo do plano">
            <StatusChip tone="success">Criar {operation.summary.create}</StatusChip>
            <StatusChip tone="info">Alterar {operation.summary.update}</StatusChip>
            <StatusChip tone={operation.summary.replace > 0 ? 'danger' : 'neutral'}>
              Substituir {operation.summary.replace}
            </StatusChip>
            <StatusChip tone={operation.summary.delete > 0 ? 'danger' : 'neutral'}>
              Destruir {operation.summary.delete}
            </StatusChip>
          </div>
          {operation.hasChanges === false ? (
            <p>Nenhuma mudança: a infraestrutura já está como a configuração diz.</p>
          ) : null}
          {operation.findings && operation.findings.length > 0 ? (
            <ul className={styles.impacts} aria-label="Achados de segurança">
              {operation.findings.map((finding) => (
                <li key={`${finding.rule}-${finding.address}`}>
                  <StatusChip tone={finding.severity === 'danger' ? 'danger' : 'warning'}>
                    {finding.severity === 'danger' ? 'Grave' : 'Atenção'}
                  </StatusChip>{' '}
                  {finding.message}
                </li>
              ))}
            </ul>
          ) : null}
          <ul className={styles.impacts} aria-label="Mudanças do plano">
            {operation.summary.changes.slice(0, 50).map((change) => (
              <li key={change.address}>
                {ACTION_LABEL[change.action] ?? change.action}: <code>{change.address}</code>
              </li>
            ))}
          </ul>
          {operation.summary.changes.length > 50 ? (
            <p className={styles.hint}>E mais {operation.summary.changes.length - 50} mudanças.</p>
          ) : null}
        </>
      ) : null}
      {cost}
      {approval}
    </section>
  );
}

function DriftResult({ drift }: { drift: IacDriftedResource[] }) {
  if (drift.length === 0) return <p>Sem drift: a nuvem está como o state registra.</p>;
  return (
    <>
      <ul className={styles.impacts} aria-label="Drift encontrado">
        {drift.map((item) => (
          <li key={item.address}>
            <StatusChip tone={item.change === 'deleted' ? 'danger' : 'warning'}>
              {item.change === 'deleted' ? 'Apagado por fora' : 'Alterado por fora'}
            </StatusChip>{' '}
            <code>{item.address}</code>
            {item.attributes.length > 0 ? ` (${item.attributes.join(', ')})` : ''}
          </li>
        ))}
      </ul>
      <p className={styles.hint}>
        Para voltar ao que o código declara, gere um plano e aprove. Para manter a mudança, atualize o código para
        declará-la. O Spock não grava o drift no state.
      </p>
    </>
  );
}

function UnmanagedResult({ operation }: { operation: IacOperation }) {
  const unmanaged = operation.unmanaged ?? [];
  return (
    <>
      {unmanaged.length === 0 ? (
        <p>Na conta não há recurso fora do state para os tipos que este projeto gerencia.</p>
      ) : (
        <ul className={styles.impacts} aria-label="Na conta e fora do state">
          {unmanaged.map((item) => (
            <li key={`${item.type}-${item.id}`}>
              <StatusChip tone="warning">Fora do state</StatusChip> {item.type} <code>{item.id}</code>
              {item.name ? ` (${item.name})` : ''}
            </li>
          ))}
        </ul>
      )}
      {(operation.unmanagedNotes ?? []).map((note) => (
        <p key={note} className={styles.hint}>
          {note}
        </p>
      ))}
      {unmanaged.length > 0 ? (
        <p className={styles.hint}>
          Recurso fora do state ou passa a ser declarado no código (import), ou é de outro dono. O Spock só compara os
          tipos que o state deste projeto já gerencia.
        </p>
      ) : null}
    </>
  );
}

function ApplyResult({ run }: { run: NonNullable<IacOperation['apply']> }) {
  const outputs = Object.entries(run.outputs);
  return (
    <div className={styles.panel} aria-label="Resultado da aplicação">
      <p>
        {run.verified
          ? 'Verificado: um plano novo depois do apply não encontrou mudanças.'
          : run.applied
            ? 'O apply terminou, mas um plano novo ainda encontra diferenças.'
            : 'O apply não terminou.'}
        {run.managedResources !== null ? ` O state tem ${run.managedResources} recurso(s).` : ''}
      </p>
      {run.remaining && run.remaining.changes.length > 0 ? (
        <ul className={styles.impacts} aria-label="Pendente depois da aplicação">
          {run.remaining.changes.map((change) => (
            <li key={change.address}>
              ainda {ACTION_LABEL[change.action] ?? change.action}: <code>{change.address}</code>
            </li>
          ))}
        </ul>
      ) : null}
      {outputs.length > 0 ? (
        <dl className={styles.facts} aria-label="Outputs">
          {outputs.map(([name, value]) => (
            <Fragment key={name}>
              <dt>{name}</dt>
              <dd>{value}</dd>
            </Fragment>
          ))}
        </dl>
      ) : null}
    </div>
  );
}
