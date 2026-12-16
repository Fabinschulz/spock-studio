import type { HubEntry } from '@/features/connections-hub';
import type { AiTool } from '@/shared/schema';
import { describeProfiles, type UsageProfileId } from '@/shared/usage-profile';

import { connectionCounts } from './connection-order';

export type SummaryState = 'done' | 'pending' | 'unknown';

export interface SummaryRow {
  id: 'profile' | 'project' | 'connections' | 'model';
  label: string;
  state: SummaryState;
  text: string;
}

export interface SummaryInput {
  profiles: readonly UsageProfileId[];
  projectName: string | null;
  /** Nulo quando o motor não respondeu: a linha diz que não deu para ler, não que falta. */
  connections: readonly HubEntry[] | null;
  modelConfigured: boolean | null;
  /** Os agentes instalados que o Spock liga pelo MCP; nulo sem resposta. */
  agents: readonly AiTool[] | null;
}

/** Basta um caminho para a IA: chave de provedor ou agente instalado. Também serve à preparação da primeira abertura. */
export function modelRow(modelConfigured: boolean | null, agents: readonly AiTool[] | null): SummaryRow {
  const base = { id: 'model' as const, label: 'Modelo de IA' };
  const ways = [
    modelConfigured ? 'chave de provedor configurada' : null,
    agents && agents.length > 0 ? `agente instalado (${agents.map((agent) => agent.name).join(', ')})` : null
  ].filter((way): way is string => way !== null);
  if (ways.length > 0) return { ...base, state: 'done', text: `Pronto: ${ways.join(' e ')}.` };
  if (modelConfigured === null || agents === null)
    return { ...base, state: 'unknown', text: 'Não foi possível conferir agora.' };
  return {
    ...base,
    state: 'pending',
    text: 'Nenhum ainda. Sem chave nem agente, o Spock lê o projeto, mas não conversa com IA.'
  };
}

/** Pendência aqui é informação, não bloqueio: nenhuma linha impede de concluir. */
export function summaryRows({
  profiles,
  projectName,
  connections,
  modelConfigured,
  agents
}: SummaryInput): SummaryRow[] {
  const counts = connections ? connectionCounts(connections) : null;
  return [
    profiles.length > 0
      ? { id: 'profile', label: 'Perfil', state: 'done', text: describeProfiles(profiles) }
      : {
          id: 'profile',
          label: 'Perfil',
          state: 'pending',
          text: 'Não escolhido: o menu mostra tudo e as sugestões ficam na ordem de sempre.'
        },
    projectName
      ? { id: 'project', label: 'Projeto', state: 'done', text: projectName }
      : {
          id: 'project',
          label: 'Projeto',
          state: 'pending',
          text: 'Nenhum. Perguntas gerais funcionam sem projeto; escolha um quando quiser.'
        },
    counts === null
      ? { id: 'connections', label: 'Conexões', state: 'unknown', text: 'Não foi possível ler agora.' }
      : counts.ready === 0 && counts.attention === 0
        ? { id: 'connections', label: 'Conexões', state: 'pending', text: 'Nenhuma conectada.' }
        : {
            id: 'connections',
            label: 'Conexões',
            state: counts.attention > 0 ? 'pending' : 'done',
            text: [
              counts.ready > 0 ? `${counts.ready} ${counts.ready === 1 ? 'pronta' : 'prontas'}` : null,
              counts.attention > 0 ? `${counts.attention} pedindo atenção` : null
            ]
              .filter(Boolean)
              .join(', ')
          },
    modelRow(modelConfigured, agents)
  ];
}
