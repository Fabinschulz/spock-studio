import type { ContextDelivery } from '@/shared/schema';
import type { PipelineTask } from '@/shared/schema/pipeline';

import { liveArtifact } from '../cycle-stages';
import { factCount, section, type DetailList, type Reading, type ResultSection } from '../delivery-result-types';
import type { Evaluation } from './artifact-reading';
import { contextIndicator, evalsIndicator, judgesIndicator, knowledgeIndicator } from './intelligence-indicators';

const SOURCE_LIST_LIMIT = 10;

function contextLists(context: Reading<ContextDelivery>): DetailList[] {
  if (context.state !== 'ready') return [];
  const { sources, omittedItems } = context.value;
  const shown = sources
    .slice(0, SOURCE_LIST_LIMIT)
    .map((item) => `${item.section}: ${item.ref} (${item.classification}, ${item.freshness})`);
  if (sources.length > SOURCE_LIST_LIMIT) shown.push(`… e mais ${sources.length - SOURCE_LIST_LIMIT}.`);
  return [
    { id: 'context-sources', title: 'Fontes entregues', items: shown },
    {
      id: 'context-omitted',
      title: 'Itens que ficaram de fora e por quê',
      items: omittedItems.map((item) => `${item.section}: ${item.ref}: ${item.reason}`)
    }
  ];
}

export function intelligenceSection(
  task: PipelineTask,
  evaluation: Evaluation,
  context: Reading<ContextDelivery>
): ResultSection {
  const indicators = [
    contextIndicator(task),
    knowledgeIndicator(task),
    judgesIndicator(task, evaluation),
    evalsIndicator(task)
  ];
  const opinions = evaluation.state === 'ready' ? evaluation.value.opinions : [];
  const gaps = indicators
    .filter((item) => item.origin === 'no_data' || item.origin === 'not_run')
    .map((item) => `${item.label}: ${item.note ?? item.value}`);
  const omittedWithoutReason =
    context.state !== 'ready' &&
    (() => {
      const found = liveArtifact(task, (artifact) => artifact.kind === 'context_package');
      return (found ? (factCount(found.facts, 'omitted') ?? 0) : 0) > 0;
    })();
  if (omittedWithoutReason) gaps.push('Itens de fora: o motivo de cada um não pôde ser lido agora.');
  return section(
    'intelligence',
    'Inteligência',
    'O que o agente recebeu, o que foi consultado e o que os juízes disseram.',
    indicators,
    [
      ...contextLists(context),
      {
        id: 'opinions',
        title: 'Pareceres dos juízes',
        items: opinions.map(
          (opinion) => `${opinion.judgeId} (${opinion.independence}): ${opinion.verdict}. ${opinion.reason}`
        )
      },
      { id: 'intelligence-gaps', title: 'Lacunas', items: gaps }
    ]
  );
}
