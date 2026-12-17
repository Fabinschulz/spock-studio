import type { ContextDelivery, DeliveryEvaluation } from '@/shared/schema';
import type { PipelineArtifact, PipelineTask } from '@/shared/schema/pipeline';

import { liveArtifact } from './cycle-stages';
import { evaluationGap, planLists } from './delivery-result-evaluation';
import {
  factCount,
  indicator,
  meaning,
  noData,
  plural,
  section,
  type DetailList,
  type Indicator,
  type Origin,
  type Polarity,
  type Reading,
  type ResultSection
} from './delivery-result-types';

/**
 * O que o painel de resultado lê dos artefatos do ciclo: mudança, impacto, testes, revisão, juízes, evals, contexto, conhecimento e PR.
 * O artefato guarda só tipo, hash e fatos curtos; por isso aqui há contagens, e nomes de arquivo só vêm da avaliação da entrega.
 */
type Evaluation = Reading<DeliveryEvaluation>;

const originOf = (artifact: PipelineArtifact): Origin => artifact.basis;

/** O passo dispensado para a tarefa vira "Não se aplica", nunca "Não executado". */
function dismissed(task: PipelineTask, stepId: string): boolean {
  const step = task.steps.find((item) => item.id === stepId);
  return step !== undefined && (step.applicability === 'dismissed' || step.state === 'skipped');
}

const NOT_CONFIRMED = 'Declarado pelo agente, não conferido pelo Spock.';

/** O indicador de um passo sem artefato: dispensado, ou nada registrado (`fallback` diz qual das duas faltas é). */
function absent(
  task: PipelineTask,
  stepId: string,
  spec: { id: string; label: string; help: string; fallback: 'not_run' | 'no_data'; note: string }
): Indicator {
  if (dismissed(task, stepId))
    return indicator({
      id: spec.id,
      label: spec.label,
      value: 'Não se aplica',
      origin: 'not_applicable',
      help: spec.help,
      note: 'O passo foi dispensado para esta tarefa.'
    });
  return indicator({
    id: spec.id,
    label: spec.label,
    value: spec.fallback === 'not_run' ? 'Não executado' : 'Sem dado',
    origin: spec.fallback,
    help: spec.help,
    note: spec.note
  });
}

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

// ----- Alterações ------------------------------------------------------------------------------------------------------------------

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

// ----- Qualidade -------------------------------------------------------------------------------------------------------------------

const REVIEW_VERDICT: Record<string, { text: string; polarity: Polarity }> = {
  approved: { text: 'aprovada', polarity: 'good' },
  approved_with_warnings: { text: 'aprovada com ressalvas', polarity: 'attention' },
  rejected: { text: 'reprovada', polarity: 'bad' },
  inconclusive: { text: 'inconclusiva', polarity: 'attention' },
  not_run: { text: 'não executada', polarity: 'attention' }
};

const verdictOf = (value: string | undefined) =>
  value === undefined ? null : (REVIEW_VERDICT[value] ?? { text: value, polarity: 'attention' as Polarity });

function testsIndicator(task: PipelineTask, evaluation: Evaluation): Indicator {
  const help = meaning(
    'O resultado dos testes automatizados que rodaram sobre a mudança, quando o Spock viu a execução.',
    'só conta testes que alguém autorizou rodar na revisão; teste passando não prova ausência de defeito, e o Spock não roda testes por conta própria.'
  );
  if (evaluation.state === 'ready' && evaluation.value.indicators.tests.state === 'measured') {
    const { execution, runs } = evaluation.value.indicators.tests;
    if (execution === 'passed' || execution === 'failed') {
      const failed = runs.filter((run) => run.state === 'failed').length;
      const passed = runs.filter((run) => run.state === 'passed').length;
      return indicator({
        id: 'tests',
        label: 'Testes',
        value:
          failed > 0
            ? `${failed} de ${plural(runs.length, 'execução', 'execuções')} falharam`
            : `${passed} de ${plural(runs.length, 'execução', 'execuções')} passaram`,
        origin: 'observed',
        polarity: failed > 0 ? 'bad' : 'good',
        help
      });
    }
  }
  const report = liveArtifact(task, (artifact) => artifact.kind === 'test_report');
  if (report) {
    const failed = report.facts.result === 'failed';
    if (report.basis === 'observed') {
      const runs = factCount(report.facts, 'runs');
      const failedRuns = factCount(report.facts, 'failed');
      const value =
        runs === null || failedRuns === null
          ? failed
            ? 'Testes falharam'
            : 'Testes passaram'
          : failedRuns > 0
            ? `${failedRuns} de ${plural(runs, 'execução', 'execuções')} falharam`
            : `${runs} de ${plural(runs, 'execução', 'execuções')} passaram`;
      return indicator({
        id: 'tests',
        label: 'Testes',
        value,
        origin: 'observed',
        polarity: failed ? 'bad' : 'good',
        help
      });
    }
    return indicator({
      id: 'tests',
      label: 'Testes',
      value: failed ? 'Declarado: falharam' : 'Declarado: passaram',
      origin: 'declared',
      polarity: failed ? 'bad' : 'neutral',
      help,
      note: NOT_CONFIRMED
    });
  }
  return absent(task, 'tests', {
    id: 'tests',
    label: 'Testes',
    help,
    fallback: 'not_run',
    note: 'O Spock não viu nenhuma execução de testes: ele não os roda nem sabe quem os rodou.'
  });
}

