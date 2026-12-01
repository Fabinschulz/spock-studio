import type { ProjectUsage, RunUsage } from '@/shared/schema';

/** Diário gravado antes de o modelo ser registrado: o uso é real e entra nos totais, mas fica em "Modelo não registrado". */
export function unrecordedNote(totals: RunUsage['totals']): string | null {
  const count = totals.runsWithoutBreakdown;
  if (count <= 0) return null;
  return count === 1
    ? '1 execução antiga não registrou o modelo. O uso dela aparece como "Modelo não registrado".'
    : `${count} execuções antigas não registraram o modelo. O uso delas aparece como "Modelo não registrado".`;
}

/**
 * Uma pergunta ao portfólio é gravada inteira no diário de cada projeto que ela cobriu. Cada projeto mostra a pergunta
 * toda, mas o total conta cada uma só uma vez: a soma dos projetos pode passar do total.
 */
export function sharedRunsNote(byProject: readonly ProjectUsage[]): string | null {
  if (!byProject.some((project) => project.sharedRuns > 0)) return null;
  return byProject.length > 1
    ? 'Perguntas ao portfólio aparecem inteiras em cada projeto que cobriram, e o total conta cada uma só uma vez. Por isso a soma dos projetos pode passar do total.'
    : 'Perguntas ao portfólio cobrem vários projetos e aparecem inteiras em cada um.';
}
