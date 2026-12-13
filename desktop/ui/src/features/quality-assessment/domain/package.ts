/** O tamanho de um pacote: em KB até 1 MB, e em MB depois. */
export function packageSize(bytes: number): string {
  if (bytes < 1_000_000) return `${Math.max(1, Math.round(bytes / 1000)).toLocaleString('pt-BR')} KB`;
  return `${(bytes / 1_000_000).toLocaleString('pt-BR', { maximumFractionDigits: 1 })} MB`;
}

const OMISSION_REASONS: Record<string, string> = {
  hash_mismatch: 'o arquivo mudou depois de gravado e já não confere com a impressão do resultado',
  secret_found: 'o texto ainda tinha o valor da credencial de teste'
};

/** Por que um arquivo ficou fora do pacote, em palavras. Um motivo que a tela não conhece aparece como o motor o deu. */
export function omissionReason(reason: string): string {
  return OMISSION_REASONS[reason] ?? reason;
}

/** O comentário de um passo, ou nulo. */
export function commentAt<T extends { scenarioId: string; stepIndex: number }>(
  comments: readonly T[],
  scenarioId: string,
  stepIndex: number
): T | null {
  return comments.find((item) => item.scenarioId === scenarioId && item.stepIndex === stepIndex) ?? null;
}

/** O tamanho máximo de um comentário, o mesmo que o motor confere. */
export const COMMENT_MAX_LENGTH = 1000;
