import { GLOSSARY, type Tone } from '@/shared/components';

/**
 * O texto de "Entenda as métricas". Tudo o que se afirma do Spock aqui foi lido do código da busca (a auditoria em
 * docs/search-intelligence/AUDITORIA_DA_BUSCA.md). Os exemplos numéricos são didáticos e dizem que são: nenhum sai do projeto.
 */

/**
 * As constantes da busca que o texto cita. O teste as compara com os parâmetros que o índice de verdade gravou no rastro:
 * se o código mudar, o teste quebra antes de a explicação mentir.
 */
export const SEARCH_FACTS = {
  rrfK: 60,
  candidatesPerChannel: 50,
  perFile: 2,
  bm25BodyWeight: 1,
  bm25TermsWeight: 3,
  coverageWeight: 0.0002,
  testWeight: 0.5,
  commentWeight: 0.5
} as const;

const decimal = (value: number, digits: number): string =>
  value.toLocaleString('pt-BR', { minimumFractionDigits: digits, maximumFractionDigits: digits });
const factor = (value: number): string => value.toLocaleString('pt-BR', { maximumFractionDigits: 6 });

const K = SEARCH_FACTS.rrfK;
const FIRST = decimal(1 / (K + 1), 6);
const SECOND = decimal(1 / (K + 2), 6);
const COVERAGE = factor(SEARCH_FACTS.coverageWeight);

/** Onde o número existe hoje. É o que impede a tela de sugerir uma métrica que ninguém calculou. */
export type MetricAvailability = 'everySearch' | 'projectAnswerKey' | 'concept';

const AVAILABILITY: Record<MetricAvailability, { label: string; tone: Tone } | null> = {
  everySearch: { label: 'Em toda busca', tone: 'success' },
  projectAnswerKey: { label: 'Só com gabarito do projeto', tone: 'warning' },
  concept: null
};

export const availabilityInfo = (availability: MetricAvailability) => AVAILABILITY[availability];

export interface MetricFormula {
  /** A fórmula em texto corrido, que um leitor de tela lê como frase. */
  text: string;
  /** O que é cada símbolo. */
  legend?: readonly { symbol: string; meaning: string }[];
}

export interface MetricTopic {
  id: string;
  title: string;
  availability: MetricAvailability;
  /** O que fica à vista sem abrir nada. */
  summary: string;
  points: readonly string[];
  formulas?: readonly MetricFormula[];
  /** Números inventados, para explicar a conta. A tela os marca como exemplo. */
  example?: string;
  /** O que o Spock faz de fato com isso. */
  spock: string;
}

const NEEDS_ANSWER_KEY =
  'Só existe com gabarito: alguém precisa ter dito antes quais documentos são relevantes para cada pergunta. Olhando só os resultados que voltaram, não dá para saber o que ficou de fora.';

const PROJECT_ANSWER_KEY =
  'No seu projeto, o número só existe quando o time escreve o gabarito: aí ele aparece no bloco Qualidade da busca, com K igual a 1, 3 e 5. Sem gabarito, esta tela não mostra este número, nem outro parecido no lugar dele.';

const FLOOR =
  'O gabarito do projeto lista o que precisa aparecer, não tudo o que serve: um arquivo certo que ninguém listou conta como errado, e o número é um piso.';

