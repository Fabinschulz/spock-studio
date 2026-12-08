import type { Tone } from '@/shared/components';
import type { DataOperation } from '@/shared/schema';

/** Só os engines em que o motor sabe escrever dado de teste. Os outros aparecem na lista de conexões, mas não podem ser marcados. */
export const WRITABLE_ENGINES = ['sqlite', 'postgres'] as const;

export const isWritableEngine = (engine: string): boolean => (WRITABLE_ENGINES as readonly string[]).includes(engine);

export const ISOLATION_OPTIONS = [
  { value: 'database', label: 'Um banco só de teste' },
  { value: 'schema', label: 'Um schema só de teste' },
  { value: 'tenant', label: 'Um tenant só de teste' },
  { value: 'shared', label: 'Nada separa: o banco é compartilhado' }
] as const;

export const DEFAULT_ISOLATION = 'database';

export const isolationLabel = (isolation: string): string =>
  ISOLATION_OPTIONS.find((item) => item.value === isolation)?.label ?? isolation;

const ENTRY_STATE_LABELS: Record<string, string> = {
  pending: 'Estado desconhecido',
  created: 'Criada, ainda no banco',
  cleaned: 'Criada e apagada',
  missing: 'Criada, já não existia na limpeza',
  cleanup_failed: 'Criada, não apagada',
  failed: 'Recusada pelo banco'
};

export const entryStateLabel = (state: string): string => ENTRY_STATE_LABELS[state] ?? state;

export function entryTone(state: string): Tone {
  if (state === 'cleaned' || state === 'missing') return 'success';
  if (state === 'created') return 'info';
  if (state === 'cleanup_failed' || state === 'failed' || state === 'pending') return 'danger';
  return 'neutral';
}

const REASONS: Record<string, string> = {
  DATA_UNIQUE_VIOLATION: 'uma linha do plano repete um valor que o banco exige único',
  DATA_FOREIGN_KEY_VIOLATION: 'uma linha aponta para outra que não existe, ou é apontada por uma que ainda existe',
  DATA_NOT_NULL_VIOLATION: 'uma coluna obrigatória ficou sem valor',
  DATA_CHECK_VIOLATION: 'um valor não passou numa regra da tabela',
  DATA_VALUE_REJECTED: 'o banco não aceitou um valor',
  DATA_PERMISSION_DENIED: 'a credencial de escrita não tem permissão para essa operação',
  DATA_AUTHENTICATION_FAILED: 'o banco recusou a credencial de escrita',
  DATA_CONNECTION_FAILED: 'não foi possível falar com o banco',
  DATA_TIMEOUT: 'o banco demorou demais',
  DATA_SCHEMA_CHANGED: 'o schema do banco mudou desde a criação',
  DATA_DELETE_AMBIGUOUS: 'mais de uma linha casaria com a chave: nada foi apagado',
  DATA_PLAN_INVALID: 'o plano de dados não confere mais com o schema atual do banco',
  DATA_SCHEMA_UNAVAILABLE: 'não foi possível ler o schema do banco',
  DATA_CONNECTION_UNAVAILABLE: 'a conexão do banco não está mais disponível',
  DATA_PREPARE_FAILED: 'falha inesperada ao preparar os dados'
};

/** O motivo de uma falha de preparação ou de limpeza, dito em frase; um código que a tela não conhece aparece como veio. */
export const dataReason = (code: string): string => REASONS[code] ?? code;

/** Como uma operação do plano se lê: tabela e valores. Os valores são os que a pessoa vai aprovar. */
export function operationSentence(operation: DataOperation): string {
  const fields = operation.fields.map((field) => {
    const { value } = field;
    const shown =
      value.kind === 'null'
        ? 'vazio'
        : value.kind === 'ref'
          ? `o valor de ${value.op ?? '?'}.${value.column ?? '?'}`
          : `"${value.value ?? ''}"`;
    return `${field.column} = ${shown}`;
  });
  return `Inserir em ${operation.table}: ${fields.join(', ')}`;
}

/** O ponto de partida do editor quando ainda não há plano de dados: uma inserção de exemplo, que a pessoa troca pelos nomes reais. */
export const EXAMPLE_DATA_PLAN = {
  contract: 'quality.data.v1',
  operations: [
    {
      id: 'cliente',
      kind: 'insert',
      table: 'nome_da_tabela',
      fields: [{ column: 'nome_da_coluna', value: { kind: 'literal', value: 'valor de teste' } }]
    }
  ]
};
