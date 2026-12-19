import type { WorkspaceListGroup } from '@/shared/components';
import type { ProjectKnowledge } from '@/shared/schema';

import { count } from './knowledge-text';

/** As áreas da tela Conhecimento: cada uma é um painel na área central. */
export type KnowledgeAreaId =
  'overview' | 'find' | 'files' | 'map' | 'external' | 'decisions' | 'approved' | 'library' | 'deliveries' | 'search';

export const DEFAULT_AREA: KnowledgeAreaId = 'overview';

/**
 * A lista lateral. O detalhe de cada item só aparece quando a leitura do conhecimento o traz: sem leitura, o item fica só
 * com o nome, nunca com um número inventado.
 */
export function knowledgeAreaGroups(knowledge: ProjectKnowledge | null): WorkspaceListGroup[] {
  const indexRead = knowledge?.indexState === 'read';
  return [
    {
      id: 'knows',
      label: 'O que o Spock sabe',
      items: [
        { id: 'overview', label: 'Visão geral' },
        { id: 'find', label: 'Buscar no conhecimento' },
        {
          id: 'files',
          label: 'Arquivos e índice',
          detail: knowledge
            ? `${count(knowledge.allowed, 'arquivo', 'arquivos')}${indexRead ? ` · ${knowledge.indexed} no índice` : ''}`
            : undefined
        },
        { id: 'map', label: 'Mapa do projeto' }
      ]
    },
    {
      id: 'sources',
      label: 'Fontes e decisões',
      items: [
        {
          id: 'external',
          label: 'Fontes externas',
          detail: knowledge ? count(knowledge.external.length, 'vinculada', 'vinculadas') : undefined
        },
        {
          id: 'decisions',
          label: 'Decisões registradas',
          detail: knowledge ? count(knowledge.memory.documents, 'decisão', 'decisões') : undefined
        }
      ]
    },
    {
      id: 'curation',
      label: 'Curadoria',
      items: [
        { id: 'approved', label: 'Conhecimento aprovado' },
        { id: 'library', label: 'Biblioteca compartilhada' }
      ]
    },
    {
      id: 'usage',
      label: 'Uso e rastreio',
      items: [
        { id: 'deliveries', label: 'Contexto entregue' },
        { id: 'search', label: 'Histórico de buscas' }
      ]
    }
  ];
}
