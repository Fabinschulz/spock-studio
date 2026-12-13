import type { PrAction, PrMergeMethod, PrPrecondition, PrResult } from '@/shared/schema';

export interface ActionCopy {
  /** O botão que abre a revisão. */
  open: string;
  /** O título do diálogo. */
  title: string;
  /** O botão que de fato escreve no provedor: diz o que acontece, não só "Confirmar". */
  confirm: string;
  busy: string;
  /** O que esta ação NÃO é: as três aprovações são coisas diferentes. */
  distinction: string;
  tone: 'primary' | 'error';
  /** A pessoa escreve o texto antes da revisão. */
  needsText: boolean;
  textLabel: string;
  textHelp: string;
  /** O motor propõe o conteúdo quando a pessoa abre. */
  prepareOnOpen: boolean;
}

export const ACTION_COPY: Record<PrAction, ActionCopy> = {
  create: {
    open: 'Criar PR',
    title: 'Criar pull request no provedor',
    confirm: 'Criar o pull request no provedor',
    busy: 'Criando…',
    distinction: 'Cria o pull request. Não aprova nada e não mescla.',
    tone: 'primary',
    needsText: false,
    textLabel: 'Descrição do pull request',
    textHelp: 'Pode editar o rascunho que o Spock montou da tarefa e das evidências do ciclo.',
    prepareOnOpen: true
  },
  update: {
    open: 'Editar título e descrição',
    title: 'Atualizar título e descrição no provedor',
    confirm: 'Atualizar o pull request no provedor',
    busy: 'Atualizando…',
    distinction: 'Troca o título e a descrição. Não aprova nada e não mescla.',
    tone: 'primary',
    needsText: false,
    textLabel: 'Descrição do pull request',
    textHelp: 'O texto que ficará no provedor.',
    prepareOnOpen: true
  },
  comment: {
    open: 'Comentar',
    title: 'Comentar no pull request',
    confirm: 'Publicar o comentário no provedor',
    busy: 'Publicando…',
    distinction: 'Publica um comentário. Não aprova nada e não mescla.',
    tone: 'primary',
    needsText: true,
    textLabel: 'Comentário',
    textHelp: 'O texto que será publicado na conversa do pull request, com a sua conta conectada.',
    prepareOnOpen: false
  },
  approve: {
    open: 'Aprovar PR no provedor',
    title: 'Aprovar o pull request no provedor',
    confirm: 'Aprovar o pull request no provedor',
    busy: 'Aprovando…',
    distinction:
      'Registra a SUA aprovação do pull request no provedor. Não é aprovar a avaliação do Spock e não faz o merge.',
    tone: 'primary',
    needsText: false,
    textLabel: 'Comentário da aprovação (opcional)',
    textHelp: 'Opcional. Vai junto da aprovação.',
    prepareOnOpen: true
  },
  request_changes: {
    open: 'Pedir alterações no provedor',
    title: 'Pedir alterações no provedor',
    confirm: 'Pedir alterações no provedor',
    busy: 'Enviando…',
    distinction:
      'Registra um pedido de alterações no pull request, no provedor. Não é pedir alterações na avaliação do Spock e não reabre passos do ciclo.',
    tone: 'primary',
    needsText: true,
    textLabel: 'Motivo do pedido de alterações',
    textHelp: 'O que precisa mudar. Vai ao provedor exatamente como escrito.',
    prepareOnOpen: false
  },
  merge: {
    open: 'Mesclar PR',
    title: 'Mesclar o pull request',
    confirm: 'Mesclar agora',
    busy: 'Mesclando…',
    distinction:
      'MESCLA o código na branch de destino. É diferente de aprovar o pull request e de aprovar a avaliação do Spock, e não se desfaz pelo Spock.',
    tone: 'error',
    needsText: false,
    textLabel: '',
    textHelp: '',
    prepareOnOpen: true
  }
};

export const MERGE_METHOD_LABEL: Record<PrMergeMethod, string> = {
  squash: 'Combinar todos os commits em um (squash)',
  merge: 'Criar um commit de merge',
  rebase: 'Reaplicar os commits sobre a base (rebase)'
};

export const PRECONDITION_MARK: Record<
  PrPrecondition['status'],
  { label: string; tone: 'success' | 'warning' | 'danger' }
> = {
  ok: { label: 'Ok', tone: 'success' },
  pending: { label: 'Pendente', tone: 'warning' },
  blocked: { label: 'Bloqueada', tone: 'danger' }
};

/** O que a pessoa lê depois que o provedor aceitou. Diz o que foi feito e, de propósito, o que continua por fazer. */
export function outcomeText(result: PrResult): string {
  const pr = `#${result.number} em ${result.repository}`;
  switch (result.action) {
    case 'create':
      return `Pull request ${pr} criado no provedor.`;
    case 'update':
      return `Título e descrição do pull request ${pr} atualizados no provedor.`;
    case 'comment':
      return `Comentário publicado no pull request ${pr}.`;
    case 'approve':
      return `Você aprovou o pull request ${pr} no provedor. A avaliação do Spock e o merge continuam como estavam.`;
    case 'request_changes':
      return `Pedido de alterações enviado ao pull request ${pr}. A avaliação do Spock e os passos do ciclo continuam como estavam.`;
    case 'merge':
      return `Pull request ${pr} mesclado${result.mergeSha ? ` (commit ${result.mergeSha.slice(0, 7)})` : ''}.`;
  }
}

/** O que o motor fez no ciclo da tarefa, em uma frase; vazio quando a ação não mexe nele. */
export function cycleText(result: PrResult): string | null {
  if (!result.cycle) return null;
  if (result.cycle.note) return result.cycle.note;
  if (result.cycle.stepAdvanced) return 'O passo do pull request no ciclo da tarefa foi concluído com este PR.';
  if (result.cycle.registered) return 'O resultado foi registrado na tarefa do ciclo.';
  return null;
}
