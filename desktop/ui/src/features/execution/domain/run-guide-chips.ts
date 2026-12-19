import { isSucceededRun, type TaskPullRequest } from '@/shared/schema';
import { plural } from '@/shared/utils';

import type { Delivery, Facts, GuideChip, RunResult } from './run-guide-types';

const PR_STATE_LABEL: Record<string, string> = {
  draft: 'em rascunho',
  open: 'aberto',
  merged: 'mesclado',
  closed: 'fechado sem merge',
  declared: 'informado pelo agente'
};

function pullRequestChips(pr: TaskPullRequest): GuideChip[] {
  const state = PR_STATE_LABEL[pr.state] ?? pr.state;
  const chips: GuideChip[] = [
    {
      id: 'pr',
      label: `PR #${pr.number} ${state}`,
      tone: pr.state === 'merged' ? 'success' : pr.state === 'closed' ? 'warning' : 'neutral'
    }
  ];
  const checks = pr.checks;
  if (checks?.read && checks.total > 0) {
    chips.push(
      checks.failed > 0
        ? { id: 'checks', label: `${plural(checks.failed, 'check falhou', 'checks falharam')}`, tone: 'warning' }
        : checks.running > 0
          ? { id: 'checks', label: `${plural(checks.running, 'check rodando', 'checks rodando')}`, tone: 'neutral' }
          : { id: 'checks', label: 'Checks passaram', tone: 'success' }
    );
  }
  const reviews = pr.reviews;
  if (reviews) {
    if (reviews.changesRequested > 0) chips.push({ id: 'reviews', label: 'Mudanças pedidas', tone: 'warning' });
    else if (reviews.approved > 0)
      chips.push({ id: 'reviews', label: plural(reviews.approved, 'aprovação', 'aprovações'), tone: 'success' });
    else if (pr.state !== 'merged') chips.push({ id: 'reviews', label: 'Ninguém revisou o PR ainda', tone: 'neutral' });
  }
  return chips;
}

const AGENT_CHIP: Record<string, { label: string; tone: GuideChip['tone'] }> = {
  working: { label: 'Agente trabalhando', tone: 'neutral' },
  stalled: { label: 'Agente sem sinal', tone: 'warning' },
  completed: { label: 'Agente concluiu', tone: 'success' },
  failed: { label: 'Agente falhou', tone: 'warning' },
  blocked: { label: 'Agente esperando você', tone: 'warning' }
};

function agentChips({ agent, agentPr }: Delivery): GuideChip[] {
  const chips: GuideChip[] = [];
  const chip = agent ? AGENT_CHIP[agent.status] : undefined;
  if (chip) chips.push({ id: 'agent', ...chip });
  if (agent && agent.work.commitsAhead > 0)
    chips.push({ id: 'commits', label: plural(agent.work.commitsAhead, 'commit', 'commits'), tone: 'neutral' });
  if (agentPr) {
    chips.push({
      id: 'pr',
      label: `PR #${agentPr.number} ${PR_STATE_LABEL[agentPr.state] ?? agentPr.state}`,
      tone: agentPr.state === 'merged' ? 'success' : agentPr.state === 'closed' ? 'warning' : 'neutral'
    });
    if (agent?.stacked && agent.baseBranch)
      chips.push({ id: 'stacked', label: `Empilhado sobre ${agent.baseBranch}`, tone: 'warning' });
  }
  return chips;
}

export function chipsOf(facts: Facts, result: RunResult, delivery: Delivery): GuideChip[] {
  if (!facts.terminal || !result) return [];
  const chips: GuideChip[] = [
    facts.modelSeen
      ? { id: 'model', label: 'Com modelo', tone: 'success' }
      : { id: 'model', label: 'Sem modelo', tone: 'neutral' }
  ];
  if (isSucceededRun(facts.state)) {
    if (delivery.pr) chips.push(...pullRequestChips(delivery.pr), ...agentChips({ ...delivery, agentPr: null }));
    else if (delivery.agent || delivery.agentPr) chips.push(...agentChips(delivery));
    else if (delivery.implemented) chips.push({ id: 'handoff', label: 'Implementada pelo agente', tone: 'success' });
    else if (delivery.handedOff) chips.push({ id: 'handoff', label: 'Entregue ao agente', tone: 'success' });
  }
  const executed = (result.actions ?? []).filter((action) => action.status === 'executed').length;
  // "Nada alterado" fala desta execução, que só analisa; com a tarefa já implementada por um agente ele leria como "nada foi feito".
  if (executed > 0)
    chips.push({ id: 'changes', label: plural(executed, 'ação executada', 'ações executadas'), tone: 'success' });
  else if (!delivery.implemented) chips.push({ id: 'changes', label: 'Nada alterado', tone: 'neutral' });
  if (result.evidence.length > 0)
    chips.push({ id: 'evidence', label: plural(result.evidence.length, 'trecho', 'trechos'), tone: 'neutral' });
  return chips;
}
