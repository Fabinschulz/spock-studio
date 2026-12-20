import type { ProjectHarness } from '@/shared/schema';
import { plural } from '@/shared/utils';

import { harnessNotVersioned, missingFilesText } from './harness-versioning';

const MAX_NAMES = 6;

function named(count: number, one: string, many: string, names: readonly string[]): string {
  const shown = names.slice(0, MAX_NAMES).join(', ');
  return `${plural(count, one, many)} (${shown}${names.length > MAX_NAMES ? ', …' : ''})`;
}

/** O que o projeto tem, dito pelo que foi achado no disco e só por isso. */
function inventory(harness: ProjectHarness): string {
  const parts = [
    harness.instructions.length > 0 ? `instruções para o agente (${harness.instructions.join(', ')})` : null,
    harness.skills.length > 0 ? named(harness.skills.length, 'skill', 'skills', harness.skills) : null,
    harness.agents.length > 0 ? named(harness.agents.length, 'agente', 'agentes', harness.agents) : null,
    harness.rules.length > 0 ? named(harness.rules.length, 'regra', 'regras', harness.rules) : null,
    harness.gates.length > 0 ? `gates (${harness.gates.slice(0, MAX_NAMES).join(', ')})` : null,
    harness.hooks ? 'hooks' : null,
    harness.specCycle ? 'ciclo de especificação em .specs/' : null
  ];
  return parts.filter((part): part is string => part !== null).join('; ');
}

/**
 * O trecho do pedido ao agente sobre o harness do projeto. Com harness, ele é obrigatório e vale mais que as orientações
 * genéricas do pedido; sem ele, o agente é avisado para não inventar processo; sem saber (a leitura falhou), pede só o mínimo.
 * Nada aqui promete uma conferência: o texto manda seguir e dizer o que rodou.
 */
export function harnessBrief(harness: ProjectHarness | null): string[] {
  if (harness === null) {
    return [
      'HARNESS DO PROJETO:',
      'Se o projeto tiver instruções para o agente (CLAUDE.md, AGENTS.md), leia e siga antes de alterar qualquer arquivo.'
    ];
  }
  if (harness.state === 'absent') {
    return [
      'HARNESS DO PROJETO:',
      'O Spock não encontrou instruções para o agente, skills, agentes nem gates neste projeto. Siga as convenções do código que já existe e não invente processo novo.'
    ];
  }

  const hasGates = harness.gates.length > 0;
  const notVersioned = harnessNotVersioned(harness);
  return [
    'HARNESS DO PROJETO (obrigatório; vale mais que as orientações genéricas abaixo):',
    `Este projeto já tem harness: ${inventory(harness)}.`,
    harness.instructions.length > 0
      ? `H1. Antes de alterar qualquer arquivo, leia por inteiro as instruções do projeto (${harness.instructions.join(', ')}) e siga o que elas mandam: ciclo de especificação e verificação, skills e agentes a usar, convenções e formato de commit.`
      : 'H1. Antes de alterar qualquer arquivo, leia as skills, agentes e regras do projeto listados acima e siga o que elas mandam.',
    hasGates
      ? `H2. Rode os gates do projeto, com o comando e os argumentos que a documentação dele indica, antes de cada commit e antes do PR: ${harness.gates.slice(0, MAX_NAMES).join(', ')}. Se um falhar, corrija a causa; nunca enfraqueça, pule nem apague teste ou gate para passar.`
      : 'H2. Rode as verificações que as instruções do projeto pedem antes de cada commit e antes do PR. Nunca enfraqueça, pule nem apague teste para passar.',
    'H3. Se algum desses arquivos não existir na pasta em que você trabalha (porque não está versionado), pare e avise a pessoa; não siga sem o harness.',
    ...(notVersioned
      ? [
          `ATENÇÃO (H3): o harness do Spock (${missingFilesText(notVersioned.files)}) não está versionado na base da tarefa. O Spock o leva para a branch da tarefa, num commit à parte (o contrato do ambiente, acima, diz o que foi levado). Não o apague, não o recrie e não o misture ao código da tarefa nos seus commits. Se ele não estiver na pasta do ambiente quando você começar, pare e avise a pessoa.`
        ]
      : []),
    'H4. No PR, liste os gates e as verificações que rodou e o resultado de cada uma; o que não rodou, diga que não rodou.',
    'Se o harness pedir algo diferente dos passos de COMO TRABALHAR, o harness vence, exceto: trabalhar na branch indicada, chamar spock_review_changes e spock_delivery_check antes do PR e não fazer merge.'
  ];
}

/**
 * O que a prontidão da tarefa deixou no repositório e como o agente a usa. A pasta fica na pasta de estado do Harness do projeto (nunca em .specs/): é o registro da
 * tarefa antes do ambiente, e o ciclo de especificação, quando o projeto o tem, parte dele na fase Specify. Sem esse ciclo, o arquivo basta sozinho.
 */
export function readinessBrief(taskKey: string | null, harness: ProjectHarness | null): string[] {
  if (!taskKey) return [];
  const bridge =
    harness?.specCycle === true
      ? 'Este projeto tem ciclo de especificação em .specs/: na fase Specify, leve as respostas para a tabela "Assumptions & Open Questions" do spec.md, com a coluna "Confirmed?" em y, e cite o ticket e o comentário em "Sources". Não escreva .specs/ por conta própria antes dessa fase e nunca marque a spec como aprovada: a aprovação é da pessoa.'
      : harness?.specCycle === false
        ? 'Este projeto não tem ciclo de especificação: as respostas bastam por si. Não crie .specs/ nem outro processo por causa delas.'
        : 'Se o projeto tiver ciclo de especificação em .specs/, leve as respostas para a tabela "Assumptions & Open Questions" na fase Specify; sem ele, as respostas bastam por si.';
  return [
    'PRONTIDÃO DA TAREFA (o que foi perguntado e respondido antes de implementar):',
    `Se existir a pasta .spock/tasks/${taskKey}/prontidao/ (em projeto antigo, .mariliz/tasks/${taskKey}/prontidao/), leia todos os arquivos dela antes de editar: trazem as perguntas, as respostas e as dispensas da tarefa, com quem respondeu e a fonte. A rodada de maior número é o estado mais recente; arquivos de mesmo número foram feitos ao mesmo tempo e valem juntos.`,
    'Resposta registrada ali é requisito confirmado: não pergunte de novo nem contrarie sem avisar a pessoa. Não edite esses arquivos: quem registra é o Spock.',
    bridge
  ];
}
