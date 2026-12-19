import { EmptyState, ErrorState, LoadingState } from '@/shared/components';
import type { DatabaseSchemaResult, DatabaseView } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

interface SchemaGateProps {
  database: DatabaseView;
  schema: DatabaseSchemaResult | null;
  busy: boolean;
  error: string | null;
  onRetry: () => void;
  onConfigure: () => void;
  /** O que a tela mostra quando o banco, o esquema e as tabelas existem. */
  children: (schema: DatabaseSchemaResult) => ReactNode;
}

/** As quatro situações antes de haver esquema para mostrar (incompleto, lendo, erro, vazio) são iguais em Estrutura e Diagrama. */
export function SchemaGate({ database, schema, busy, error, onRetry, onConfigure, children }: SchemaGateProps) {
  if (!database.configured) {
    return (
      <EmptyState
        title="Complete a configuração deste banco"
        action={
          <Button type="button" variant="contained" onClick={onConfigure}>
            Completar a configuração
          </Button>
        }
      >
        Sem a conexão pronta o Spock não consegue ler as tabelas.
      </EmptyState>
    );
  }
  if (error && !schema) return <ErrorState onRetry={onRetry}>{error}</ErrorState>;
  if (!schema) return <LoadingState>{busy ? 'Lendo o esquema…' : 'Preparando o esquema…'}</LoadingState>;
  if (schema.tables.length === 0)
    return <EmptyState title="Nenhuma tabela">Este banco não tem tabelas para mostrar.</EmptyState>;
  return <>{children(schema)}</>;
}
