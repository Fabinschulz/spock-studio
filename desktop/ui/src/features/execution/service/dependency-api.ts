import type { EngineClient } from '@/shared/api';
import { knowledgeGraphSchema, type KnowledgeGraph } from '@/shared/schema';

import { buildFileDependencies, moduleOf, type FileDependencies } from '../domain/impact-dependencies';

export type DependencyReading = { state: 'read'; files: FileDependencies[] } | { state: 'unavailable' | 'notIndexed' };

type ModuleDetail = NonNullable<KnowledgeGraph['module']>;

/**
 * As relações dos arquivos pelo mapa do projeto: uma leitura dos módulos e uma de cada módulo que tem algum dos arquivos.
 * Só lê o índice; com a inteligência local desligada o motor responde `unavailable`, sem ligá-la.
 */
export async function readDependencies(
  client: EngineClient,
  projectId: string,
  paths: readonly string[]
): Promise<DependencyReading> {
  const graph = await client.request('engineering.knowledge.graph', { projectId }, knowledgeGraphSchema);
  if (graph.state !== 'read' || graph.overview === null) {
    return { state: graph.state === 'read' ? 'notIndexed' : graph.state };
  }
  const moduleIds = graph.overview.modules.map((item) => item.id);
  const needed = [...new Set(paths.map((path) => moduleOf(path, moduleIds)).filter((id) => id !== null))];
  const loaded = await Promise.all(
    needed.map(async (module) => {
      const detail = await client.request('engineering.knowledge.graph', { projectId, module }, knowledgeGraphSchema);
      return [module, detail.module] as const;
    })
  );
  const details = new Map<string, ModuleDetail>();
  for (const [module, detail] of loaded) if (detail) details.set(module, detail);
  return { state: 'read', files: buildFileDependencies(paths, moduleIds, details) };
}
