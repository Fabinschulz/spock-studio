import type { EngineClient } from '@/shared/api';
import { AppIcon, EmptyPanel, ErrorState, InlineNotice, LoadingState, SelectInput } from '@/shared/components';
import { ConfirmAction, StatusChip, SurfaceCard } from '@/shared/components/ui';
import { plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useId } from 'react';

import {
  IDLE_DAYS_OPTIONS,
  MAX_BATCH,
  allSelected,
  confirmationText,
  emptyText,
  offeredCount,
  selectedCount
} from '../domain/environment-cleanup';
import { useEnvironmentCleanup } from '../hooks/use-environment-cleanup';
import { CleanupCandidates } from './cleanup-candidates';
import { CleanupKept } from './cleanup-kept';
import { CleanupResult } from './cleanup-result';
import styles from './environment-cleanup.module.scss';

const IDLE_OPTIONS = IDLE_DAYS_OPTIONS.map((days) => ({ label: `${days} dias`, value: days }));

/**
 * "Ambientes de tarefa": os ambientes que ninguém mexe há dias e os clones que o Spock baixou. Abrir só lê; o que sai é o que a
 * pessoa marca e confirma, e o motor ainda confere cada item de novo na hora de apagar. Só oferece o que é seguro: árvore limpa e
 * todos os commits já no servidor.
 */
export function EnvironmentCleanupCard({ client }: { client: EngineClient }) {
  const titleId = useId();
  const cleanup = useEnvironmentCleanup(client);
  const { plan, phase, selection } = cleanup;
  const locked = phase !== 'ready';
  const chosen = selectedCount(selection);
  const offered = plan ? offeredCount(plan) : 0;
  const keptCount = plan ? plan.workspacesKept.length + plan.clonesKept.length : 0;

  return (
    <SurfaceCard as="section" aria-labelledby={titleId} className={styles.root} data-testid="environment-cleanup">
      <div className={styles.header}>
        <h2 id={titleId} className={styles.title}>
          Ambientes de tarefa
        </h2>
        {plan && offered > 0 ? <StatusChip tone="info">{plural(offered, 'pode sair', 'podem sair')}</StatusChip> : null}
      </div>
      <p className={styles.hint}>
        Cada tarefa trabalha numa pasta separada, que continua no seu computador depois da entrega. Aqui aparecem as que
        ninguém mexe há dias. Só dá para limpar as seguras: sem alterações por commitar e com todos os commits já no
        servidor. Nada é apagado sem você marcar e confirmar.
      </p>

      <SelectInput
        label="Parados há pelo menos"
        size="small"
        fullWidth={false}
        sx={{ minWidth: '12rem' }}
        value={cleanup.minIdleDays}
        disabled={locked}
        onChange={(event) => cleanup.changeIdleDays(Number(event.target.value))}
        options={IDLE_OPTIONS}
      />
      {plan && plan.cloneMinIdleDays > plan.minIdleDays ? (
        <p className={styles.hint}>
          As cópias de repositório só entram a partir de {plan.cloneMinIdleDays} dias parados.
        </p>
      ) : null}

      {cleanup.cleanError ? <InlineNotice tone="danger">{cleanup.cleanError}</InlineNotice> : null}
      {cleanup.result ? <CleanupResult view={cleanup.result} /> : null}

      {!plan && !cleanup.readError ? <LoadingState>Procurando ambientes abandonados…</LoadingState> : null}
      {cleanup.readError ? <ErrorState onRetry={cleanup.retry}>{cleanup.readError}</ErrorState> : null}

      {plan ? (
        <>
          {phase === 'planning' ? <LoadingState>Atualizando a lista…</LoadingState> : null}
          {offered === 0 ? (
            <EmptyPanel
              compact
              icon={<AppIcon name="archive" size="lg" />}
              title={keptCount > 0 ? 'Nada seguro para limpar agora' : 'Nenhum ambiente abandonado'}
            >
              {keptCount > 0
                ? 'Os itens abaixo passaram da idade, mas têm trabalho que ainda não está no servidor.'
                : emptyText(plan)}
            </EmptyPanel>
          ) : (
            <>
              <CleanupCandidates plan={plan} selection={selection} disabled={locked} onToggle={cleanup.toggle} />
              {chosen >= MAX_BATCH ? (
                <p className={styles.hint}>Dá para limpar até {MAX_BATCH} itens por vez.</p>
              ) : null}
              <div className={styles.actions}>
                <Button type="button" size="small" variant="text" disabled={locked} onClick={cleanup.toggleAll}>
                  {allSelected(selection, plan) ? 'Desmarcar todos' : 'Marcar todos'}
                </Button>
                <p role="status" className={styles.count}>
                  {chosen === 0 ? 'Nada marcado' : plural(chosen, 'item marcado', 'itens marcados')}
                </p>
                <Button
                  type="button"
                  size="small"
                  variant="contained"
                  disabled={locked || chosen === 0}
                  onClick={cleanup.requestCleanup}
                >
                  Limpar selecionados
                </Button>
              </div>
              {phase === 'confirming' || phase === 'cleaning' ? (
                <ConfirmAction
                  label="Confirmar a limpeza dos itens marcados"
                  confirmLabel="Limpar"
                  cancelLabel="Cancelar"
                  busy={phase === 'cleaning'}
                  onConfirm={() => void cleanup.confirmCleanup()}
                  onCancel={cleanup.cancelCleanup}
                >
                  {confirmationText(selection)}
                </ConfirmAction>
              ) : null}
              {phase === 'cleaning' ? <LoadingState>Limpando…</LoadingState> : null}
            </>
          )}
          <CleanupKept plan={plan} />
        </>
      ) : null}
    </SurfaceCard>
  );
}
