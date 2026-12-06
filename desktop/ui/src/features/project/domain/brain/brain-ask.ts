import { linksOf, type BrainIndex } from './brain-graph';
import { CODE_RELATIONS, MODULE_ROOT, type BrainNode, type BrainRelation } from './brain-model';
import { MODULE_ROOT_LABEL, RELATION_INVERSE_LABEL, RELATION_LABEL, filesText } from './brain-text';

/** O texto sugerido nunca passa disto: a pessoa o lê inteiro antes de enviar, e a tela de destino tem o próprio teto. */
export const ASK_TEXT_MAX = 1200;
/** Quantos vizinhos entram no texto; o resto vira "e mais N". */
export const ASK_NEIGHBORS = 8;

const MAP_LIMIT = 'O mapa só enxerga importações, usos e testes de C#, TypeScript, JavaScript, Python, Java e Kotlin.';
const QUESTION = 'Minha pergunta:';

const quoted = (path: string) => `\`${path}\``;

const CODE_ORDER = CODE_RELATIONS as readonly BrainRelation[];

/** O caminho que a pergunta cita: arquivo e módulo têm, o resto não é código. */
function pathOf(node: BrainNode): string | null {
  if (node.category === 'file') return node.detail;
  if (node.category === 'module') return node.id === `module:${MODULE_ROOT}` ? MODULE_ROOT_LABEL : node.label;
  return null;
}

interface Neighbor {
  text: string;
  order: number;
  path: string;
}

function codeNeighbors(index: BrainIndex, node: BrainNode): Neighbor[] {
  const links = linksOf(index, node.id);
  const found = new Map<string, Neighbor>();
  const add = (direction: 'out' | 'in', kind: BrainRelation, other: BrainNode) => {
    const path = pathOf(other);
    if (path === null || !CODE_ORDER.includes(kind)) return;
    const text =
      direction === 'out'
        ? `${RELATION_LABEL[kind]} ${quoted(path)}`
        : `é ${RELATION_INVERSE_LABEL[kind]} ${quoted(path)}`;
    found.set(`${direction}:${kind}:${other.id}`, {
      text,
      order: (direction === 'out' ? 0 : 10) + CODE_ORDER.indexOf(kind),
      path
    });
  };
  for (const { edge, node: other } of links.out) add('out', edge.kind, other);
  for (const { edge, node: other } of links.in) add('in', edge.kind, other);
  return [...found.values()].sort((a, b) => a.order - b.order || a.path.localeCompare(b.path));
}

function anchorPaths(index: BrainIndex, node: BrainNode): string[] {
  const paths = linksOf(index, node.id)
    .out.filter(({ edge }) => edge.kind === 'anchors')
    .flatMap(({ node: target }) => {
      const path = pathOf(target);
      return path === null ? [] : [path];
    });
  return [...new Set(paths)].sort((a, b) => a.localeCompare(b));
}

/** Acrescenta itens separados por vírgula enquanto couberem; o que sobra vira "e mais N". */
function listWithin(prefix: string, items: readonly string[], room: number): string {
  const take = (n: number) =>
    `${prefix}${items.slice(0, n).join(', ')}${n < items.length ? `, e mais ${items.length - n}` : ''}.`;
  let n = Math.min(items.length, ASK_NEIGHBORS);
  while (n > 0 && take(n).length > room) n -= 1;
  return n === 0 ? `${prefix}${items.length} ${items.length === 1 ? 'item' : 'itens'} que não cabem aqui.` : take(n);
}

/** Onde a pergunta se apoia, dito de um jeito que a pessoa reconheça: módulo, arquivo ou conhecimento ancorado. */
function subject(node: BrainNode): string | null {
  if (node.category === 'module' && node.module) {
    const where = node.id === `module:${MODULE_ROOT}` ? 'a raiz do projeto' : `o módulo ${quoted(node.label)}`;
    return `Sobre ${where} (${filesText(node.module.members)} no índice).`;
  }
  if (node.category === 'file' && node.detail) {
    return `Sobre o arquivo ${quoted(node.detail)}${node.file?.language ? ` (${node.file.language})` : ''}.`;
  }
  return null;
}

/**
 * O texto que a pergunta sobre uma região começa a ter, montado sem modelo e só com o que o mapa já mostra: caminhos, contagens e a
 * ressalva do que o mapa não enxerga. Nunca leva conteúdo de arquivo nem o texto de uma decisão ou de um conhecimento aprovado, porque a
 * pessoa pode enviá-lo a uma ferramenta externa. Devolve nulo para o que não tem região (projeto, decisão, biblioteca, fonte externa,
 * conhecimento sem âncora no mapa).
 */
export function askText(index: BrainIndex, node: BrainNode): string | null {
  const tail = `\n\n${QUESTION} `;

  if (node.category === 'knowledge') {
    const anchors = anchorPaths(index, node);
    if (anchors.length === 0) return null;
    const head = 'Sobre um conhecimento aprovado deste projeto.';
    return `${head}\n${listWithin('Ele está ancorado em: ', anchors.map(quoted), ASK_TEXT_MAX - head.length - tail.length - 1)}${tail}`;
  }

  const head = subject(node);
  if (head === null) return null;
  const neighbors = codeNeighbors(index, node);
  const limit = node.file?.unmapped ? ` Não há extrator para ${node.file.language}.` : '';
  const footer = `\n${MAP_LIMIT}${tail}`;

  if (neighbors.length === 0) {
    return `${head}\nO mapa do Spock não tem relação mapeada para este foco.${limit}${footer}`;
  }
  const room = ASK_TEXT_MAX - head.length - footer.length - 1;
  return `${head}\n${listWithin(
    'O mapa do Spock liga este foco a: ',
    neighbors.map((n) => n.text),
    room
  )}${footer}`;
}
