import type { EngineClient } from '@/shared/api';
import { errorMessage } from '@/shared/api';
import type { DatabaseQueryResult } from '@/shared/schema';
import { useCallback, useState } from 'react';

import { rememberQuery } from '../domain/database-sql';
import { explainDatabase, queryDatabase } from '../service/database-api';

export type QueryOutput = 'result' | 'plan';

const INITIAL_SQL = 'SELECT 1';

/**
 * A sessão de consulta de um banco: o texto no editor, o resultado, o plano e as consultas recentes. Só leitura: o motor
 * recusa o resto. Trocar de banco chama `reset`, para o resultado de um nunca aparecer sob o outro.
 */
export function useQuerySession(client: EngineClient, projectId: string, databaseId: string | null) {
  const [sql, setSql] = useState(INITIAL_SQL);
  const [result, setResult] = useState<DatabaseQueryResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [plan, setPlan] = useState<DatabaseQueryResult | null>(null);
  const [planError, setPlanError] = useState<string | null>(null);
  const [planBusy, setPlanBusy] = useState(false);
  const [history, setHistory] = useState<string[]>([]);
  const [output, setOutput] = useState<QueryOutput>('result');

  const run = useCallback(
    async (text: string = sql) => {
      if (!databaseId) return;
      setBusy(true);
      setError(null);
      setOutput('result');
      try {
        setResult(await queryDatabase(client, projectId, databaseId, text));
        setHistory((current) => rememberQuery(current, text));
      } catch (cause) {
        setResult(null);
        setError(errorMessage(cause, 'Não foi possível executar a consulta.'));
      } finally {
        setBusy(false);
      }
    },
    [client, projectId, databaseId, sql]
  );

  const explain = useCallback(async () => {
    if (!databaseId) return;
    setPlanBusy(true);
    setPlanError(null);
    setOutput('plan');
    try {
      setPlan(await explainDatabase(client, projectId, databaseId, sql));
    } catch (cause) {
      setPlan(null);
      setPlanError(errorMessage(cause, 'Não foi possível obter o plano de execução.'));
    } finally {
      setPlanBusy(false);
    }
  }, [client, projectId, databaseId, sql]);

  const reset = useCallback(() => {
    setResult(null);
    setError(null);
    setPlan(null);
    setPlanError(null);
    setOutput('result');
  }, []);

  return {
    sql,
    setSql,
    result,
    error,
    busy,
    plan,
    planError,
    planBusy,
    history,
    output,
    setOutput,
    run,
    explain,
    reset
  };
}
