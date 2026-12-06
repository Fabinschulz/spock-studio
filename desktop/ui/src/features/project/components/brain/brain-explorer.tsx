import type { EngineClient } from '@/shared/api';
import { ResourceView } from '@/shared/components';
import type { KnowledgeMap, ProjectKnowledge } from '@/shared/schema';

import type { KnowledgeAreaId } from '../../domain/knowledge-areas';
import { useBrainSources } from '../../hooks/use-brain-sources';
import styles from './brain.module.scss';
import { BrainWorkspace } from './brain-workspace';

interface ExplorerProps {
  client: EngineClient;
  projectId: string;
  projectName: string;
  knowledge: ProjectKnowledge;
  map: KnowledgeMap;
  onOpenArea: (area: KnowledgeAreaId) => void;
}

/**
 * A leitura do mapa para a exploração. Os arquivos de um módulo só são pedidos ao motor quando a pessoa o abre, e tudo é lido de
 * novo quando o índice muda (a leitura do conhecimento traz um `inspectedAt` novo a cada vez).
 */
export function BrainExplorer({ client, projectId, projectName, knowledge, map, onOpenArea }: ExplorerProps) {
  const sources = useBrainSources(client, projectId, knowledge.inspectedAt);
  const context = sources.context.status === 'ready' ? sources.context.value : null;

  return (
    <ResourceView
      resource={sources.overview}
      loading="Lendo os módulos do projeto…"
      fallbackError="Não foi possível ler os módulos do projeto."
    >
      {(answer) =>
        answer.overview ? (
          <BrainWorkspace
            projectName={projectName}
            knowledge={knowledge}
            map={map}
            overview={answer.overview}
            context={context}
            sources={sources}
            onOpenArea={onOpenArea}
            client={client}
            projectId={projectId}
            indexToken={knowledge.inspectedAt}
          />
        ) : (
          <p className={styles.counter}>
            {answer.state === 'unavailable'
              ? 'A inteligência local não está ligada, então os módulos não foram lidos.'
              : 'O projeto ainda não tem índice, então não há módulos para explorar.'}
          </p>
        )
      }
    </ResourceView>
  );
}
