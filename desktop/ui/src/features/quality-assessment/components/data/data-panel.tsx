import type { EngineClient } from '@/shared/api';
import { InlineNotice, ResourceView } from '@/shared/components';

import { useTestData } from '../../hooks/use-data';
import styles from '../common/common.module.scss';
import { DataInventoryCard } from './data-inventory-card';
import { DataPlanCard } from './data-plan-card';
import { DataTargetCard, WriteCredentialsCard } from './data-target-card';

interface DataPanelProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
  closed: boolean;
  /** Algo mudou nos dados de teste: a avaliação e a lista ao lado também precisam ler de novo (a etapa "Dados de teste"). */
  onChanged: () => void;
}

/** Os dados de teste da avaliação: o banco marcado como de teste, a credencial de escrita, o plano de dados e o inventário. */
export function DataPanel({ client, projectId, assessmentId, closed, onChanged }: DataPanelProps) {
  const resource = useTestData(client, projectId, assessmentId);
  const reload = resource.reload;
  const changed = () => {
    reload();
    onChanged();
  };

  return (
    <div className={styles.stack}>
      <ResourceView
        resource={resource}
        loading="Lendo os dados de teste…"
        fallbackError="Não foi possível ler os dados de teste."
      >
        {(data) => (
          <>
            {closed ? (
              <InlineNotice tone="info">
                Esta avaliação foi cancelada: nada mais roda nela. Dá para apagar as linhas que sobraram.
              </InlineNotice>
            ) : null}
            <DataTargetCard
              client={client}
              projectId={projectId}
              assessmentId={assessmentId}
              data={data}
              closed={closed}
              onChanged={changed}
            />
            {data.target && data.writeCredentialRequired ? (
              <WriteCredentialsCard
                client={client}
                projectId={projectId}
                assessmentId={assessmentId}
                data={data}
                closed={closed}
                onChanged={changed}
              />
            ) : null}
            {data.target ? (
              <DataPlanCard
                client={client}
                projectId={projectId}
                assessmentId={assessmentId}
                data={data}
                closed={closed}
                onChanged={changed}
              />
            ) : null}
            <DataInventoryCard
              client={client}
              projectId={projectId}
              assessmentId={assessmentId}
              data={data}
              closed={false}
              onChanged={changed}
            />
            {data.limitations.length > 0 ? (
              <ul className={styles.list}>
                {data.limitations.map((limit) => (
                  <li key={limit} className={styles.muted}>
                    {limit}
                  </li>
                ))}
              </ul>
            ) : null}
          </>
        )}
      </ResourceView>
    </div>
  );
}
