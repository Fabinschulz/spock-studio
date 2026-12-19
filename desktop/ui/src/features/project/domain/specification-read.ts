import type { Discovery } from '@/shared/schema';
import type { Tone } from '@mariliz/ui-kit';

type Specification = Discovery['specification'];

const STATE: Record<Specification['state'], { label: string; tone: Tone; meaning: string }> = {
  not_installed: {
    label: 'Ainda não instalada',
    tone: 'neutral',
    meaning: 'O projeto ainda não tem a especificação do Spock aplicada.'
  },
  installed: {
    label: 'Instalada e conferida',
    tone: 'success',
    meaning: 'O que está no disco bate com o que foi aplicado.'
  },
  drifted: {
    label: 'Diferente da aplicada',
    tone: 'warning',
    meaning: 'O que está no disco mudou desde a última aplicação.'
  },
  invalid: {
    label: 'Inválida',
    tone: 'danger',
    meaning: 'A leitura da especificação encontrou problemas.'
  }
};

const SHORT_HASH = 12;

export interface SpecificationRead {
  label: string;
  tone: Tone;
  meaning: string;
  /** Os dados que o motor leu, um por linha, para a pessoa conferir. */
  facts: string[];
  problems: string[];
}

export function specificationRead(specification: Specification): SpecificationRead {
  const { label, tone, meaning } = STATE[specification.state];
  const facts: string[] = [];
  if (specification.version) {
    facts.push(
      `Versão ${specification.version}${specification.versionTested ? ', testada com o Spock' : ', ainda não testada com o Spock'}`
    );
  }
  if (specification.lockedHash && specification.computedHash) {
    facts.push(
      `Registrada ${specification.lockedHash.slice(0, SHORT_HASH)}, atual ${specification.computedHash.slice(0, SHORT_HASH)}`
    );
  }
  return { label, tone, meaning, facts, problems: specification.problems };
}
