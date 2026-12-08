import type { KnowledgeExternalSource, KnowledgeRefresh, ProjectKnowledge } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';

export const FILE_STATE_LABEL: Record<ProjectKnowledge['files'][number]['state'], string> = {
  indexed: 'indexado',
  outdated: 'mudou desde a indexação',
  pending: 'ainda não indexado',
  unknown: 'estado do índice não lido'
};

export const INDEX_STATE_TEXT: Record<Exclude<ProjectKnowledge['indexState'], 'read'>, string> = {
  runtimeStopped:
    'A inteligência local não está ligada, então o índice não foi consultado. Ela liga em "Atualizar agora" ou na próxima execução de um pedido de engenharia.',
  runtimeUnavailable: 'A inteligência local não está disponível nesta instalação; não há índice para consultar.',
  failed: 'A inteligência local não respondeu à consulta do índice. Tente ler de novo.'
};

export function externalDetail(source: KnowledgeExternalSource): string {
  if (!source.authorized) {
    return `${count(source.items, 'item sincronizado', 'itens sincronizados')}, nenhum entra no índice nem vai ao provedor de IA. A decisão é do vínculo, em Integrações.`;
  }
  const parts = [
    `${source.documents} de ${count(source.items, 'item', 'itens')} entram no índice`,
    count(source.indexed, 'indexado', 'indexados'),
    count(source.outdated, 'mudou desde a indexação', 'mudaram desde a indexação'),
    count(source.pending, 'ainda não indexado', 'ainda não indexados')
  ];
  if (source.withheld > 0) {
    parts.push(
      `${count(source.withheld, 'ficou de fora', 'ficaram de fora')} (acima do limite ou com possível segredo no texto)`
    );
  }
  return `${parts.join(', ')}.`;
}

export function count(value: number, one: string, many: string): string {
  return `${value} ${value === 1 ? one : many}`;
}

/** O que a pessoa vê depois de pedir a atualização: o resultado, não só "deu certo". */
export function refreshNotice(result: KnowledgeRefresh): string {
  if (result.outcome === 'running') {
    return `A atualização do índice continua em segundo plano: ${large(result.updated, 'documento gravado', 'documentos gravados')} até agora e ${large(result.pending, 'fonte ainda por entrar', 'fontes ainda por entrar')}. O andamento aparece nesta tela.`;
  }
  if (result.outcome === 'upToDate')
    return `O índice já estava em dia: ${count(result.documents, 'documento', 'documentos')}.`;
  const changes = `${count(result.updated, 'documento gravado', 'documentos gravados')}, ${count(result.removed, 'removido', 'removidos')}`;
  return result.outcome === 'partial'
    ? `Índice atualizado em parte (${changes}): ${count(result.pending, 'fonte mudada ficou', 'fontes mudadas ficaram')} de fora. Atualize de novo; se continuar, o índice recusou o documento.`
    : `Índice atualizado: ${changes}.`;
}

export function lastRefreshText(last: KnowledgeRefresh | null): string {
  if (last === null) {
    return 'O índice deste projeto ainda não foi montado nesta máquina. Ele é conferido quando o projeto é aberto; "Atualizar agora" faz na hora.';
  }
  const size = `${count(last.documents, 'documento', 'documentos')} em ${count(last.chunks, 'trecho', 'trechos')}`;
  const parts = [
    last.outcome === 'running'
      ? `A atualização do índice está em andamento. Até agora: ${size}.`
      : `Última conferência do índice: ${formatEngineDate(last.refreshedAt)}. ${size}.`
  ];
  if (last.pending > 0) {
    parts.push(`${count(last.pending, 'fonte mudada ainda está', 'fontes mudadas ainda estão')} fora do índice.`);
  }
  if (last.truncated > 0) {
    parts.push(
      `${count(last.truncated, 'documento perdeu', 'documentos perderam')} o fim por passar do teto de trechos por arquivo.`
    );
  }
  return parts.join(' ');
}

/** Projeto grande passa do milhar: o número vai com o separador. */
export function large(value: number, one: string, many: string): string {
  return `${value.toLocaleString('pt-BR')} ${value === 1 ? one : many}`;
}

export function cutText(cut: ProjectKnowledge['cut']): string {
  const limit = cut.maxChars.toLocaleString('pt-BR');
  const rest = cut.count - cut.examples.length;
  const listed = cut.examples.length === 0 ? '.' : `: ${cut.examples.join(', ')}${rest > 0 ? ` e mais ${rest}` : ''}.`;
  return cut.count === 1
    ? `1 arquivo passa de ${limit} caracteres e só o começo dele está na busca${listed}`
    : `${cut.count} arquivos passam de ${limit} caracteres e só o começo deles está na busca${listed}`;
}

export function indexSummary(knowledge: ProjectKnowledge): string {
  const parts = [
    count(knowledge.indexed, 'indexado', 'indexados'),
    count(knowledge.outdated, 'mudou desde a indexação', 'mudaram desde a indexação'),
    count(knowledge.pending, 'ainda não indexado', 'ainda não indexados')
  ];
  if (knowledge.orphaned > 0) {
    parts.push(
      count(knowledge.orphaned, 'no índice sem arquivo correspondente', 'no índice sem arquivo correspondente')
    );
  }
  return `No índice: ${parts.join(', ')}.`;
}

export interface KnowledgeProblem {
  id: string;
  text: string;
  /** Os arquivos que o aviso cita, quando o motor os mandou. */
  files: { path: string; note?: string }[];
  /** Quantos arquivos o aviso conta, quando a lista que veio é só um recorte deles. */
  total?: number;
}

/**
 * O que está fora do esperado no índice, um item por assunto. O que não aparece aqui está em dia; é essa lista que dá o
 * número de avisos do painel.
 */
export function knowledgeProblems(knowledge: ProjectKnowledge): KnowledgeProblem[] {
  const problems: KnowledgeProblem[] = [];
  const listed = (state: 'outdated' | 'pending') =>
    knowledge.files.filter((file) => file.state === state).map((file) => ({ path: file.path }));

  if (knowledge.indexState !== 'read') {
    problems.push({ id: 'index', text: INDEX_STATE_TEXT[knowledge.indexState], files: [] });
  }
  if (knowledge.outdated > 0) {
    problems.push({
      id: 'outdated',
      text: count(knowledge.outdated, 'arquivo mudou desde a indexação', 'arquivos mudaram desde a indexação'),
      files: listed('outdated'),
      total: knowledge.outdated
    });
  }
  if (knowledge.pending > 0) {
    problems.push({
      id: 'pending',
      text: count(knowledge.pending, 'arquivo ainda não indexado', 'arquivos ainda não indexados'),
      files: listed('pending'),
      total: knowledge.pending
    });
  }
  if (knowledge.orphaned > 0) {
    problems.push({
      id: 'orphaned',
      text: `${count(knowledge.orphaned, 'documento', 'documentos')} no índice sem arquivo correspondente`,
      files: []
    });
  }
  if (knowledge.cut.count > 0) {
    problems.push({
      id: 'cut',
      text: cutText({ ...knowledge.cut, examples: [] }),
      files: knowledge.cut.examples.map((path) => ({ path })),
      total: knowledge.cut.count
    });
  }
  const last = knowledge.lastRefresh;
  if (last && last.pending > 0) {
    problems.push({
      id: 'refresh-pending',
      text: `${count(last.pending, 'fonte mudada ainda está', 'fontes mudadas ainda estão')} fora do índice`,
      files: []
    });
  }
  return problems;
}
