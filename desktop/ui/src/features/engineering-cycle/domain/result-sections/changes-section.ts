import type { PipelineTask } from '@/shared/schema/pipeline';

import { liveArtifact } from '../cycle-stages';
import { planLists } from '../delivery-result-evaluation';
import { factCount, indicator, meaning, plural, section, type ResultSection } from '../delivery-result-types';
import { absent, NOT_CONFIRMED, originOf, type Evaluation } from './artifact-reading';

/**
 * A leitura das alterações é mais velha que o pull request: o PR nasceu de commits que ela não viu. Quem lê "0 arquivos em commits" ao
 * lado de um PR aberto precisa saber que o número pode ser anterior a eles.
 */
export function changeReadingIsStale(task: PipelineTask): boolean {
  const change = liveArtifact(task, (artifact) => artifact.kind === 'change_set');
  const pullRequest = liveArtifact(task, (artifact) => artifact.kind === 'pull_request');
  return (
    change !== null && pullRequest !== null && Date.parse(pullRequest.registeredAt) > Date.parse(change.registeredAt)
  );
}

export const STALE_CHANGE_NOTE =
  'Esta leitura é anterior ao pull request: os commits podem ter mudado depois dela. Atualizar o ciclo não refaz a leitura das alterações.';

export function changesSection(task: PipelineTask, evaluation: Evaluation): ResultSection {
  const changeHelp = meaning(
    'Quantos arquivos a branch da tarefa tem a mais que a base (em commits) e quantos ainda estão sem commit na worktree.',
    'o registro do ciclo guarda só contagens: não diz quais arquivos foram criados e quais modificados, nem se a mudança resolve o pedido.'
  );
  const change = liveArtifact(task, (artifact) => artifact.kind === 'change_set');
  const committed = change ? factCount(change.facts, 'committed') : null;
  const uncommitted = change ? factCount(change.facts, 'uncommitted') : null;
  const changeIndicator = change
    ? indicator({
        id: 'change-set',
        label: 'Arquivos alterados',
        value:
          committed === null && uncommitted === null
            ? 'Mudança registrada'
            : `${plural(committed ?? 0, 'arquivo', 'arquivos')} em commits · ${uncommitted ?? 0} ainda sem commit`,
        origin: originOf(change),
        seenAt: change.registeredAt,
        help: changeHelp,
        note:
          [change.basis === 'declared' ? NOT_CONFIRMED : null, changeReadingIsStale(task) ? STALE_CHANGE_NOTE : null]
            .filter((part): part is string => part !== null)
            .join(' ') || null
      })
    : absent(task, 'implementation', {
        id: 'change-set',
        label: 'Arquivos alterados',
        help: changeHelp,
        fallback: 'no_data',
        note: 'O Spock ainda não leu nenhuma mudança na branch da tarefa.'
      });

  const impactHelp = meaning(
    'Quantos arquivos o mapa de impacto analisou, quantos dependentes dele achou e quantos testes relacionados.',
    'vem do índice do projeto: não enxerga o que o índice não conhece e não prova que nada mais foi afetado.'
  );
  const impact = liveArtifact(task, (artifact) => artifact.kind === 'impact_map');
  const targets = impact ? factCount(impact.facts, 'targets') : null;
  const impactIndicator = impact
    ? indicator({
        id: 'impact',
        label: 'Impacto',
        value:
          targets === null
            ? 'Mapa de impacto registrado'
            : `${plural(targets, 'arquivo analisado', 'arquivos analisados')} · ${plural(factCount(impact.facts, 'dependents') ?? 0, 'dependente', 'dependentes')} · ${plural(factCount(impact.facts, 'tests') ?? 0, 'teste relacionado', 'testes relacionados')}`,
        origin: originOf(impact),
        seenAt: impact.registeredAt,
        help: impactHelp,
        note: impact.basis === 'declared' ? NOT_CONFIRMED : null
      })
    : absent(task, 'impact', {
        id: 'impact',
        label: 'Impacto',
        help: impactHelp,
        fallback: 'no_data',
        note: 'Nenhum mapa de dependentes foi registrado para esta tarefa.'
      });

  return section(
    'changes',
    'Alterações',
    'O que mudou no código e o que a mudança alcança.',
    [changeIndicator, impactIndicator],
    planLists(evaluation)
  );
}
