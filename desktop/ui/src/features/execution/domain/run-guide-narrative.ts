import { plural } from '@/shared/utils';

import type { AnalysisStep, Facts, Narrative, RunResult } from './run-guide-types';

export const NATURE =
  'Esta execução analisa o pedido: o Spock lê o projeto, monta um plano e avalia o impacto técnico. Ela não escreve nem altera código por conta própria; só grava algo se propuser uma ação e você aprovar.';

const RUNNING: Record<AnalysisStep, { headline: string; detail: string }> = {
  request: { headline: 'O Spock recebeu o pedido', detail: 'Está preparando a execução.' },
  context: {
    headline: 'O Spock está lendo o seu projeto',
    detail:
      'Procura nos arquivos do projeto os trechos que têm relação com o pedido. Ainda não montou o plano nem avaliou nada.'
  },
  plan: {
    headline: 'O Spock está montando o plano',
    detail: 'Define as etapas da análise a partir do pedido e do que encontrou no projeto.'
  },
  impact: {
    headline: 'O Spock está avaliando o impacto técnico',
    detail:
      'Cruza o plano com as stacks e os trechos encontrados para dizer quais áreas do projeto são afetadas e onde há risco.'
  },
  approval: {
    headline: 'O Spock está preparando a sua aprovação',
    detail: 'A análise está pronta e a execução vai pausar para você decidir.'
  },
  result: {
    headline: 'O Spock está concluindo',
    detail: 'Fecha o resumo e registra o resultado.'
  }
};

export function narrativeOf(
  facts: Facts,
  result: RunResult,
  step: AnalysisStep,
  pendingActions: number,
  weakMessages: string[]
): Narrative {
  if (facts.awaiting) {
    return {
      tone: 'info',
      live: 'waiting',
      headline: 'Aguardando a sua aprovação',
      detail:
        pendingActions > 0
          ? `A análise está pronta e o Spock propôs ${plural(pendingActions, 'ação', 'ações')}. Nada é gravado no projeto sem a sua escolha.`
          : 'A análise está pronta e pausou para você decidir. Não há ação proposta que grave arquivo: aprovar só libera a conclusão.',
      next:
        pendingActions > 0
          ? 'Marque o que o Spock pode fazer e clique em Aprovar. O que ficar sem marca não é executado.'
          : 'Clique em Aprovar para concluir a execução.'
    };
  }

  if (!facts.terminal) {
    return {
      tone: 'info',
      live: 'working',
      ...RUNNING[step],
      next: 'Nada por enquanto. A execução segue no motor mesmo que você troque de tela e fica registrada em Execuções.'
    };
  }

  const reviewResult =
    'Leia o impacto técnico e as evidências abaixo. O Spock não desenvolve a tarefa nesta execução: clique em “Implementar com o agente” para levar a análise a um agente (Claude Code, Cursor, Codex), que trabalha numa branch própria até o PR.';

  switch (facts.state) {
    case 'completed':
      return {
        tone: 'success',
        live: null,
        headline: 'Análise concluída',
        detail: 'O Spock leu o projeto, montou o plano e avaliou o impacto técnico.',
        next: reviewResult
      };
    case 'completed_with_limitations':
      return weakMessages.length === 0
        ? {
            tone: 'success',
            live: null,
            headline: 'Análise concluída',
            detail:
              '“Com limitações” aqui é um aviso do que ficou de fora (veja Limitações na aba Evidências e avaliação), não uma falha: a análise terminou.',
            next: reviewResult
          }
        : {
            tone: 'warning',
            live: null,
            headline: 'Análise concluída, mas parte dela ficou fraca',
            detail: weakMessages.join(' '),
            next: `${reviewResult} Confira as limitações na aba Evidências e avaliação antes de confiar no resultado.`
          };
    case 'failed':
      return {
        tone: 'danger',
        live: null,
        headline: 'O Spock não conseguiu terminar',
        detail: result?.error?.message ?? 'O motor parou antes de terminar a análise.',
        next: 'Veja o motivo abaixo e inicie o pedido de novo em Pedidos.'
      };
    case 'requires_intervention':
      return {
        tone: 'warning',
        live: null,
        headline: 'O Spock parou e precisa de você',
        detail: 'A execução não pôde seguir sozinha. As etapas abaixo mostram até onde chegou.',
        next: 'Resolva o que travou e inicie o pedido de novo em Pedidos.'
      };
    default:
      return {
        tone: 'info',
        live: null,
        headline: 'Execução cancelada',
        detail: 'A execução foi interrompida antes do fim. Nada foi gravado depois disso.',
        next: 'Se ainda precisa desta análise, inicie o pedido de novo em Pedidos.'
      };
  }
}
