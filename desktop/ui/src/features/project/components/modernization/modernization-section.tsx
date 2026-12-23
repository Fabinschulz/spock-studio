import { RefreshButton } from '@/shared/components/ui/molecules';
import type { EngineClient } from '@/shared/api';
import { Disclosure, PageSection, ResourceView, StatusBadge } from '@/shared/components';
import type { ProjectModernization } from '@/shared/schema';

import type { ModernizationResource } from '../../hooks/use-architecture';
import { PLAN_LIFECYCLE, planLifecycle } from '../../domain/modernization-plan';
import styles from './modernization.module.scss';
import { SUPPORT_ICON } from './modernization-labels';
import { VersionsPanel } from './modernization-versions';
import { DestinationPanel } from './modernization-destination';
import { PlanView, RequestPlanGuide } from './modernization-plan';

/**
 * No modo Sessão: o agente propõe passos pequenos a partir da avaliação, o Spock confere sem modelo e a pessoa aprova
 * ou recusa cada um. A decisão vai para a memória de decisões do projeto e vale só para o texto do passo como foi lido.
 */
export function ModernizationSection({
  client,
  projectId,
  modernization
}: {
  client: EngineClient;
  projectId: string;
  modernization: ModernizationResource;
}) {
  return (
    <PageSection
      title="Plano de modernização"
      description="Versões atrás da recomendada e passos pequenos. Você aprova; o agente só executa o aprovado."
      action={<RefreshButton label="Ler de novo" onClick={modernization.reload} />}
    >
      <ResourceView
        resource={modernization}
        loading="Lendo o plano de modernização…"
        fallbackError="Não foi possível ler o plano de modernização."
      >
        {(value) => (
          <ModernizationView client={client} projectId={projectId} value={value} onChange={modernization.reload} />
        )}
      </ResourceView>
    </PageSection>
  );
}

function ModernizationView({
  client,
  projectId,
  value,
  onChange
}: {
  client: EngineClient;
  projectId: string;
  value: ProjectModernization;
  onChange: () => void;
}) {
  const lifecycle = planLifecycle(value);
  const meta = PLAN_LIFECYCLE[lifecycle];

  return (
    <div className={styles.stack}>
      <div className={styles.head}>
        <div className={styles.headMain}>
          <StatusBadge tone={meta.tone} icon={SUPPORT_ICON[meta.tone]}>
            {meta.label}
          </StatusBadge>
          <p className={styles.lead}>{meta.hint}</p>
          <p className={styles.path}>{value.planPath}</p>
        </div>
      </div>

      <VersionsPanel versions={value.versions} />

      <DestinationPanel client={client} projectId={projectId} />

      {value.plan ? (
        <PlanView client={client} projectId={projectId} modernization={value} onChange={onChange} />
      ) : (
        <RequestPlanGuide path={value.planPath} />
      )}

      {value.plan ? (
        <Disclosure summary="Pedir um novo plano">
          <RequestPlanGuide path={value.planPath} />
        </Disclosure>
      ) : null}
    </div>
  );
}
