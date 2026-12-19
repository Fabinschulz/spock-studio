/**
 * O pedido ao agente é um texto só, em seções de título em CAIXA ALTA. A tela o lê por seções para dizer o que há nele sem
 * mudar uma letra: copiar continua copiando o texto inteiro, e juntar as seções devolve esse texto igual.
 */

export type PromptSection = {
  id: string;
  title: string;
  /** O que a seção faz, para quem não vai ler o texto. */
  summary: string;
  /** O texto exatamente como está no pedido, com o título. */
  text: string;
  lines: number;
};

type Known = { prefix: string; id: string; title: string; summary: string };

// Do prefixo mais longo ao mais curto: "TAREFA DO CICLO" não pode ser lida como "TAREFA".
const KNOWN: readonly Known[] = [
  {
    prefix: 'RECORTE DO SPOCK PARA A TAREFA',
    id: 'slice',
    title: 'O que o Spock separou para o agente',
    summary: 'Evidências do índice, quem usa esses arquivos e os testes relacionados.'
  },
  {
    prefix: 'LEITURA OBRIGATÓRIA',
    id: 'reading',
    title: 'Leitura obrigatória',
    summary: 'Manda ler o ticket inteiro antes de editar qualquer coisa.'
  },
  {
    prefix: 'TAREFA DO CICLO',
    id: 'cycle',
    title: 'Tarefa no ciclo do Spock',
    summary: 'Identifica a tarefa para o agente registrar o progresso dos passos.'
  },
  {
    prefix: 'HARNESS DO PROJETO',
    id: 'harness',
    title: 'Harness do projeto',
    summary: 'As instruções, skills, regras e gates que o projeto já tem, e o que o agente deve seguir.'
  },
  {
    prefix: 'ANÁLISE DO SPOCK',
    id: 'analysis',
    title: 'Análise do Spock',
    summary: 'O resumo e o impacto técnico que o Spock levantou nesta execução.'
  },
  {
    prefix: 'PEDIDO ORIGINAL',
    id: 'original',
    title: 'Pedido original',
    summary: 'O texto que você escreveu, sem mudança.'
  },
  {
    prefix: 'AVISE O ANDAMENTO',
    id: 'progress',
    title: 'Como avisar o andamento',
    summary: 'As chamadas com que o agente informa o Spock do que está fazendo.'
  },
  {
    prefix: 'COMO TRABALHAR',
    id: 'steps',
    title: 'Como trabalhar',
    summary: 'Os passos, da leitura do contexto ao PR, com os juízes do Spock antes de abrir o PR.'
  },
  {
    prefix: 'AO TERMINAR',
    id: 'finish',
    title: 'Ao terminar',
    summary: 'O que o agente deve relatar no fim: PR, evidências, pendências.'
  },
  {
    prefix: 'AUTONOMIA',
    id: 'autonomy',
    title: 'Regras de autonomia',
    summary: 'Quando o agente segue sozinho e quando deve parar para perguntar.'
  },
  {
    prefix: 'EVIDÊNCIAS',
    id: 'evidence',
    title: 'Evidências',
    summary: 'Exige citar o comando e o resultado reais, nunca simular uma aprovação.'
  },
  { prefix: 'TAREFA', id: 'task', title: 'Tarefa', summary: 'A chave e o título da tarefa.' }
];

const INTRO: Omit<Known, 'prefix'> = {
  id: 'intro',
  title: 'Pedido',
  summary: 'Pede que o agente implemente a tarefa de ponta a ponta, usando a análise como ponto de partida.'
};

/** A linha é título quando começa por um prefixo conhecido, seguido de ":", de "," ou de uma nota entre parênteses, e traz o ":". */
function headerOf(line: string): Known | null {
  for (const known of KNOWN) {
    if (!line.startsWith(known.prefix)) continue;
    const next = line.slice(known.prefix.length, known.prefix.length + 1);
    if ((next === ':' || next === ',' || next === ' ') && line.includes(':')) {
      // "TAREFA " só vale como título se o ":" vier logo depois; senão é uma frase que começa com a palavra.
      if (known.prefix === 'TAREFA' && next !== ':') continue;
      return known;
    }
  }
  return null;
}

export function splitPromptSections(prompt: string): PromptSection[] {
  const lines = prompt.split('\n');
  const chunks: { known: Omit<Known, 'prefix'>; lines: string[] }[] = [];
  for (const line of lines) {
    const known = headerOf(line);
    if (known || chunks.length === 0) chunks.push({ known: known ?? INTRO, lines: [line] });
    else chunks[chunks.length - 1]!.lines.push(line);
  }
  return chunks.map(({ known, lines: chunkLines }) => ({
    id: known.id,
    title: known.title,
    summary: known.summary,
    text: chunkLines.join('\n'),
    lines: chunkLines.filter((line) => line.trim().length > 0).length
  }));
}
