import type { TaskPullRequest } from '@/shared/schema';

export interface ProofSeal {
  /** "Comprovado: 3 de 3 checagens", só com os números que o motor leu. */
  label: string;
  /** A revisão de código que sustenta o selo, dita com a ponta que ela leu. */
  reviewLine: string;
  /** Quando o PR foi atualizado pela última vez no que o Spock sincronizou: o selo vale até aí, não até agora. */
  asOf: string;
}

const REVIEW_TEXT: Record<string, string> = {
  approved: 'aprovada',
  approved_with_warnings: 'aprovada com ressalvas'
};

/**
 * "Comprovado" só quando três provas independentes apontam para a mesma ponta do PR: o PR foi achado pela branch da tarefa, a revisão
 * de código do Spock leu exatamente essa ponta e a aprovou (sem a pessoa ter recusado a entrega) e todas as checagens foram lidas e
 * passaram. Qualquer prova faltando ou velha tira o selo. Nunca nasce do veredito da execução, que é só do motor sem modelo.
 */
export function proofSealOf(pr: TaskPullRequest | null | undefined): ProofSeal | null {
  if (!pr || pr.matchedBy !== 'branch') return null;

  const review = pr.review;
  const reviewText = review ? REVIEW_TEXT[review.verdict] : undefined;
  if (!review || review.matchesHead !== true || !reviewText || review.deliveryDecision === 'rejected') return null;

  const checks = pr.checks;
  if (!checks || !checks.read || checks.total <= 0) return null;
  if (checks.running !== 0 || checks.failed !== 0 || checks.passed !== checks.total) return null;
  if (checks.combinedStatus !== null && checks.combinedStatus !== 'success') return null;

  const sha = pr.headSha ?? review.headCommit.slice(0, 7);
  return {
    label: `Comprovado: ${checks.total} de ${checks.total} ${checks.total === 1 ? 'checagem' : 'checagens'}`,
    reviewLine: `Revisão de código da ponta ${sha}: ${reviewText}.`,
    asOf: pr.updatedAt
  };
}
