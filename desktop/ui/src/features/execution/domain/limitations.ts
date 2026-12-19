import { weakLimitations } from './run-guide-facts';

type Limitation = { code: string; message: string };

/**
 * As limitações que afetam o resultado vêm primeiro; as informativas (o que o motor diz em toda execução sem modelo) ficam à parte,
 * recolhidas. A regra é a do guia e do rótulo de estado, para o número ser o mesmo em todo lugar.
 */
export function splitLimitations<T extends Limitation>(
  limitations: readonly T[]
): { affecting: T[]; informative: T[] } {
  const affecting = new Set<Limitation>(weakLimitations(limitations));
  return {
    affecting: limitations.filter((item) => affecting.has(item)),
    informative: limitations.filter((item) => !affecting.has(item))
  };
}
