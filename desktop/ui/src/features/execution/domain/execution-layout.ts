import type { WorkflowSnapshot } from '@/shared/schema';

import type { ExecutionGlanceCounts } from './execution-readings';
import { weakLimitations } from './run-guide-facts';

export type ExecutionTab = 'summary' | 'evidence' | 'details';
export type ExecutionTabItem = { id: ExecutionTab; label: string; badge?: number };

/** Fase da execução: controla a animação do ledger e se ele fica aberto como trilha viva. */
export type LedgerPhase = 'idle' | 'working' | 'waiting' | 'done';

type Result = WorkflowSnapshot['result'];

export type ExecutionLayout = {
  showEvidence: boolean;
  showVerification: boolean;
  showLimitations: boolean;
  showUsage: boolean;
  showObservability: boolean;
  ledgerPhase: LedgerPhase;
  /** Enquanto a execução anda, as etapas são o que se acompanha e ficam no Resumo; depois de pronta, viram detalhe técnico. */
  liveLedger: boolean;
  hasEvidenceTab: boolean;
  hasDetailsTab: boolean;
  /** Quantas limitações afetam o resultado (as informativas não contam). */
  affectingLimitations: number;
  tabs: ExecutionTabItem[];
};

type Counts = { stages: number; timeline: number; evidence: number };

function ledgerPhaseOf(state: string, stages: number): LedgerPhase {
  if (state === 'awaiting_approval') return 'waiting';
  if (state === 'running') return 'working';
  return stages > 0 ? 'done' : 'idle';
}

/** O que a tela mostra e quais abas existem, a partir do que o motor registrou: ausência de dado esconde a seção, não a inventa. */
export function deriveExecutionLayout(state: string, result: Result, counts: Counts): ExecutionLayout {
  const showEvidence = result !== null || counts.evidence > 0;
  const showLimitations = Boolean(result && result.limitations.length > 0);
  const showVerification = result?.evaluation !== undefined || showLimitations;
  const showUsage = Boolean(result?.usage);
  const ledgerPhase = ledgerPhaseOf(state, counts.stages);
  const liveLedger = ledgerPhase === 'working' || ledgerPhase === 'waiting';
  const hasEvidenceTab = showEvidence || showVerification;
  const hasDetailsTab = (counts.stages > 0 && !liveLedger) || counts.timeline > 0 || showUsage;

  const tabs: ExecutionTabItem[] = [{ id: 'summary', label: 'Resumo' }];
  if (hasEvidenceTab) {
    tabs.push({
      id: 'evidence',
      label: 'Evidências e avaliação',
      badge: counts.evidence > 0 ? counts.evidence : undefined
    });
  }
  if (hasDetailsTab) tabs.push({ id: 'details', label: 'Detalhes técnicos' });

  return {
    showEvidence,
    showVerification,
    showLimitations,
    showUsage,
    showObservability: counts.stages > 0 || counts.timeline > 0 || showEvidence || showVerification || showUsage,
    ledgerPhase,
    liveLedger,
    hasEvidenceTab,
    hasDetailsTab,
    affectingLimitations: weakLimitations(result?.limitations ?? []).length,
    tabs
  };
}

/** Os números de relance; `null` quando a execução ainda não registrou nada que contar. */
export function deriveGlanceCounts(
  layout: ExecutionLayout,
  result: Result,
  counts: Counts
): ExecutionGlanceCounts | null {
  if (!layout.showObservability) return null;
  const usage = result?.usage;
  return {
    stages: counts.stages,
    timeline: counts.timeline,
    evidence: counts.evidence,
    modelCalls: usage ? usage.modelCalls : null,
    tokens: usage ? usage.inputTokens + usage.outputTokens : null
  };
}
