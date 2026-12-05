import type { EngineClient } from '@/shared/api';
import { runningOn, useAction } from '@/shared/hooks';
import type { DatabaseCheck, DatabaseOverview } from '@/shared/schema';
import { useCallback, useState } from 'react';

import { SQLITE } from '../domain/connection-form';
import { checkDatabase, removeDatabase, saveDatabase, type DatabaseInput } from '../service/database-api';

/**
 * Salvar, remover e conferir um banco, com o retorno de cada ação. A conferência fica guardada por banco enquanto a tela
 * está aberta: ela só abre a porta do endereço (ou vê se o arquivo existe), então vale como "visto agora", não como estado.
 */
export function useDatabaseActions(
  client: EngineClient,
  projectId: string,
  overview: DatabaseOverview | null,
  onChanged: () => void
) {
  const [needsPlan, setNeedsPlan] = useState<string | null>(null);
  const [warnings, setWarnings] = useState<string[]>([]);
  const [checks, setChecks] = useState<Readonly<Record<string, DatabaseCheck>>>({});
  const { busy, error, notice, running, run } = useAction(onChanged);

  const save = useCallback(
    (input: DatabaseInput) =>
      run(() => saveDatabase(client, projectId, input), 'Não foi possível salvar o banco.', {
        name: 'save',
        success: (saved) => {
          setNeedsPlan(saved.declarationInSync ? null : input.id);
          setWarnings(saved.warnings);
          setChecks(({ [input.id]: _stale, ...rest }) => rest);
          return input.engine === SQLITE
            ? `Banco "${input.id}" salvo neste computador. O Spock guardou só o caminho do arquivo.`
            : `Banco "${input.id}" salvo neste computador. A senha está no cofre do sistema.`;
        }
      }),
    [client, projectId, run]
  );

  const remove = useCallback(
    (id: string) => {
      const sqlite = overview?.databases.find((item) => item.id === id)?.engine === SQLITE;
      setWarnings([]);
      return run(() => removeDatabase(client, projectId, id), 'Não foi possível remover o banco.', {
        name: 'remove',
        target: id,
        success: () => {
          setChecks(({ [id]: _gone, ...rest }) => rest);
          return sqlite
            ? `Banco "${id}" removido deste computador. O arquivo do SQLite não foi tocado.`
            : `Banco "${id}" removido deste computador, junto com a senha do cofre.`;
        }
      });
    },
    [client, projectId, overview, run]
  );

  const check = useCallback(
    (id: string) =>
      run(() => checkDatabase(client, projectId, id), 'Não foi possível conferir o banco.', {
        name: 'check',
        target: id,
        // O resultado fica no cabeçalho da conexão, que o anuncia como status: um aviso a mais repetiria a mesma frase.
        success: (result) => {
          setChecks((current) => ({ ...current, [id]: result }));
          return null;
        }
      }),
    [client, projectId, run]
  );

  return {
    busy,
    error,
    notice,
    needsPlan,
    warnings,
    checks,
    runningOn: (id: string) => runningOn(running, id),
    runningSave: running?.name === 'save',
    save,
    remove,
    check,
    dismissFeedback: () => {
      setNeedsPlan(null);
      setWarnings([]);
    }
  };
}
