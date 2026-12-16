import type { Discovery, HarnessStatus, ProjectIntegration, ProjectKnowledge } from '@/shared/schema';

/** Uma linha do que o Spock leu do projeto; `value` nulo quando a leitura falhou, e a linha diz isso em vez de sumir. */
export interface ProjectFact {
  id: 'repository' | 'stacks' | 'harness' | 'knowledge' | 'integrations';
  label: string;
  value: string | null;
}

export interface ProjectReads {
  discovery: Discovery | null;
  harness: HarnessStatus | null;
  knowledge: ProjectKnowledge | null;
  integrations: ProjectIntegration[] | null;
}

const plural = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`;

/** Só o que as leituras dizem: nada é deduzido de nome de pasta nem preenchido para parecer completo. */
export function projectFacts({ discovery, harness, knowledge, integrations }: ProjectReads): ProjectFact[] {
  return [
    {
      id: 'repository',
      label: 'Repositório',
      value: discovery
        ? discovery.git.isRepository
          ? discovery.git.hasUncommittedChanges
            ? 'Git, com alterações não salvas em commit'
            : 'Git'
          : 'A pasta não é um repositório git'
        : null
    },
    {
      id: 'stacks',
      label: 'Tecnologias',
      value: discovery
        ? discovery.stacks.length > 0
          ? discovery.stacks.map((stack) => (stack.version ? `${stack.name} ${stack.version}` : stack.name)).join(', ')
          : 'Nenhuma reconhecida'
        : null
    },
    {
      id: 'harness',
      label: 'Ambiente de engenharia (Harness)',
      value: harness ? (harness.applied ? 'Configurado' : 'Ainda não configurado') : null
    },
    {
      id: 'knowledge',
      label: 'Conhecimento indexado',
      value: knowledge
        ? knowledge.indexState === 'read'
          ? plural(knowledge.indexed, 'arquivo', 'arquivos')
          : 'O índice não pôde ser lido agora'
        : null
    },
    {
      id: 'integrations',
      label: 'Fontes vinculadas',
      value: integrations
        ? integrations.length > 0
          ? integrations.map((link) => link.scope.resourceName).join(', ')
          : 'Nenhuma ainda'
        : null
    }
  ];
}
