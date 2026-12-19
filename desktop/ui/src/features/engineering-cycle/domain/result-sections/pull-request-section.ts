import type { PipelineTask } from '@/shared/schema/pipeline';

import { liveArtifact } from '../cycle-stages';
import { indicator, meaning, noData, section, type ResultSection } from '../delivery-result-types';
import { absent, NOT_CONFIRMED, originOf } from './artifact-reading';

const PR_STATE: Record<string, string> = {
  draft: 'rascunho',
  open: 'aberto',
  merged: 'mesclado',
  closed: 'fechado'
};

export function pullRequestSection(task: PipelineTask): ResultSection {
  const help = meaning(
    'O pull request ligado à tarefa: o estado que o Spock leu e as branches de origem e destino.',
    'aprovar e mesclar acontecem no provedor; o Spock só mostra o estado e nunca mescla.'
  );
  const link = task.pullRequest;
  const artifact = liveArtifact(task, (item) => item.kind === 'pull_request');
  if (!link && !artifact) {
    return section('pullRequest', 'Pull request', 'Onde a mudança foi proposta.', [
      absent(task, 'pr_prepare', {
        id: 'pr',
        label: 'Pull request',
        help,
        fallback: 'no_data',
        note: 'Nenhum pull request está ligado a esta tarefa.'
      })
    ]);
  }
  const state = artifact?.facts.state;
  const stateText = state ? (PR_STATE[state] ?? state) : null;
  const draft = artifact?.facts.draft === 'true' && state !== 'draft';
  const stateIndicator = artifact
    ? indicator({
        id: 'pr-state',
        label: link ? `Pull request #${link.number}` : 'Pull request',
        value: stateText
          ? `${stateText[0]!.toUpperCase()}${stateText.slice(1)}${draft ? ' (rascunho)' : ''}`
          : 'Registrado',
        origin: originOf(artifact),
        seenAt: artifact.registeredAt,
        help,
        note: artifact.basis === 'declared' ? NOT_CONFIRMED : null
      })
    : indicator({
        id: 'pr-state',
        label: `Pull request #${link!.number}`,
        value: 'Ligado à tarefa',
        origin: 'no_data',
        help,
        note: 'O estado do pull request ainda não foi lido pelo Spock.'
      });
  const sourceIndicator = task.branch
    ? indicator({
        id: 'pr-source',
        label: 'Branch de origem',
        value: task.branch,
        origin: 'observed',
        help: meaning(
          'A branch em que a tarefa foi implementada.',
          'é a branch ligada à tarefa, não a que o provedor mostra se alguém a trocou.'
        )
      })
    : noData('pr-source', 'Branch de origem', help, 'A tarefa não tem branch ligada.');
  const targetIndicator = noData(
    'pr-target',
    'Branch de destino',
    meaning(
      'A branch em que o pull request pede para entrar.',
      'o registro do ciclo não guarda o destino: só o provedor o diz.'
    ),
    'O ciclo não guarda a branch de destino; abra o pull request no provedor para ver.'
  );
  return section(
    'pullRequest',
    'Pull request',
    'Onde a mudança foi proposta.',
    [stateIndicator, sourceIndicator, targetIndicator],
    [],
    link?.url ?? null
  );
}