export const METRIC_TOPICS: readonly MetricTopic[] = [
  {
    id: 'similarity',
    title: 'Similaridade',
    availability: 'concept',
    summary:
      'É o quanto um método de pontuação considera um resultado próximo da consulta. O número só tem sentido dentro do método que o calculou.',
    points: [
      'Similaridade lexical compara palavras, não significado: uma consulta por "frete" não acha um trecho que só fala em "entrega".',
      'Uma nota lexical não é probabilidade nem percentual. Por isso esta área nunca põe "%" numa nota.',
      'Nota alta não garante que o trecho responde à pergunta: diz só que ele casou melhor com os termos do que os outros.',
      'A leitura depende do algoritmo. Notas de métodos diferentes, ou de buscas diferentes, não se comparam.'
    ],
    spock:
      'O Spock não calcula similaridade semântica: a busca é lexical, sem embeddings nem busca vetorial. Os números que existem são o BM25 de cada trecho no canal de texto e a nota final, que é uma soma de RRF.'
  },
  {
    id: 'bm25',
    title: 'BM25',
    availability: 'everySearch',
    summary:
      'É a fórmula que ordena os trechos no canal de texto. Valoriza o trecho em que os termos da consulta aparecem mais, sobretudo os termos raros no projeto, e desconta o tamanho do trecho.',
    points: [
      'Frequência do termo: quanto mais vezes o termo aparece no trecho, maior a contribuição, mas com ganho decrescente. A décima ocorrência pesa bem menos que a primeira.',
      'Frequência no corpus: termo que aparece em poucos trechos do projeto vale mais do que termo que aparece em quase todos. É o papel do IDF.',
      'Tamanho: trecho mais longo que a média tem a contribuição reduzida, para não ganhar só por ter mais texto.',
      'Por isso um trecho curto com um termo raro pode ficar à frente de um trecho longo que repete um termo comum.'
    ],
    formulas: [
      {
        text: 'bm25(D, Q) = -1 × Σ IDF(q) × f(q, D) × (k1 + 1) ÷ ( f(q, D) + k1 × (1 - b + b × |D| ÷ avgdl) ), somando sobre cada termo q da consulta Q',
        legend: [
          {
            symbol: 'f(q, D)',
            meaning: 'quantas vezes o termo q aparece no trecho D, somando as colunas com o peso de cada uma'
          },
          { symbol: '|D| e avgdl', meaning: 'o tamanho do trecho, em tokens, e o tamanho médio dos trechos do índice' },
          { symbol: 'k1 e b', meaning: 'constantes do FTS5: 1,2 e 0,75. O Spock não as altera' }
        ]
      },
      {
        text: 'IDF(q) = ln( (N - n(q) + 0,5) ÷ (n(q) + 0,5) )',
        legend: [
          { symbol: 'N', meaning: 'o total de trechos no índice' },
          { symbol: 'n(q)', meaning: 'quantos trechos têm o termo q' }
        ]
      }
    ],
    spock: `O Spock usa o BM25 do SQLite FTS5. Uma ocorrência no título ou nos nomes de código do trecho pesa ${SEARCH_FACTS.bm25TermsWeight}, e no corpo pesa ${SEARCH_FACTS.bm25BodyWeight}. O FTS5 devolve o valor multiplicado por -1: o BM25 que aparece na inspeção de uma busca é negativo, e quanto menor, melhor. A tela mostra o valor como ele é, sem inverter. O BM25 só decide a posição do trecho no canal lexical: quem entra na nota final é essa posição, pelo RRF. Valor muito perto de zero não quer dizer que o trecho não casou; acontece com termo presente em mais da metade dos trechos.`
  },
  {
    id: 'rrf',
    title: 'RRF (Reciprocal Rank Fusion)',
    availability: 'everySearch',
    summary:
      'Junta listas ordenadas por mecanismos diferentes numa lista só, usando apenas a posição de cada item em cada lista.',
    points: [
      'Cada ranking é a lista de um mecanismo. No Spock: o canal lexical, ordenado pelo BM25, e o canal de símbolos, ordenado pelo tipo de casamento com o nome de código.',
      'A posição é o lugar do trecho naquela lista, a partir de 1. A nota que o canal deu não entra na conta, só o lugar.',
      `A constante k amortece a diferença entre os primeiros lugares. No Spock k = ${K}: o 1º lugar de um canal soma 1 ÷ ${K + 1} ≈ ${FIRST}, e o 2º soma 1 ÷ ${K + 2} ≈ ${SECOND}.`,
      'Um trecho achado pelos dois canais soma as duas parcelas e sobe. Um trecho achado por um canal só fica com uma.',
      'RRF não mede significado nem proximidade com a consulta: mede em que lugar cada lista pôs o trecho. A nota não é percentual nem probabilidade; é uma soma de frações pequenas, que só serve para ordenar os trechos da mesma busca.'
    ],
    formulas: [
      {
        text: 'RRF(d) = Σ 1 ÷ (k + posição de d no ranking r), somando sobre cada ranking r em que d aparece',
        legend: [
          { symbol: 'd', meaning: 'o trecho' },
          { symbol: 'r', meaning: 'cada lista ordenada que entra na fusão' },
          { symbol: 'k', meaning: `a constante de amortecimento, ${K} no Spock` }
        ]
      }
    ],
    spock: `O Spock faz duas fusões. Entre canais: a nota final é (parcela lexical + parcela de símbolos + desempate por cobertura dos termos, de até ${COVERAGE}) × peso de trecho de teste × peso de nome só em comentário. Entre rodadas: quando a pergunta cita um nome de código, a busca roda duas vezes, com a pergunta inteira e só com os nomes, e as duas listas são fundidas por outro RRF com o mesmo k. As duas notas não estão na mesma escala, e a inspeção diz qual fusão produziu cada uma.`
  },
  {
    id: 'recall',
    title: 'Recall@K',
    availability: 'projectAnswerKey',
    summary:
      'Dos documentos que se sabe serem relevantes para uma pergunta, que proporção apareceu entre os K primeiros resultados.',
    points: [NEEDS_ANSWER_KEY, 'Responde a "a busca achou o que devia?". Não diz nada sobre o que veio a mais.'],
    formulas: [{ text: 'Recall@K = relevantes recuperados até a posição K ÷ total de relevantes conhecidos' }],
    example:
      'Há 10 documentos relevantes para a pergunta e 4 deles aparecem entre os 5 primeiros resultados. Recall@5 = 4 ÷ 10 = 0,4, ou 40%.',
    spock: `O Spock calcula Recall@K por pergunta e mostra a média das perguntas. Também o calcula nos Evals do próprio produto, sobre projetos de avaliação. ${PROJECT_ANSWER_KEY}`
  },
  {
    id: 'precision',
    title: 'Precision@K',
    availability: 'projectAnswerKey',
    summary: 'Dos K primeiros resultados, que proporção é relevante.',
    points: [
      'Também depende de gabarito, e de um gabarito completo: se ele lista só o que não pode faltar, um resultado bom que não foi listado conta como erro, e o número vira um piso.',
      'Responde a "o que a busca trouxe serve?". Uma nota alta de busca não é precisão.'
    ],
    formulas: [{ text: 'Precision@K = relevantes recuperados até a posição K ÷ K' }],
    example: 'Dos 5 primeiros resultados, 4 são relevantes. Precision@5 = 4 ÷ 5 = 0,8, ou 80%.',
    spock: `O Spock calcula Precision@K só na medição do gabarito do projeto, e a mostra numa tabela à parte. ${FLOOR} Divide sempre por K, mesmo quando a busca entregou menos de K documentos.`
  },
  {
    id: 'hitRate',
    title: 'Hit Rate@K',
    availability: 'projectAnswerKey',
    summary: 'De um conjunto de perguntas, que proporção teve ao menos um resultado relevante entre os K primeiros.',
    points: [NEEDS_ANSWER_KEY, 'É mais tolerante que o Recall: basta um acerto por pergunta.'],
    formulas: [{ text: 'Hit Rate@K = perguntas com ao menos um relevante até a posição K ÷ total de perguntas' }],
    example: 'De 10 perguntas, 7 tiveram um documento relevante entre os 5 primeiros. Hit Rate@5 = 7 ÷ 10 = 0,7.',
    spock: `O Spock mostra Hit Rate@K com as duas contagens ao lado: perguntas com acerto e total de perguntas. Também o calcula nos Evals do produto. ${PROJECT_ANSWER_KEY}`
  },
  {
    id: 'mrr',
    title: 'MRR (Mean Reciprocal Rank)',
    availability: 'projectAnswerKey',
    summary: 'Em média, em que posição aparece o primeiro resultado relevante, num conjunto de perguntas.',
    points: [
      NEEDS_ANSWER_KEY,
      'Vai de 0 a 1. O valor 1 quer dizer que o primeiro resultado foi relevante em todas as perguntas; pergunta sem nenhum relevante recuperado soma 0.',
      'Só olha o primeiro acerto de cada pergunta: não diz nada sobre os outros resultados.'
    ],
    formulas: [
      { text: 'MRR = (1 ÷ número de perguntas) × soma de 1 ÷ posição do primeiro relevante de cada pergunta' }
    ],
    example:
      'Em 3 perguntas, o primeiro resultado relevante veio na 1ª, na 2ª e na 4ª posição. MRR = (1 + 0,5 + 0,25) ÷ 3 ≈ 0,58.',
    spock: `O Spock usa a posição do primeiro arquivo esperado na lista inteira de documentos entregues (a busca da medição pede até 10 trechos). Também calcula MRR nos Evals do produto. ${PROJECT_ANSWER_KEY}`
  },
  {
    id: 'ndcg',
    title: 'NDCG@K',
    availability: 'projectAnswerKey',
    summary:
      'Mede se a ordem está boa: o resultado mais relevante deve vir antes, e um acerto no topo vale mais que um acerto no fim da lista.',
    points: [
      'Aceita graus de relevância (por exemplo, de 0 a 3), e não só "relevante" ou "não relevante".',
      'É a nota da ordem obtida dividida pela nota da melhor ordem possível, então vai de 0 a 1.',
      'Depende de gabarito com o grau de relevância de cada documento para cada pergunta.'
    ],
    formulas: [
      {
        text: 'DCG@K = soma, para cada posição i de 1 a K, de rel(i) ÷ log2(i + 1)',
        legend: [{ symbol: 'rel(i)', meaning: 'o grau de relevância do resultado na posição i' }]
      },
      {
        text: 'NDCG@K = DCG@K ÷ IDCG@K',
        legend: [{ symbol: 'IDCG@K', meaning: 'o DCG@K da ordem ideal, com os mais relevantes primeiro' }]
      }
    ],
    spock: `O Spock calcula NDCG@K só na medição do gabarito do projeto, na versão binária: o gabarito diz relevante ou não, sem graus, então rel(i) vale 1 ou 0. ${FLOOR}`
  }
];

