import { errorMessage } from '@/shared/api';
import { InlineNotice, ResourceView, StatusChip } from '@/shared/components';
import { useAsyncResource } from '@/shared/hooks';
import type { CheckStatus } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import { useCallback, useState } from 'react';

import styles from '../../quality-page.module.scss';
import type { ChecksInfo, QualityApi } from '../../service/quality-api';

const KIND: Record<string, string> = {
  test: 'Testes',
  lint: 'Lint',
  build: 'Build',
  typecheck: 'Tipos',
  visual: 'Telas'
};

function authorization(check: CheckStatus) {
  if (check.authorization === 'authorized') return { tone: 'success' as const, label: 'Autorizada' };
  if (check.authorization === 'changed') return { tone: 'warning' as const, label: 'Comando mudou: autorize de novo' };
  return { tone: 'neutral' as const, label: 'Não autorizada' };
}

function lastRun(check: CheckStatus) {
  if (!check.lastRun) return 'Nunca rodou pelo agente.';
  const when = new Date(check.lastRun.ranAt).toLocaleString('pt-BR');
  const who = check.lastRun.client ? ` por ${check.lastRun.client}` : '';
  return `Última execução${who}, em ${when}: ${check.lastRun.summary}`;
}

/**
 * O que o agente pode pedir ao Spock para rodar durante a tarefa. A autorização é desta pessoa, por projeto e por verificação, e
 * fica na pasta de dados do Spock, nunca no projeto. Se o script mudar no manifesto, a autorização cai até ela confirmar de novo.
 */
export function AuthorizedChecks({ api, projectId }: { api: QualityApi; projectId: string }) {
  const loaded = useAsyncResource(useCallback(() => api.checks(projectId), [api, projectId]));
  // Depois de autorizar ou revogar, a resposta do motor já traz a lista inteira: ela vale mais que a leitura inicial.
  const [updated, setUpdated] = useState<ChecksInfo | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const change = useCallback(async (request: () => Promise<ChecksInfo>) => {
    setBusy(true);
    try {
      setUpdated(await request());
      setError(null);
    } catch (failure) {
      setError(errorMessage(failure, 'Não foi possível alterar a autorização.'));
    } finally {
      setBusy(false);
    }
  }, []);

  return (
    <div className={styles.options}>
      {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}
      <ResourceView
        resource={loaded}
        loading="Lendo as verificações…"
        fallbackError="Não foi possível ler as verificações do projeto."
      >
        {(initial) => {
          const { checks, runLimit } = updated ?? initial;
          return (
            <>
              <p className={styles.advice}>
                Rodar código do projeto é por sua conta: o agente só pode pedir ao Spock que rode, na pasta da tarefa, o
                que você autorizar aqui (até {runLimit} execuções por tarefa, 5 minutos cada, sem sandbox). Só os testes
                fecham o DG-004 e a conferência das telas fecha o DG-007; lint, build e tipos entram como evidência.
              </p>
              {checks.length === 0 ? (
                <p className={styles.provenance}>Nenhuma verificação encontrada neste projeto.</p>
              ) : null}
              <ul aria-label="Verificações que o agente pode rodar">
                {checks.map((check) => {
                  const state = authorization(check);
                  const authorized = check.authorization === 'authorized';
                  return (
                    <li key={check.id} className={styles.judge}>
                      <div className={styles.findingHead}>
                        <StatusChip tone={state.tone}>{state.label}</StatusChip>
                        <strong>
                          {KIND[check.kind] ?? check.kind} · {check.command}
                        </strong>
                        <Button
                          type="button"
                          variant="outlined"
                          color="inherit"
                          size="small"
                          disabled={busy}
                          aria-label={`${authorized ? 'Revogar' : 'Autorizar'} ${check.command}`}
                          onClick={() =>
                            void change(() =>
                              authorized
                                ? api.revokeCheck(projectId, check.id)
                                : api.authorizeCheck(projectId, check.id)
                            )
                          }
                        >
                          {authorized ? 'Revogar' : 'Autorizar'}
                        </Button>
                      </div>
                      <p className={styles.provenance}>
                        {check.directory === '.' ? 'Pasta do projeto' : check.directory} · {lastRun(check)}
                      </p>
                    </li>
                  );
                })}
              </ul>
            </>
          );
        }}
      </ResourceView>
    </div>
  );
}
