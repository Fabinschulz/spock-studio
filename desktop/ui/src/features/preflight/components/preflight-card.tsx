import { errorMessage, type EngineClient } from '@/shared/api';
import { ErrorState, InlineNotice, LinkButton, SkeletonList, StatusChip, SurfaceCard } from '@/shared/components/ui';
import { RefreshButton } from '@/shared/components/ui/molecules';
import type { PreflightCapability, PreflightPurpose, PreflightReport, PreflightTarget } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useEffect, useId, useState } from 'react';

import { statusChip, targetAction } from '../domain/labels';
import { usePreflight } from '../hooks/use-preflight';
import styles from './preflight-card.module.scss';

interface PreflightCardProps {
  client: EngineClient;
  projectId: string;
  purposes: readonly PreflightPurpose[];
  /** A chave da tarefa, para conferir a leitura dela de verdade em vez de uma amostra do projeto. */
  taskKey?: string | null;
  /**
   * `true` quando o pedido pode seguir: nada essencial falta, a pessoa escolheu continuar mesmo assim, ou a conferência em si falhou
   * (o cartão nunca prende a pessoa por um defeito dele). `false` enquanto confere e quando falta algo essencial.
   */
  onProceedChange: (canProceed: boolean) => void;
  /** Avisa que a pessoa pediu para conferir de novo: quem mostra outra leitura do projeto (o harness) a refaz junto. */
  onRechecked?: () => void;
  /** Leva a pessoa à tela onde se resolve a falta. */
  onFix: (target: PreflightTarget) => void;
  /** Sem cartão próprio e com título de seção: para quem já mostra a conferência dentro de outro cartão. */
  embedded?: boolean;
}

/**
 * "Antes de começar": o que a tarefa vai precisar (Jira, repositório, permissões, modelo, agente) e o que já está pronto, conferido só
 * por leitura. Só uma falta essencial (`missing`) impede o pedido, e mesmo assim a pessoa pode continuar por conta própria; o que o
 * Spock não conseguiu provar sem escrever aparece como aviso e não impede nada.
 */
export function PreflightCard({
  client,
  projectId,
  purposes,
  taskKey,
  onProceedChange,
  onRechecked,
  onFix,
  embedded = false
}: PreflightCardProps) {
  const titleId = useId();
  const resource = usePreflight(client, projectId, purposes, taskKey);
  const [override, setOverride] = useState(false);

  const report = resource.status === 'ready' ? resource.value : null;
  const proceed = resource.status === 'error' || override || (report?.canProceed ?? false);
  useEffect(() => {
    onProceedChange(proceed);
  }, [proceed, onProceedChange]);

  const Heading = embedded ? 'h3' : 'h2';
  const content = (
    <>
      <Heading id={titleId} className={embedded ? styles.embeddedTitle : styles.title}>
        Antes de começar
      </Heading>
      {resource.status === 'loading' ? <SkeletonList label="Conferindo as integrações e permissões…" rows={3} /> : null}
      {resource.status === 'error' ? (
        <ErrorState onRetry={resource.reload}>
          {errorMessage(resource.error, 'Não consegui conferir as integrações agora.')} Você pode seguir; a conferência
          só avisa.
        </ErrorState>
      ) : null}
      {report ? (
        <PreflightBody
          report={report}
          override={override}
          onOverride={() => setOverride(true)}
          onRecheck={() => {
            resource.reload();
            onRechecked?.();
          }}
          onFix={onFix}
        />
      ) : null}
    </>
  );

  return embedded ? (
    <section aria-labelledby={titleId} className={styles.embedded}>
      {content}
    </section>
  ) : (
    <SurfaceCard as="section" aria-labelledby={titleId} className={styles.card}>
      {content}
    </SurfaceCard>
  );
}

function PreflightBody({
  report,
  override,
  onOverride,
  onRecheck,
  onFix
}: {
  report: PreflightReport;
  override: boolean;
  onOverride: () => void;
  onRecheck: () => void;
  onFix: (target: PreflightTarget) => void;
}) {
  const attention = report.capabilities.filter((item) => item.status === 'missing' || item.status === 'not_verified');
  const ready = report.capabilities.filter((item) => item.status === 'ok');
  const blocked = !report.canProceed;

  return (
    <>
      <p className={styles.lead}>
        {report.summary.ok} pronto{report.summary.ok === 1 ? '' : 's'}, {report.summary.missing} faltando,{' '}
        {report.summary.notVerified} que o Spock não consegue provar sem escrever.
        {report.partial
          ? ' A conferência parou no limite de tempo; o que ficou de fora aparece como não conferido.'
          : ''}
      </p>

      {blocked ? (
        <InlineNotice tone="warning" title="Falta algo essencial para esta tarefa">
          {override
            ? 'Você escolheu continuar assim. O que falta pode fazer o agente parar no meio.'
            : 'Resolva o que está marcado como "Falta" ou continue mesmo assim, sabendo que o agente pode parar no meio.'}
        </InlineNotice>
      ) : null}

      {attention.length > 0 ? (
        <ul className={styles.list} aria-label="O que precisa de atenção">
          {attention.map((item) => (
            <CapabilityItem key={item.id} item={item} onFix={onFix} />
          ))}
        </ul>
      ) : null}

      {ready.length > 0 ? (
        <details className={styles.ready}>
          <summary>O que já está pronto ({ready.length})</summary>
          <ul className={styles.list} aria-label="O que já está pronto">
            {ready.map((item) => (
              <CapabilityItem key={item.id} item={item} onFix={onFix} />
            ))}
          </ul>
        </details>
      ) : null}

      {report.limitations.map((limitation) => (
        <p key={limitation} className={styles.note}>
          {limitation}
        </p>
      ))}

      <div className={styles.actions}>
        <RefreshButton label="Conferir de novo" onClick={onRecheck} />
        {blocked && !override ? (
          <Button variant="text" size="small" onClick={onOverride}>
            Continuar mesmo assim
          </Button>
        ) : null}
      </div>
    </>
  );
}

function CapabilityItem({ item, onFix }: { item: PreflightCapability; onFix: (target: PreflightTarget) => void }) {
  const chip = statusChip(item.status);
  return (
    <li className={styles.item}>
      <span className={styles.itemHead}>
        <span className={styles.label}>{item.label}</span>
        <StatusChip tone={chip.tone}>{chip.label}</StatusChip>
        {item.status === 'missing' && !item.required ? <span className={styles.note}>(só avisa)</span> : null}
      </span>
      {item.reason ? <p className={styles.detail}>{item.reason.message}</p> : null}
      {item.fix ? <p className={styles.detail}>{item.fix}</p> : null}
      {item.note ? <p className={styles.note}>{item.note}</p> : null}
      {item.target && item.status !== 'ok' ? (
        <LinkButton onClick={() => onFix(item.target as PreflightTarget)}>{targetAction(item.target)}</LinkButton>
      ) : null}
    </li>
  );
}
