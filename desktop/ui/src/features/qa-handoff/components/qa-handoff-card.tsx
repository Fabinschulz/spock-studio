import { RefreshButton } from '@/shared/components/ui/molecules';
import { EngineError, errorMessage, type EngineClient } from '@/shared/api';
import { ErrorState, InlineNotice, SkeletonList, StatusChip, SurfaceCard } from '@/shared/components/ui';
import { useAction } from '@/shared/hooks';
import type { QaHandoff } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useEffect, useId, type ReactNode } from 'react';

import { environmentLabel, originLabel, statusChip } from '../domain/labels';
import { prefillFrom, recallHandoffAssessment, type QaPrefill } from '../domain/prefill';
import { useQaHandoff } from '../hooks/use-qa-handoff';
import { linkQaReport } from '../service/qa-handoff-api';
import styles from './qa-handoff-card.module.scss';

const NOT_YET = new Set(['HANDOFF_NO_WORKTREE', 'HANDOFF_NO_BRANCH']);

interface QaHandoffCardProps {
  client: EngineClient;
  projectId: string;
  /** A branch da tarefa: é por ela que o motor acha a worktree e a tarefa do ciclo. */
  branch: string;
  /** Leva a pessoa à tela de Avaliações com o ambiente e o rascunho do plano já preenchidos. */
  onOpenQa: (prefill: QaPrefill) => void;
  /** O que mostrar no lugar do cartão quando ele não se aplica (a mudança não toca a interface ou ainda não há worktree). Sem isto, o cartão some. */
  fallback?: ReactNode;
  /** Chamado a cada leitura concluída: ler a passagem a registra na tarefa, e quem mostra o estado da tarefa precisa reler. */
  onRead?: () => void;
}

/**
 * Depois da implementação: o que mudou na interface e o que o QA precisa para validar. Tudo é leitura da worktree; os cenários são sugestões
 * (a origem de cada um aparece) e só o plano que a pessoa aprovar na tela de Avaliações roda. Quando a mudança não toca interface, o cartão não aparece.
 */
