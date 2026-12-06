import type { EngineClient } from '@/shared/api';
import type {
  DecisionSummary,
  HarnessCatalog,
  HarnessRevisions,
  HarnessStatus,
  KnowledgeSeries,
  KnowledgeView,
  SharedView
} from '@/shared/schema';

import { readRegistry, readSharedLibrary } from './knowledge-registry-api';
import { readCatalog, readDecisions, readHarness, readKnowledgeSeries, readRevisions } from './project-api';

/** O que o mapa junta além do índice. Um domínio que não leu vem nulo: o mapa diz que falta, não finge que está vazio. */
export interface BrainContext {
  registry: KnowledgeView[] | null;
  shared: SharedView[] | null;
  decisions: DecisionSummary[] | null;
  /** O lock do Harness. Sem ele o mapa não tem Harness; o catálogo e as revisões só enriquecem os componentes. */
  harness: HarnessStatus | null;
  catalog: HarnessCatalog | null;
  revisions: HarnessRevisions | null;
  /** Commits por mês, para a vista Evolução. Nulo quando a leitura falhou; o estado `unavailable` ou `notIndexed` vem dentro dela. */
  series: KnowledgeSeries | null;
}

const settled = <T>(result: PromiseSettledResult<T>): T | null => (result.status === 'fulfilled' ? result.value : null);

/** Cada leitura é um acréscimo ao mapa: se uma falha, as outras seguem e só aquele domínio fica de fora. */
export async function readBrainContext(client: EngineClient, projectId: string): Promise<BrainContext> {
  const [registry, shared, decisions, harness, catalog, revisions, series] = await Promise.allSettled([
    readRegistry(client, projectId),
    readSharedLibrary(client),
    readDecisions(client, projectId),
    readHarness(client, projectId),
    readCatalog(client, projectId),
    readRevisions(client, projectId),
    readKnowledgeSeries(client, projectId)
  ]);
  return {
    registry: settled(registry),
    shared: settled(shared),
    decisions: settled(decisions),
    harness: settled(harness),
    catalog: settled(catalog),
    revisions: settled(revisions),
    series: settled(series)
  };
}