export interface GlossaryTerm {
  term: string;
  /** A explicação curta, sempre à vista. */
  short: string;
  /** O detalhe técnico, que abre a pedido. */
  detail?: string;
}

/** O glossário técnico da busca, na ordem em que os conceitos aparecem no caminho de uma consulta. */
export const SEARCH_GLOSSARY: readonly GlossaryTerm[] = [
  {
    term: 'Busca lexical',
    short: GLOSSARY.lexicalSearch.text,
    detail: 'É o único tipo de busca do Spock hoje: não há embeddings nem busca vetorial.'
  },
  {
    term: 'Corpus',
    short: 'O conjunto de textos em que a busca procura.',
    detail:
      'No Spock, os trechos do índice do projeto. O BM25 calcula sobre ele o quanto um termo é raro e o tamanho médio dos trechos, então a mesma consulta tem notas diferentes em projetos diferentes.'
  },
  {
    term: 'Indexação',
    short: 'Ler os arquivos do projeto, cortá-los em trechos e guardá-los numa estrutura que a busca consulta rápido.',
    detail:
      'A unidade indexada é o trecho (uma declaração de código, uma seção de Markdown), e não o arquivo inteiro. O índice fica fora do projeto e pode ser refeito a qualquer hora.'
  },
  {
    term: 'Tokenização',
    short: 'Quebrar o texto em unidades pesquisáveis, os tokens, que em geral são palavras.',
    detail:
      'O índice usa o tokenizador unicode61 do FTS5, com remoção de acentos e sem reduzir a palavra à raiz. O plural é tratado na consulta: um termo no plural busca pelo começo da palavra no singular. Os nomes de código também entram quebrados em palavras: ChargeRecurring vira "charge recurring".'
  },
  {
    term: 'FTS5',
    short: 'O módulo de busca em texto do SQLite. É ele que guarda o índice do projeto e calcula o BM25.',
    detail: 'Devolve o BM25 negativo, em que menor é melhor.'
  },
  {
    term: 'Term Frequency (TF)',
    short: 'Quantas vezes um termo aparece num documento.',
    detail: `No BM25 o ganho é decrescente. No Spock, uma ocorrência no título ou nos nomes de código do trecho conta ${SEARCH_FACTS.bm25TermsWeight} vezes a do corpo.`
  },
  {
    term: 'Inverse Document Frequency (IDF)',
    short: 'O quanto um termo é raro no corpus: quanto menos documentos o têm, mais ele vale.',
    detail:
      'IDF(q) = ln( (N - n(q) + 0,5) ÷ (n(q) + 0,5) ). Um termo presente em mais da metade dos trechos teria IDF negativo; o FTS5 usa um valor mínimo no lugar, e o BM25 dele fica quase zero.'
  },
  { term: 'BM25', short: GLOSSARY.bm25.text },
  {
    term: 'Candidate Retrieval',
    short: 'A primeira etapa da busca: juntar um conjunto amplo de possíveis resultados, antes de ordenar e cortar.',
    detail: `No Spock, cada canal traz até ${SEARCH_FACTS.candidatesPerChannel} trechos por rodada. Os candidatos são o que a busca examinou de fato; o índice inteiro é só onde ela procurou.`
  },
  {
    term: 'Ranking',
    short: 'A lista dos resultados em ordem, do melhor para o pior segundo um critério.',
    detail: 'Uma busca do Spock tem vários: o de cada canal, o de cada rodada e o final.'
  },
  {
    term: 'Score',
    short:
      'A nota: o número que um método dá a um resultado para ordená-lo. Só se compara com notas do mesmo método, na mesma busca.',
    detail:
      'Nesta área há três, que não se misturam: o BM25 bruto (negativo, menor é melhor), a parcela de RRF de cada canal e a nota final (soma de RRF, maior é melhor).'
  },
  { term: 'RRF', short: GLOSSARY.rrf.text },
  {
    term: 'Deduplicação',
    short: 'Tirar repetições da lista de resultados.',
    detail: `No Spock são duas: o mesmo trecho achado pelos dois canais vira um candidato só, e cada arquivo entra com no máximo ${SEARCH_FACTS.perFile} trechos.`
  },
  {
    term: 'Reranking',
    short: 'Reordenar os candidatos com um segundo critério, em geral mais caro, depois da primeira busca.',
    detail: `O Spock não usa modelo de reranking. Depois da fusão ele só aplica regras fixas: o desempate por cobertura dos termos, o peso de ${factor(SEARCH_FACTS.testWeight)} para trecho de teste, o peso de ${factor(SEARCH_FACTS.commentWeight)} para nome que só aparece em comentário, e o par do teste com o arquivo testado.`
  },
  {
    term: 'Recall',
    short: 'Dos documentos relevantes conhecidos, quantos a busca recuperou. Depende de gabarito.'
  },
  {
    term: 'Precision',
    short: 'Dos resultados que a busca trouxe, quantos são relevantes. Depende de gabarito.'
  },
  {
    term: 'MRR',
    short: 'A posição média do primeiro resultado relevante, num conjunto de perguntas. Depende de gabarito.'
  },
  {
    term: 'NDCG',
    short: 'A qualidade da ordem dos resultados, com graus de relevância. Depende de gabarito com esses graus.'
  }
];
