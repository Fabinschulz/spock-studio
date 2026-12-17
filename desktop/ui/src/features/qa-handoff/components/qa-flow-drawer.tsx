import type { EngineClient } from '@/shared/api';
import { ErrorState, SkeletonList, StatusChip, type Tone } from '@/shared/components/ui';
import type { QaHandoff } from '@/shared/schema';
import { Drawer } from '@mariliz/ui-kit';

import { FLOW_STATE_LABEL, qaFlowLimits, qaFlowSteps, type FlowJira, type FlowStepState } from '../domain/flow';
import { recallHandoffAssessment } from '../domain/prefill';
import { useQaFlow } from '../hooks/use-qa-flow';
import type { QaFlowReading } from '../service/qa-handoff-api';
import styles from './qa-offer.module.scss';

const TONE: Record<FlowStepState, Tone> = {
  done: 'success',
  running: 'info',
  attention: 'warning',
  waiting: 'neutral',
  unavailable: 'neutral',
  unknown: 'warning'
};

/** Escrita no Jira só com conexão gravável; sem consulta, o estado é "não deu para conferir", nunca "indisponível". */
export function jiraOf(targets: QaFlowReading['targets']): FlowJira {
  if (targets === null) return { status: 'unknown' };
  if (targets.some((target) => target.writable)) return { status: 'ready' };
  return { status: 'none', reason: targets.find((target) => target.reason)?.reason ?? null };
}

interface QaFlowDrawerProps {
  open: boolean;
  onClose: () => void;
  client: EngineClient;
  projectId: string;
  branch: string;
  handoff: QaHandoff;
}

/**
 * As etapas dos testes de interface com o estado real de cada uma, num painel ao lado: a pessoa vê o andamento sem sair da execução.
 * O painel só lê; o que o Spock não faz aparece como limite, não como etapa.
 */
export function QaFlowDrawer({ open, onClose, client, projectId, branch, handoff }: QaFlowDrawerProps) {
  return (
    <Drawer
      anchor="right"
      open={open}
      onClose={onClose}
      title="Testes de interface (Playwright)"
      description="O que o Spock já fez e o que falta em cada etapa. Você continua nesta execução."
      closeLabel="Fechar as etapas"
    >
      <FlowBody client={client} projectId={projectId} branch={branch} handoff={handoff} />
    </Drawer>
  );
}

// A leitura só começa quando o painel abre: o corpo só existe com o painel aberto.
function FlowBody({ client, projectId, branch, handoff }: Omit<QaFlowDrawerProps, 'open' | 'onClose'>) {
  const resource = useQaFlow(client, projectId, recallHandoffAssessment(projectId, branch));

  if (resource.status === 'loading') return <SkeletonList label="Lendo o andamento dos testes…" rows={4} />;
  if (resource.status === 'error') {
    return <ErrorState onRetry={resource.reload}>Não consegui ler o andamento dos testes agora.</ErrorState>;
  }

  const { assessment, execution, publications, targets } = resource.value;
  const steps = qaFlowSteps({ handoff, assessment, execution, publications, jira: jiraOf(targets) });

  return (
    <div className={styles.drawerBody}>
      <ol className={styles.list} aria-label="Etapas dos testes de interface">
        {steps.map((step, index) => (
          <li key={step.id} className={styles.step}>
            <span className={styles.stepHead}>
              <span>
                {index + 1}. {step.label}
              </span>
              <StatusChip tone={TONE[step.state]}>{FLOW_STATE_LABEL[step.state]}</StatusChip>
            </span>
            <span className={styles.text}>{step.detail}</span>
          </li>
        ))}
      </ol>

      <section className={styles.section} aria-label="O que o Spock não faz">
        <h3 className={styles.subtitle}>O que o Spock não faz</h3>
        <ul className={styles.bullets}>
          {qaFlowLimits(handoff).map((limit) => (
            <li key={limit} className={styles.note}>
              {limit}
            </li>
          ))}
        </ul>
      </section>
    </div>
  );
}
