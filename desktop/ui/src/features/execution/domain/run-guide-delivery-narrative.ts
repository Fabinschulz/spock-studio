import type { AgentActivity, ProjectTaskDelivery } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';

import type { AgentPullRequest, DeliveryNarrative } from './run-guide-types';

/** Com a Implementação já concluída no ciclo, a tela diz o que foi lido e deixa de mandar levar a tarefa ao agente. */
export function implementedNarrative(delivery: ProjectTaskDelivery | null): DeliveryNarrative {
  const missed =
    delivery && delivery.pullRequests.length === 0
      ? ` O Spock ainda não achou o PR da tarefa. ${delivery.limitations.join(' ')}`.trimEnd()
      : '';
  return {
    tone: 'info',
    headline: 'Implementada pelo agente: falta conferir a entrega',
    detail: `O ciclo da tarefa já tem a Implementação concluída. O Spock não escreve o código: o agente implementou na branch da tarefa e o Spock leu o que ficou registrado.${missed}`,
    next: 'Veja no ciclo abaixo o que o Spock leu e o que o agente declarou. Quando houver PR, clique em “Procurar o PR” e confira a entrega: o Spock revisa as alterações da branch antes de você aprovar. O merge é sempre seu.'
  };
}

/** Tarefa impedida: a análise terminou, mas faltam respostas obrigatórias e o Spock não leva a tarefa ao agente enquanto isso. */
export function blockedNarrative(questions: number): DeliveryNarrative {
  const count = plural(questions, 'pergunta obrigatória', 'perguntas obrigatórias');
  return {
    tone: 'warning',
    headline: 'Tarefa impedida: faltam respostas antes de implementar',
    detail: `A análise terminou, mas a tarefa tem ${count} sem resposta. Sem essas informações o agente implementaria no escuro, então o Spock não libera a tarefa para ele.`,
    next: 'Responda as perguntas abaixo, ou copie o contexto e leve a quem sabe a resposta (analista, cliente, documentação). Quando todas estiverem respondidas, a tarefa fica liberada para implementar.'
  };
}

/** Depois da entrega ao agente, a frase do momento deixa de ser "análise concluída" e passa a ser "falta conferir". */
export function handedOffNarrative(delivery: ProjectTaskDelivery | null): DeliveryNarrative {
  const missed =
    delivery && delivery.pullRequests.length === 0
      ? ` O Spock ainda não achou o PR da tarefa. ${delivery.limitations.join(' ')}`.trimEnd()
      : '';
  return {
    tone: 'info',
    headline: 'Entregue ao agente: falta conferir a entrega',
    detail: `A análise terminou e o pedido foi levado ao agente. O Spock não vê o que o agente faz no editor ou no terminal: ele só reconhece o PR depois que o GitHub o sincroniza.${missed}`,
    next: 'Quando o agente avisar que terminou, clique em “Procurar o PR”. Com o PR achado, confira a entrega: o Spock revisa as alterações da branch antes de você aprovar. O merge é sempre seu.'
  };
}

function commitsText(agent: AgentActivity): string {
  const { commitsAhead, uncommittedFiles } = agent.work;
  const parts = [
    commitsAhead > 0 ? plural(commitsAhead, 'commit na branch', 'commits na branch') : 'nenhum commit ainda',
    uncommittedFiles > 0
      ? plural(uncommittedFiles, 'arquivo alterado sem commit', 'arquivos alterados sem commit')
      : null
  ];
  return parts.filter(Boolean).join(' e ');
}

function lastSignalText(agent: AgentActivity): string {
  return agent.lastSignalAt ? `Último sinal ${formatEngineDate(agent.lastSignalAt)}.` : 'Ainda sem nenhum sinal.';
}

/** A fronteira entre o Spock e a ferramenta externa, dita com as mesmas palavras onde quer que o agente apareça. */
export const AGENT_BLIND =
  'O Spock não vê dentro do agente: ele mostra o que o git, o GitHub e os avisos do próprio agente registraram.';

