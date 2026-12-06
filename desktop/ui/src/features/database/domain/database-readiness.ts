import type { DatabaseView } from '@/shared/schema';

export interface NotReady {
  /** O que falta, dito pelo que o motor informou e não por um palpite. */
  reason: string;
  /** Só um banco que o painel de configuração consegue completar leva até ele; a declaração é feita no projeto. */
  fixableHere: boolean;
}

/**
 * Por que o banco ainda não consulta. No SQLite o motor só o considera pronto com o arquivo no projeto **e** a declaração no
 * `spock.yaml`; na rede, com a conexão e a senha salvas neste computador. `null` quando o banco está pronto.
 */
export function notReady(database: DatabaseView): NotReady | null {
  if (database.configured) return null;
  if (database.engine !== 'sqlite') {
    return { reason: 'Salve a conexão e a senha neste computador.', fixableHere: true };
  }
  if (database.fileExists !== true) {
    return { reason: 'O arquivo do SQLite não existe no projeto: crie-o ou corrija o caminho.', fixableHere: true };
  }
  return {
    reason:
      'O arquivo existe, mas o banco ainda não foi declarado no spock.yaml do projeto. A consulta só roda depois da declaração.',
    fixableHere: false
  };
}
