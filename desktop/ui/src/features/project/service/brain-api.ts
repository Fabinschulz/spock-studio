import type { EngineClient } from '@/shared/api';
import type { DecisionSummary, KnowledgeView, SharedView } from '@/shared/schema';

import { readRegistry, readSharedLibrary } from './knowledge-registry-api';
import { readDecisions } from './project-api';

/** O que o mapa junta além do índice. Um domínio que não leu vem nulo: o mapa diz que falta, não finge que está vazio. */
export interface BrainContext {
  registry: KnowledgeView[] | null;
  shared: SharedView[] | null;
  decisions: DecisionSummary[] | null;
}

const settled = <T>(result: PromiseSettledResult<T>): T | null => (result.status === 'fulfilled' ? result.value : null);

/** Cada leitura é um acréscimo ao mapa: se uma falha, as outras seguem e só aquele domínio fica de fora. */
export async function readBrainContext(client: EngineClient, projectId: string): Promise<BrainContext> {
  const [registry, shared, decisions] = await Promise.allSettled([
    readRegistry(client, projectId),
    readSharedLibrary(client),
    readDecisions(client, projectId)
  ]);
  return { registry: settled(registry), shared: settled(shared), decisions: settled(decisions) };
}
