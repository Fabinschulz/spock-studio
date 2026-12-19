import type { PipelineTask } from '@/shared/schema/pipeline';

import { liveArtifact } from '../cycle-stages';
import { factCount, indicator, meaning, plural, type Indicator, type Polarity } from '../delivery-result-types';
import { absent, NOT_CONFIRMED, originOf, type Evaluation } from './artifact-reading';
import { verdictOf } from './review-verdict';

const JUDGE_VERDICT: Record<string, string> = {
  approved: 'aprovado',
  approved_with_warnings: 'aprovado com ressalvas',
  rejected: 'reprovado',
  inconclusive: 'inconclusivo',
  not_run: 'não executado'
};

const EVAL_RESULT: Record<string, { text: string; polarity: Polarity }> = {
  passed: { text: 'passaram', polarity: 'good' },
  failed: { text: 'falharam', polarity: 'bad' },
  incomplete: { text: 'incompletos', polarity: 'attention' }
};

export function contextIndicator(task: PipelineTask): Indicator {
  const help = meaning(
    'Quantas fontes do projeto o Spock entregou ao agente como contexto e quantos itens ficaram de fora.',
    'o motor guarda a origem e o hash, não o texto; entregar uma fonte não prova que o agente a usou, e a ordem de relevância da busca não é probabilidade de acerto.'
  );
  const context = liveArtifact(task, (artifact) => artifact.kind === 'context_package');
  if (!context)
    return absent(task, 'context', {
      id: 'context',
      label: 'Contexto recuperado',
      help,
      fallback: 'no_data',
      note: 'Nenhuma entrega de contexto foi registrada para esta tarefa.'
    });
  const sources = factCount(context.facts, 'sources');
  const omitted = factCount(context.facts, 'omitted');
  return indicator({
    id: 'context',
    label: 'Contexto recuperado',
    value:
      sources === null
        ? 'Entrega de contexto registrada'
        : `${plural(sources, 'fonte entregue', 'fontes entregues')} · ${omitted ?? 0} de fora`,
    origin: originOf(context),
    seenAt: context.registeredAt,
    polarity: omitted !== null && omitted > 0 ? 'attention' : 'neutral',
    help,
    note: context.basis === 'declared' ? NOT_CONFIRMED : null
  });
}

export function knowledgeIndicator(task: PipelineTask): Indicator {
  const help = meaning(
    'Quantos itens do conhecimento aprovado do projeto e quantas decisões registradas a entrega de contexto trouxe.',
    'diz o que foi consultado, não que o agente seguiu; conhecimento ausente não é erro, só não havia o que consultar.'
  );
  const knowledge = liveArtifact(task, (artifact) => artifact.kind === 'knowledge_refs');
  if (!knowledge)
    return absent(task, 'knowledge', {
      id: 'knowledge',
      label: 'Conhecimento consultado',
      help,
      fallback: 'no_data',
      note: 'Nenhum conhecimento aprovado nem decisão foi registrado para esta tarefa.'
    });
  const items = factCount(knowledge.facts, 'knowledge');
  const decisions = factCount(knowledge.facts, 'decisions');
  return indicator({
    id: 'knowledge',
    label: 'Conhecimento consultado',
    value:
      items === null && decisions === null
        ? 'Conhecimento registrado'
        : `${plural(items ?? 0, 'item aprovado', 'itens aprovados')} · ${plural(decisions ?? 0, 'decisão', 'decisões')}`,
    origin: originOf(knowledge),
    seenAt: knowledge.registeredAt,
    help,
    note: knowledge.basis === 'declared' ? NOT_CONFIRMED : null
  });
}

export function judgesIndicator(task: PipelineTask, evaluation: Evaluation): Indicator {
  const help = meaning(
    'O parecer final dos juízes da revisão e quantos deles rodaram. Cada juiz é uma regra escrita; o de modelo só entra se a pessoa pediu.',
    'parecer de juiz é leitura do diff, e a de modelo é subjetiva: nenhum dos dois garante que o código funciona.'
  );
  const judges = liveArtifact(task, (artifact) => artifact.kind === 'judge_verdict');
  const opinions = evaluation.state === 'ready' ? evaluation.value.opinions : [];
  if (!judges && opinions.length === 0)
    return absent(task, 'judges', {
      id: 'judges',
      label: 'Juízes',
      help,
      fallback: 'not_run',
      note: 'Nenhum juiz deu parecer sobre esta tarefa.'
    });
  if (!judges)
    return indicator({
      id: 'judges',
      label: 'Juízes',
      value: `${plural(opinions.length, 'parecer', 'pareceres')} na avaliação`,
      origin: 'observed',
      help
    });
  const ran = factCount(judges.facts, 'ran');
  const notRun = factCount(judges.facts, 'not_run');
  const model = factCount(judges.facts, 'model') ?? 0;
  const verdict = judges.facts.verdict ? (JUDGE_VERDICT[judges.facts.verdict] ?? judges.facts.verdict) : null;
  const final = verdictOf(judges.facts.verdict);
  const base = verdict ? `Parecer final ${verdict}` : 'Parecer registrado';
  const count =
    ran === null ? '' : ` · ${plural(ran, 'juiz rodou', 'juízes rodaram')}${notRun ? `, ${notRun} não` : ''}`;
  return indicator({
    id: 'judges',
    label: 'Juízes',
    value: base + count,
    origin: originOf(judges),
    seenAt: judges.registeredAt,
    // Com juiz de modelo no meio, o parecer é opinião: nunca vira verde.
    polarity: model > 0 ? 'neutral' : (final?.polarity ?? 'neutral'),
    help,
    note:
      judges.basis === 'declared'
        ? NOT_CONFIRMED
        : model > 0
          ? 'Inclui juiz de modelo: avaliação subjetiva, não uma garantia.'
          : null
  });
}

export function evalsIndicator(task: PipelineTask): Indicator {
  const help = meaning(
    'O resultado dos evals de conformidade do projeto na última validação.',
    'são evals do projeto, não da mudança: dizem se o projeto segue as próprias regras, não se esta mudança está correta.'
  );
  const evals = liveArtifact(task, (artifact) => artifact.kind === 'eval_report');
  if (!evals)
    return absent(task, 'evals', {
      id: 'evals',
      label: 'Evals do projeto',
      help,
      fallback: 'not_run',
      note: 'Nenhuma validação de conformidade do projeto foi lida depois da mudança.'
    });
  const result = evals.facts.result ? (EVAL_RESULT[evals.facts.result] ?? null) : null;
  const passed = factCount(evals.facts, 'passed');
  const failed = factCount(evals.facts, 'failed');
  const notRun = factCount(evals.facts, 'not_run');
  const counts =
    passed === null && failed === null && notRun === null
      ? ''
      : ` (${passed ?? 0} passaram, ${failed ?? 0} falharam, ${notRun ?? 0} sem rodar)`;
  return indicator({
    id: 'evals',
    label: 'Evals do projeto',
    value: `${result ? `Evals ${result.text}` : 'Evals registrados'}${counts}`,
    origin: originOf(evals),
    seenAt: evals.registeredAt,
    polarity: result?.polarity ?? 'neutral',
    help,
    note: evals.basis === 'declared' ? NOT_CONFIRMED : 'Escopo do projeto, não da mudança.'
  });
}
