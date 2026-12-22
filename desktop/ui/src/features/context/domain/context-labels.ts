/**
 * Rótulos das palavras cruas que o motor usa nas entregas de contexto (`intent`, `section`, `piece`). Tudo é string no motor:
 * um valor que a tela ainda não conhece aparece como veio, em vez de sumir.
 */

const INTENT_LABEL: Readonly<Record<string, string>> = {
  bootstrap: 'Abertura de sessão',
  architecture: 'Arquitetura',
  development: 'Desenvolvimento',
  management: 'Gestão',
  infrastructure: 'Infraestrutura',
  delivery: 'Entrega',
  investigation: 'Investigação'
};

export function intentLabel(intent: string): string {
  return INTENT_LABEL[intent] ?? intent;
}

const SECTION_LABEL: Readonly<Record<string, string>> = {
  identity: 'identidade do projeto',
  policies: 'políticas',
  connections: 'conexões',
  harness: 'harness',
  stacks: 'tecnologias',
  versions: 'versões',
  references: 'referências',
  warnings: 'avisos',
  evidence: 'trechos do projeto',
  history: 'histórico',
  relations: 'como os arquivos se relacionam',
  map: 'mapa do projeto',
  blindspots: 'o que o mapa não vê',
  cycles: 'ciclos entre módulos',
  modules: 'módulos',
  boundaries: 'fronteiras entre módulos',
  knowledge: 'conhecimento aprovado',
  shared: 'conhecimento de outros projetos',
  decisions: 'decisões'
};

export function sectionLabel(section: string): string {
  return SECTION_LABEL[section] ?? section;
}

export type ContextPieceInfo = {
  /** O nome curto da peça, como a política de contexto a chama. */
  label: string;
  /** O que a peça quer dizer, em palavras de quem não conhece o motor; `null` quando o nome já basta. */
  plain: string | null;
};

const PIECE_INFO: Readonly<Record<string, ContextPieceInfo>> = {
  identity: { label: 'Identidade', plain: null },
  harness: { label: 'Harness', plain: 'as regras e os assistentes de IA do projeto' },
  connectors: { label: 'Conectores', plain: null },
  lexical: { label: 'Léxico', plain: 'o vocabulário do projeto' },
  brain: { label: 'Brain', plain: 'o mapa do projeto' },
  structural: { label: 'Estrutural', plain: 'como os arquivos se relacionam' },
  decisions: { label: 'Decisões', plain: null },
  management: { label: 'Gestão', plain: null },
  infrastructure: { label: 'Infraestrutura', plain: null },
  delivery: { label: 'Entrega', plain: null }
};

export function pieceInfo(piece: string): ContextPieceInfo {
  return PIECE_INFO[piece] ?? { label: piece, plain: null };
}