/** O agente que o motor viu, antes de existir PR: em andamento, parado, falhou, bloqueado ou concluído sem PR. */
export function agentNarrative(agent: AgentActivity): DeliveryNarrative | null {
  const who = agent.agent ?? 'O agente';
  const said = agent.summary ? ` Última frase dele: “${agent.summary}”.` : '';
  switch (agent.status) {
    case 'working':
      return {
        tone: 'info',
        headline: 'Implementação em andamento',
        detail: `${who} está trabalhando na branch da tarefa: ${commitsText(agent)}. ${lastSignalText(agent)}${said} ${AGENT_BLIND}`,
        next: 'Nada a fazer por enquanto. Esta tela se atualiza sozinha; quando houver PR, o Spock o mostra aqui e você confere a entrega.'
      };
    case 'stalled':
      return {
        tone: 'warning',
        headline: 'O agente parou de dar sinal: precisa de atenção',
        detail: `Faz mais de ${plural(agent.stallAfterMinutes, 'minuto', 'minutos')} que não há sinal do agente na branch (${commitsText(agent)}). ${lastSignalText(agent)}${said} Ele pode ter terminado sem avisar, travado ou estar esperando você no terminal. ${AGENT_BLIND}`,
        next: 'Abra o agente e veja o que houve. Se ele já terminou, clique em “Procurar o PR”.'
      };
    case 'failed':
      return {
        tone: 'danger',
        headline: 'O agente não conseguiu terminar',
        detail: `${who} avisou que falhou na tarefa (${commitsText(agent)}).${said} ${AGENT_BLIND}`,
        next: 'Veja o pedido ao agente e o que ele deixou na branch; você pode pedir de novo ao mesmo agente ou a outro.'
      };
    case 'blocked':
      return {
        tone: 'warning',
        headline: 'O agente parou esperando você',
        detail: `${who} avisou que não segue sem uma resposta sua (${commitsText(agent)}).${said} ${AGENT_BLIND}`,
        next: 'Responda ao agente no editor ou no terminal onde ele está rodando.'
      };
    case 'completed':
      return {
        tone: 'info',
        headline: 'Implementação concluída: falta o PR',
        detail: `${who} terminou a implementação (${commitsText(agent)}), mas o Spock ainda não achou o PR da branch.${said} ${AGENT_BLIND}`,
        next: 'Se o agente ainda não abriu o PR, peça a ele ou abra pelo Spock. Depois clique em “Procurar o PR” e confira a entrega. O merge é sempre seu.'
      };
    default:
      return null;
  }
}

/** O PR que o motor achou pela branch (ou que o agente declarou) antes de o Spock o sincronizar; numa tarefa empilhada a base não é a principal. */
export function agentPullRequestNarrative(agentPr: AgentPullRequest, agent: AgentActivity | null): DeliveryNarrative {
  const base = pullRequestNarrative({ number: agentPr.number, state: agentPr.state });
  const stacked =
    agent?.stacked && (agentPr.base ?? agent.baseBranch)
      ? ` Este PR é empilhado: a base dele é a branch ${agentPr.base ?? agent.baseBranch}, não a principal. Ele só entra depois do PR de baixo, e o merge é sempre seu.`
      : '';
  const declared =
    agentPr.state === 'declared'
      ? ' O agente informou este PR, mas o provedor ainda não o confirmou: confira o endereço antes de confiar.'
      : '';
  return { ...base, detail: `${base.detail}${declared}${stacked}` };
}

/** Só os checks lidos contam: sem leitura não se sabe se algum falhou, e a manchete não diz nada que não saiba. */
export function failedChecksOf(pr: { checks?: { read: boolean; failed: number } | null }): number {
  return pr.checks?.read ? pr.checks.failed : 0;
}

export function pullRequestNarrative(pr: {
  number: number | string;
  state: string;
  checks?: { read: boolean; failed: number; running: number } | null;
}): DeliveryNarrative {
  const next = 'Confira a entrega antes de aprovar o PR no GitHub. O merge é sempre seu.';
  const failed = failedChecksOf(pr);
  if (pr.state === 'open' && failed > 0) {
    const still =
      pr.checks && pr.checks.running > 0
        ? ` ${plural(pr.checks.running, 'outro ainda está', 'outros ainda estão')} rodando.`
        : '';
    return {
      tone: 'warning',
      headline: `PR #${pr.number} aberto: ${failed === 1 ? 'um check falhou' : `${failed} checks falharam`}`,
      detail: `O agente abriu o PR da tarefa e o GitHub mostra ${plural(failed, 'check que falhou', 'checks que falharam')}.${still} O Spock não sabe a causa: ela está no PR.`,
      next: 'Abra o PR e veja o que falhou antes de aprovar. Depois confira a entrega. O merge é sempre seu.'
    };
  }
  switch (pr.state) {
    case 'merged':
      return {
        tone: 'success',
        headline: `PR #${pr.number} mesclado: tarefa entregue`,
        detail: 'O agente abriu o PR e ele já foi mesclado. O Spock só lê o que o GitHub sincronizou.',
        next: 'Nada a fazer aqui. Abra o PR se quiser ver o que entrou.'
      };
    case 'closed':
      return {
        tone: 'warning',
        headline: `PR #${pr.number} foi fechado sem merge`,
        detail: 'O PR da tarefa foi fechado sem ser mesclado. O trabalho do agente não entrou no projeto.',
        next: 'Abra o PR para ver o motivo, ou entregue a tarefa ao agente de novo.'
      };
    case 'draft':
      return {
        tone: 'info',
        headline: `PR #${pr.number} em rascunho: o agente ainda não terminou`,
        detail: 'O agente abriu o PR como rascunho. Quando ele o marcar como pronto, confira a entrega.',
        next
      };
    default:
      return {
        tone: 'info',
        headline: `PR #${pr.number} aberto: falta conferir e mesclar`,
        detail: 'O agente abriu o PR da tarefa. O Spock mostra o que o GitHub sincronizou: checks e revisões.',
        next
      };
  }
}