export function QaHandoffCard({ client, projectId, branch, onOpenQa, fallback = null, onRead }: QaHandoffCardProps) {
  const titleId = useId();
  const resource = useQaHandoff(client, projectId, branch);
  const read = resource.status === 'ready' ? resource.value : null;
  useEffect(() => {
    if (read) onRead?.();
    // `onRead` muda a cada render de quem chama; a leitura é o que dispara.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [read]);

  if (resource.status === 'ready' && !resource.value.handoff.involvesFrontend) return <>{fallback}</>;
  // Sem worktree (ou sem branch) ainda não há implementação para validar: o cartão espera em silêncio, e nada é um defeito.
  if (resource.status === 'error' && resource.error instanceof EngineError && NOT_YET.has(resource.error.code))
    return <>{fallback}</>;

  return (
    <SurfaceCard as="section" aria-labelledby={titleId} className={styles.card}>
      <h2 id={titleId} className={styles.title}>
        Implementação concluída. A alteração envolve fluxos de interface que precisam de validação
      </h2>
      {resource.status === 'loading' ? (
        <SkeletonList label="Lendo o que mudou na worktree e quais telas isso toca…" rows={3} />
      ) : null}
      {resource.status === 'error' ? (
        <ErrorState onRetry={resource.reload}>
          {errorMessage(resource.error, 'Não consegui ler a passagem para o QA agora.')} O que a tarefa já tinha
          continua valendo.
        </ErrorState>
      ) : null}
      {resource.status === 'ready' ? (
        <HandoffBody
          client={client}
          handoff={resource.value.handoff}
          registeredReason={resource.value.registered ? null : resource.value.notRegisteredReason}
          refreshing={resource.refreshing}
          branch={branch}
          onRefresh={resource.reload}
          onOpenQa={onOpenQa}
        />
      ) : null}
    </SurfaceCard>
  );
}

function HandoffBody({
  client,
  handoff,
  registeredReason,
  refreshing,
  branch,
  onRefresh,
  onOpenQa
}: {
  client: EngineClient;
  handoff: QaHandoff;
  registeredReason: string | null;
  refreshing: boolean;
  branch: string;
  onRefresh: () => void;
  onOpenQa: (prefill: QaPrefill) => void;
}) {
  const { routeMap, screens, journeys, scenarios, environment, variables, credentials, data, readiness } = handoff;
  const attention = readiness.checklist.filter((item) => item.status === 'missing' || item.status === 'not_verified');

  return (
    <>
      <p className={styles.lead}>
        {handoff.change.changedFiles} arquivo{handoff.change.changedFiles === 1 ? '' : 's'} alterado
        {handoff.change.changedFiles === 1 ? '' : 's'} na branch <code>{branch}</code>
        {handoff.key ? ` (${handoff.key})` : ''}.{' '}
        {screens.length > 0
          ? `${screens.length} tela${screens.length === 1 ? '' : 's'} do mapa de rotas ${screens.length === 1 ? 'foi tocada' : 'foram tocadas'}.`
          : 'O Spock não apontou nenhuma tela do mapa de rotas.'}
      </p>

      <section className={styles.section} aria-label="Telas afetadas">
        <h3 className={styles.subtitle}>Telas afetadas</h3>
        {screens.length > 0 ? (
          <ul className={styles.list}>
            {screens.map((screen) => (
              <li key={`${screen.path}|${screen.file}|${screen.line}`} className={styles.row}>
                <span className={styles.label}>
                  <code>{screen.path}</code>
                </span>
                <StatusChip tone={screen.reason === 'direct' ? 'info' : 'neutral'}>
                  {screen.reason === 'direct' ? 'Alterada' : 'Relacionada'}
                </StatusChip>
                {screen.param ? <span className={styles.note}>(tem parâmetro: pede escolher um registro)</span> : null}
              </li>
            ))}
          </ul>
        ) : (
          <p className={styles.note}>
            {routeMap.available
              ? 'O diff não toca nenhuma tela do mapa de rotas. O Spock não inventa uma.'
              : (routeMap.reason ?? 'Sem mapa de rotas.')}
          </p>
        )}
      </section>

      {journeys.length > 0 ? (
        <section className={styles.section} aria-label="Jornadas afetadas">
          <h3 className={styles.subtitle}>Jornadas afetadas</h3>
          <ul className={styles.list}>
            {journeys.map((journey) => (
              <li key={journey.id}>
                {journey.title}: {journey.screens.join(', ')}
              </li>
            ))}
          </ul>
          <p className={styles.note}>As jornadas agrupam as telas pelo começo do caminho; não são fluxos de negócio.</p>
        </section>
      ) : null}

      <section className={styles.section} aria-label="Cenários sugeridos">
        <h3 className={styles.subtitle}>Cenários sugeridos</h3>
        {scenarios.length > 0 ? (
          <ul className={styles.list}>
            {scenarios.map((scenario) => (
              <li key={scenario.id} className={styles.item}>
                <span className={styles.label}>{scenario.title}</span>
                <span className={styles.note}>
                  {originLabel(scenario.origin)}
                  {scenario.executable ? '' : ' · texto para você transformar em passos'}
                </span>
              </li>
            ))}
          </ul>
        ) : (
          <p className={styles.note}>
            Sem critérios de aceite nem telas detectadas: não há cenário a sugerir. Nada é inventado por modelo.
          </p>
        )}
      </section>

      <section className={styles.section} aria-label="Ambiente recomendado">
        <h3 className={styles.subtitle}>Ambiente recomendado</h3>
        <p className={styles.detail}>
          <strong>{environmentLabel(environment.recommended)}.</strong> {environment.reason}
        </p>
        {environment.baseUrlHint ? (
          <p className={styles.note}>
            Endereço provável: <code>{environment.baseUrlHint}</code>. {environment.baseUrlBasis}
          </p>
        ) : null}
      </section>

      <section className={styles.section} aria-label="O que o ambiente precisa">
        <h3 className={styles.subtitle}>O que o ambiente precisa</h3>
        {variables.length > 0 ? (
          <>
            <p className={styles.note}>
              Variáveis de ambiente que os arquivos de modelo declaram. Só os nomes aparecem: o Spock não lê o .env de
              verdade, não pede nem guarda os valores.
            </p>
            <ul className={styles.chips} aria-label="Variáveis de ambiente">
              {variables.map((variable) => (
                <li key={variable.name} className={styles.chip}>
                  <code>{variable.name}</code>
                  {variable.secret ? <StatusChip tone="warning">segredo</StatusChip> : null}
                </li>
              ))}
            </ul>
          </>
        ) : (
          <p className={styles.note}>Nenhum arquivo de modelo de variáveis foi encontrado.</p>
        )}
        {credentials.map((need) => (
          <p key={`${need.kind}|${need.reason}`} className={styles.detail}>
            <strong>Credencial de teste:</strong> {need.reason} Informe o usuário e a senha na avaliação: ficam só na
            memória do motor.
          </p>
        ))}
        {data.map((need) => (
          <p key={need.description} className={styles.detail}>
            <strong>Dados de teste:</strong> {need.description} <span className={styles.note}>({need.basis})</span>
          </p>
        ))}
      </section>

      <section className={styles.section} aria-label="Prontidão do ambiente local">
        <h3 className={styles.subtitle}>Prontidão do ambiente local</h3>
        {attention.length > 0 ? (
          <ul className={styles.list}>
            {attention.map((item) => (
              <li key={item.id} className={styles.item}>
                <span className={styles.row}>
                  <span className={styles.label}>{item.label}</span>
                  <StatusChip tone={statusChip(item.status).tone}>{statusChip(item.status).label}</StatusChip>
                </span>
                {item.detail ? <span className={styles.detail}>{item.detail}</span> : null}
                {item.fix ? <span className={styles.detail}>{item.fix}</span> : null}
              </li>
            ))}
          </ul>
        ) : (
          <p className={styles.note}>Tudo o que o Spock consegue conferir está pronto.</p>
        )}
        {readiness.limitations.map((limitation) => (
          <p key={limitation} className={styles.note}>
            {limitation}
          </p>
        ))}
      </section>

      {handoff.limitations.length > 0 ? (
        <details className={styles.limits}>
          <summary>O que o Spock não provou ({handoff.limitations.length})</summary>
          <ul className={styles.list}>
            {handoff.limitations.map((limitation) => (
              <li key={limitation} className={styles.note}>
                {limitation}
              </li>
            ))}
          </ul>
        </details>
      ) : null}
      {registeredReason ? <p className={styles.note}>{registeredReason}</p> : null}

      <div className={styles.actions}>
        <Button variant="contained" size="small" onClick={() => onOpenQa(prefillFrom(handoff, branch))}>
          Abrir no QA
        </Button>
        <RefreshButton label="Ler de novo" busy={refreshing} busyLabel="Lendo de novo…" onClick={onRefresh} />
      </div>
      <ReportLink client={client} handoff={handoff} branch={branch} />
    </>
  );
}

/** Só aparece se a pessoa abriu uma avaliação a partir deste cartão: liga à tarefa o relatório da execução, por hash. Não publica nada no PR. */
function ReportLink({ client, handoff, branch }: { client: EngineClient; handoff: QaHandoff; branch: string }) {
  const assessmentId = recallHandoffAssessment(handoff.projectId, branch);
  const action = useAction(() => undefined);
  if (!assessmentId || !handoff.taskId) return null;

  return (
    <div className={styles.report}>
      <Button
        variant="text"
        size="small"
        disabled={action.busy}
        onClick={() =>
          void action.run(
            () => linkQaReport(client, { projectId: handoff.projectId, taskId: handoff.taskId, assessmentId }),
            'Não foi possível ligar o relatório à tarefa.',
            { success: (link) => `Relatório ligado à tarefa (${link.hash.slice(0, 12)}).` }
          )
        }
      >
        {action.busy ? 'Ligando…' : 'Ligar o relatório do QA à tarefa'}
      </Button>
      {action.notice ? <InlineNotice tone="success">{action.notice.text}</InlineNotice> : null}
      {action.error ? <InlineNotice tone="danger">{action.error}</InlineNotice> : null}
    </div>
  );
}
