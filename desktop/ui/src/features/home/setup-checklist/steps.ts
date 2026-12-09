import { paths } from '@/shared/routing';

export type SetupStepId = 'project' | 'prepare' | 'model' | 'tools';

/** `null` enquanto o motor não respondeu: um passo só aparece como feito quando há confirmação. */
export type SetupStatus = Record<SetupStepId, boolean | null>;

export interface SetupStep {
  id: SetupStepId;
  title: string;
  /** Por que vale a pena, em linguagem de quem ainda não conhece o produto. */
  description: string;
  action: string;
  to: string;
  optional?: boolean;
}

export const SETUP_STEPS: readonly SetupStep[] = [
  {
    id: 'project',
    title: 'Abrir um projeto',
    description:
      'O Spock Studio lê a pasta para identificar as tecnologias. A leitura não altera nada e os arquivos permanecem no computador.',
    action: 'Selecionar pasta',
    to: paths.configure
  },
  {
    id: 'prepare',
    title: 'Preparar o projeto para a IA',
    description:
      'Gera as regras, as verificações e os assistentes de IA do projeto. Você revisa cada arquivo antes de gravar e pode desfazer depois.',
    action: 'Configurar',
    to: paths.configure
  },
  {
    id: 'model',
    title: 'Escolher como usar a IA',
    description:
      'Com a chave de um provedor, ou com um agente que você já tem instalado (Claude Code, Cursor, Codex). Sem nenhum dos dois, as leituras e verificações locais continuam funcionando.',
    action: 'Ver as opções',
    to: paths.connectionsModels,
    optional: true
  },
  {
    id: 'tools',
    title: 'Conectar ferramentas',
    description:
      'Ferramentas como GitHub e Jira trazem prazos, riscos e entregas para a Gestão. Você decide o que cada projeto pode ler.',
    action: 'Conectar',
    to: paths.integrations,
    optional: true
  }
];

/**
 * O primeiro passo que falta, na ordem em que fazem sentido. Um passo que o motor ainda não confirmou (`null`) para a
 * busca: adivinhar que o anterior está feito mandaria a pessoa para o passo errado.
 */
export function nextSetupStep(status: SetupStatus): SetupStep | null {
  for (const step of SETUP_STEPS) {
    const state = status[step.id];
    if (state === null) return null;
    if (state === false) return step;
  }
  return null;
}

export function countDone(status: SetupStatus): number {
  return SETUP_STEPS.filter((step) => status[step.id] === true).length;
}
