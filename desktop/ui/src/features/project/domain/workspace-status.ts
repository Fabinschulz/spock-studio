import type { HarnessStatus, ProjectArchitecture, ProjectKnowledge } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';

import { count } from './knowledge-text';

/**
 * As frases de uma linha sob o título das telas do projeto. Cada uma diz só o que a leitura da tela já trouxe; o que a
 * leitura não confirmou fica de fora, nunca vira número ou "tudo certo".
 */

export function harnessStatusText(harness: HarnessStatus): string {
  if (!harness.applied) return 'Harness ainda não aplicado';
  if (!harness.lockReadable) return 'Lock do Harness ilegível';
  const intact = count(harness.intact, 'componente íntegro', 'componentes íntegros');
  const attention = harness.modified + harness.missing;
  return attention > 0 ? `${intact}, ${count(attention, 'pede', 'pedem')} atenção` : intact;
}

export function knowledgeStatusText(knowledge: ProjectKnowledge): string {
  if (knowledge.indexState !== 'read') return 'Índice sem leitura agora';
  return `${count(knowledge.indexed, 'arquivo', 'arquivos')} no índice`;
}

/**
 * A avaliação gravada pelo agente não traz data própria: a única data que a tela tem é a da última análise do código, e é
 * ela que a frase diz, com esse nome.
 */
export function architectureStatusText(architecture: ProjectArchitecture, now?: number): string {
  const { assessment, report } = architecture;
  if (!assessment) return 'Sem avaliação ainda';
  const state = assessment.valid ? 'Avaliação conferida' : 'Avaliação com verificações falhando';
  return `${state} · código analisado ${formatEngineDate(report.analyzedAt, now)}`;
}
