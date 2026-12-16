import { agoText, KIND_LABEL, type HubEntry } from './hub-entry';

/** O que houve e o que fazer, em duas frases; o texto técnico (código e mensagem do motor) fica à parte, para o suporte. */
export interface FailureExplanation {
  happened: string;
  todo: string;
}

const GENERIC_TODO = 'Confira a conexão e tente de novo. Se continuar, copie o relatório e envie ao suporte.';

/**
 * Serviços, nuvem e modelos chegam explicados pelo motor (`health`): a tela não tem dicionário de códigos. Se um erro chegar
 * sem explicação, ela mostra a mensagem do motor em vez de inventar uma.
 */
export function explainFailure(message: string): FailureExplanation {
  return { happened: message, todo: GENERIC_TODO };
}

/** A explicação do motor; sem ela, a mensagem do erro. */
export function explainEntry(entry: HubEntry): FailureExplanation | null {
  if (entry.explanation) return entry.explanation;
  return entry.failure ? explainFailure(entry.failure.message) : null;
}

/**
 * O texto para o suporte. Só traz o que a tela já mostra: nome, tipo, estado e o erro do motor. Credencial nunca chega
 * até aqui, e o relatório não cita caminho de projeto nem conteúdo do que a pessoa faz.
 */
export function formatEntryReport(entry: HubEntry, now: Date): string {
  const lines = [
    `Conexão: ${entry.name}`,
    `Tipo: ${KIND_LABEL[entry.kind]}`,
    `Estado: ${entry.statusLabel}`,
    `Última conferência: ${entry.checkedAt ? `${agoText(entry.checkedAt, now)} (${entry.checkedAt})` : 'nunca'}`
  ];
  const explanation = explainEntry(entry);
  if (explanation) lines.push('', `O que aconteceu: ${explanation.happened}`, `O que fazer: ${explanation.todo}`);
  if (entry.failure)
    lines.push(
      '',
      `Código do erro: ${entry.failure.code}`,
      `Mensagem do motor: ${entry.failure.message}`,
      `Quando: ${entry.failure.at}`
    );
  return lines.join('\n');
}