function pairingIndicator(evaluation: Evaluation): Indicator {
  const help = meaning(
    'Quantos arquivos de produção alterados têm um arquivo de teste alterado ao lado.',
    'não é cobertura de código: não mede quanto do código os testes exercitam, só se houve teste junto da mudança.'
  );
  const gap = evaluationGap(evaluation);
  if (gap) return noData('pairing', 'Arquivos de produção com teste', help, gap.note, gap.value);
  if (evaluation.state !== 'ready') return noData('pairing', 'Arquivos de produção com teste', help, 'Sem leitura.');
  const tests = evaluation.value.indicators.tests;
  if (tests.state !== 'measured')
    return noData(
      'pairing',
      'Arquivos de produção com teste',
      help,
      tests.reason ?? 'O motor não mediu este indicador.'
    );
  return indicator({
    id: 'pairing',
    label: 'Arquivos de produção com teste',
    value:
      tests.productionFilesChanged === 0
        ? 'Nenhum arquivo de produção alterado'
        : `${tests.productionWithTest} de ${tests.productionFilesChanged}`,
    origin: 'observed',
    polarity: 'neutral',
    help
  });
}

function reviewIndicator(task: PipelineTask, evaluation: Evaluation): Indicator {
  const help = meaning(
    'O parecer da revisão de código sobre a mudança e quantos achados ela registrou.',
    'a revisão automática lê o diff por regras escritas; não executa o código e não substitui a revisão de uma pessoa no PR.'
  );
  const review = liveArtifact(task, (artifact) => artifact.kind === 'review_report');
  if (!review)
    return absent(task, 'code_review', {
      id: 'review',
      label: 'Revisão de código',
      help,
      fallback: 'not_run',
      note: 'Nenhuma revisão de código foi registrada para esta tarefa.'
    });
  const verdict = verdictOf(review.facts.verdict);
  const code =
    evaluation.state === 'ready' && evaluation.value.indicators.code.state === 'measured'
      ? evaluation.value.indicators.code
      : null;
  const findings = code ? code.findings : factCount(review.facts, 'findings');
  const parts = [
    verdict ? `Revisão ${verdict.text}` : 'Revisão registrada',
    findings === null
      ? null
      : plural(findings, 'achado', 'achados') + (code && code.open > 0 ? ` (${code.open} em aberto)` : '')
  ].filter((part): part is string => part !== null);
  return indicator({
    id: 'review',
    label: 'Revisão de código',
    value: parts.join(' · '),
    origin: originOf(review),
    seenAt: review.registeredAt,
    polarity: code && code.open > 0 && verdict?.polarity === 'good' ? 'attention' : (verdict?.polarity ?? 'neutral'),
    help,
    note: review.basis === 'declared' ? NOT_CONFIRMED : null
  });
}

function unmeasured(id: string, label: string, what: string, limit: string, note: string): Indicator {
  return noData(id, label, meaning(what, limit), note);
}

export function qualitySection(task: PipelineTask, evaluation: Evaluation): ResultSection {
  return section('quality', 'Qualidade', 'O que testes, revisão e verificações mostraram sobre a mudança.', [
    testsIndicator(task, evaluation),
    pairingIndicator(evaluation),
    reviewIndicator(task, evaluation),
    unmeasured(
      'build',
      'Build',
      'Se o projeto compila com a mudança.',
      'sem registro do build, nada se afirma sobre compilar.',
      'O ciclo não registra o resultado do build separadamente.'
    ),
    unmeasured(
      'static',
      'Análise estática',
      'Os avisos de lint e de verificação de tipos sobre a mudança.',
      'sem registro, nada se afirma sobre a qualidade estática.',
      'O ciclo não registra o resultado da análise estática.'
    ),
    unmeasured(
      'code-coverage',
      'Cobertura de código',
      'A parte do código exercitada pelos testes.',
      'só existe quando uma ferramenta de cobertura mede de fato.',
      'Nenhuma ferramenta mede a cobertura de código neste ciclo.'
    )
  ]);
}

// ----- Inteligência ----------------------------------------------------------------------------------------------------------------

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

const SOURCE_LIST_LIMIT = 10;

function contextIndicator(task: PipelineTask): Indicator {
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

function knowledgeIndicator(task: PipelineTask): Indicator {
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

function judgesIndicator(task: PipelineTask, evaluation: Evaluation): Indicator {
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

function evalsIndicator(task: PipelineTask): Indicator {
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

// ----- Pull request ----------------------------------------------------------------------------------------------------------------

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
