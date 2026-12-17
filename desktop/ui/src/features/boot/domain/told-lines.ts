import type { BootResult } from '@/shared/schema';

/** O motor monta cada resultado do zero; estas são as linhas que o cartão pode recolher quando a conversa já as mostrou. */

/**
 * Um resultado que impede o pedido de seguir mostra tudo, sempre: o aviso repetido pode ser justamente o motivo de o pedido
 * estar parado.
 */
export function stopsTheRequest(outcome: BootResult['outcome']): boolean {
  return (
    outcome === 'failed' || outcome === 'needsInput' || outcome === 'needsClarification' || outcome === 'unsupported'
  );
}

/** A identidade do aviso do ambiente: muda quando o estado muda (ausente, ou quantos arquivos fugiram do que o Spock preparou). */
export function environmentKey(harness: BootResult['harness']): string | null {
  if (!harness) return null;
  if (harness.state === 'absent') return 'ambiente:ausente';
  if (harness.state === 'drift') return `ambiente:alterado:${harness.modified + harness.missing}`;
  return null;
}

/** Tudo o que o resultado diz de ambiente e limitação, para a conversa lembrar o que já mostrou. */
export function toldLinesOf(result: BootResult): string[] {
  const environment = environmentKey(result.harness);
  return [
    ...result.problems,
    ...result.done,
    ...result.consulted,
    ...result.validations,
    ...result.pending,
    ...(environment ? [environment] : [])
  ];
}
