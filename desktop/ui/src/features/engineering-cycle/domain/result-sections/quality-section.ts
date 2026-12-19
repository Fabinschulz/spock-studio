import type { PipelineTask } from '@/shared/schema/pipeline';

import { liveArtifact } from '../cycle-stages';
import { evaluationGap } from '../delivery-result-evaluation';
import {
  factCount,
  indicator,
  meaning,
  noData,
  plural,
  section,
  type Indicator,
  type ResultSection
} from '../delivery-result-types';
import { absent, NOT_CONFIRMED, originOf, type Evaluation } from './artifact-reading';
import { verdictOf } from './review-verdict';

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
