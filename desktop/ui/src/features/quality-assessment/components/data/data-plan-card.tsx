import type { EngineClient } from '@/shared/api';
import { InlineNotice, InputField, PageSection, StatusChip } from '@/shared/components';
import { useAction } from '@/shared/hooks';
import type { PlanProblem, TestDataSchema, TestDataView } from '@/shared/schema';
import { formatEngineDate, plural } from '@/shared/utils';
import { Button } from '@mariliz/ui-kit';
import { useState } from 'react';

import { EXAMPLE_DATA_PLAN, operationSentence } from '../../domain/data-labels';
import { shortHash } from '../../domain/labels';
import { clearDataPlan, readTestSchema, saveDataPlan } from '../../service/data-api';
import styles from '../common/common.module.scss';

interface DataPlanCardProps {
  client: EngineClient;
  projectId: string;
  assessmentId: string;
  data: TestDataView;
  closed: boolean;
  onChanged: () => void;
}

const noSpell = { spellCheck: false } as const;

/**
 * O plano de dados: uma lista de inserções tipadas (tabela e valores), sem SQL livre. O motor confere cada uma contra o schema
 * lido do banco de teste e devolve todos os problemas de uma vez. A aprovação vem junto da aprovação do plano de testes, na
 * aba Plano, presa à impressão deste plano.
 */
export function DataPlanCard({ client, projectId, assessmentId, data, closed, onChanged }: DataPlanCardProps) {
  const stored = data.plan;
  const [text, setText] = useState<{ base: string | null; value: string } | null>(null);
  const [problems, setProblems] = useState<PlanProblem[]>([]);
  const [schema, setSchema] = useState<TestDataSchema | null>(null);
  const saving = useAction(onChanged);
  const reading = useAction(() => undefined);
  const clearing = useAction(onChanged);
  const base = stored?.hash ?? null;
  const initial = JSON.stringify(stored?.plan ?? EXAMPLE_DATA_PLAN, null, 2);
  // O que a pessoa digitou vale só para o plano guardado de que partiu: um plano novo (outra impressão) descarta o rascunho.
  const draft = text && text.base === base ? text.value : initial;
  const dirty = draft !== initial;

  const save = async () => {
    setProblems([]);
    let parsed: unknown;
    try {
      parsed = JSON.parse(draft);
    } catch {
      setProblems([{ code: 'DATA_PLAN_UNREADABLE', where: 'plano', message: 'O texto não é um JSON válido.' }]);
      return;
    }
    await saving.run(
      async () => {
        const submission = await saveDataPlan(client, projectId, assessmentId, parsed);
        if (!submission.accepted) setProblems(submission.problems);
        return submission;
      },
      'Não foi possível salvar o plano de dados.',
      {
        success: (submission) =>
          submission.accepted ? 'Plano de dados salvo. Aprove-o na aba Plano para executar.' : null
      }
    );
  };

  return (
    <PageSection
      title="Plano de dados"
      action={
        stored ? (
          <span
            className={styles.muted}
          >{`Salvo ${formatEngineDate(stored.at)} · impressão ${shortHash(stored.hash)}`}</span>
        ) : null
      }
    >
      <p className={styles.muted}>
        Cada operação insere uma linha numa tabela do banco de teste. O valor de uma coluna pode ser um texto (lido
        conforme o tipo da coluna), vazio, ou o valor de uma coluna de uma operação anterior, como a chave que o banco
        gerou. Colunas que parecem guardar senha, token ou documento não recebem valor.
      </p>

      {stored ? (
        <>
          <p className={styles.muted}>
            {plural(stored.plan.operations.length, 'operação', 'operações')} no plano salvo:
          </p>
          <ol className={styles.list}>
            {stored.plan.operations.map((operation) => (
              <li key={operation.id}>
                <span className={styles.mono}>{operation.id}</span>
                {`: ${operationSentence(operation)}`}
              </li>
            ))}
          </ol>
        </>
      ) : (
        <p className={styles.muted}>Esta avaliação ainda não tem plano de dados.</p>
      )}

      <SchemaView
        schema={schema}
        busy={reading.busy}
        error={reading.error}
        onRead={() =>
          void reading.run(
            async () => setSchema(await readTestSchema(client, projectId, assessmentId)),
            'Não foi possível ler as tabelas do banco de teste.'
          )
        }
      />

      <InputField
        label="Plano de dados (JSON)"
        fullWidth
        multiline
        minRows={8}
        value={draft}
        disabled={closed}
        onChange={(event) => {
          setText({ base, value: event.target.value });
          setProblems([]);
        }}
        slotProps={{ htmlInput: { ...noSpell, className: styles.mono } }}
      />
      {saving.error ? <InlineNotice tone="danger">{saving.error}</InlineNotice> : null}
      {saving.notice ? <InlineNotice tone="success">{saving.notice.text}</InlineNotice> : null}
      {problems.length > 0 ? (
        <div role="alert">
          <p className={styles.muted}>{plural(problems.length, 'problema no plano', 'problemas no plano')}:</p>
          <ul className={styles.problems}>
            {problems.map((problem, index) => (
              <li key={`${problem.where}-${problem.code}-${index}`}>
                <span className={styles.mono}>{problem.where}</span>
                {`: ${problem.message}`}
              </li>
            ))}
          </ul>
        </div>
      ) : null}
      {clearing.error ? <InlineNotice tone="danger">{clearing.error}</InlineNotice> : null}
      <div className={styles.actions}>
        <Button
          type="button"
          variant="contained"
          size="small"
          disabled={closed || saving.busy || (!dirty && stored !== null)}
          onClick={() => void save()}
        >
          {saving.busy ? 'Conferindo o plano…' : 'Salvar plano de dados'}
        </Button>
        {stored ? (
          <Button
            type="button"
            variant="outlined"
            size="small"
            disabled={closed || clearing.busy || data.cleanable > 0}
            onClick={() =>
              void clearing.run(
                () => clearDataPlan(client, projectId, assessmentId),
                'Não foi possível apagar o plano de dados.',
                {
                  success: () => 'Plano de dados apagado.'
                }
              )
            }
          >
            Apagar plano de dados
          </Button>
        ) : null}
      </div>
    </PageSection>
  );
}

interface SchemaViewProps {
  schema: TestDataSchema | null;
  busy: boolean;
  error: string | null;
  onRead: () => void;
}

/** As tabelas e colunas que o banco de teste tem, para escrever o plano com os nomes certos. */
function SchemaView({ schema, busy, error, onRead }: SchemaViewProps) {
  return (
    <div className={styles.stack}>
      <div className={styles.actions}>
        <Button type="button" variant="outlined" size="small" disabled={busy} onClick={onRead}>
          {busy ? 'Lendo…' : schema ? 'Ler as tabelas de novo' : 'Ler as tabelas do banco de teste'}
        </Button>
      </div>
      {error ? <InlineNotice tone="danger">{error}</InlineNotice> : null}
      {schema ? (
        schema.tables.length === 0 ? (
          <p className={styles.muted}>O banco de teste não tem tabelas.</p>
        ) : (
          <div className={styles.tableWrap}>
            <table className={styles.table}>
              <caption className={styles.muted}>Tabelas do banco de teste</caption>
              <thead>
                <tr>
                  <th scope="col">Tabela</th>
                  <th scope="col">Colunas</th>
                </tr>
              </thead>
              <tbody>
                {schema.tables.map((table) => (
                  <tr key={table.name}>
                    <th scope="row" className={styles.mono}>
                      {table.name}
                    </th>
                    <td>
                      <ul className={styles.list}>
                        {table.columns.map((column) => (
                          <li key={column.name}>
                            <span className={styles.mono}>{column.name}</span>
                            {` ${column.type}`}
                            {column.primaryKey ? ' · chave' : ''}
                            {column.hasDefault ? ' · o banco preenche' : ''}
                            {column.nullable ? '' : ' · obrigatória'}
                            {column.sensitive ? ' · sem valor no plano (nome sensível)' : ''}
                            {column.computed || column.category === 'unsupported' ? ' · sem escrita' : ''}
                          </li>
                        ))}
                      </ul>
                      {table.key.length === 0 ? (
                        <StatusChip tone="warning">Sem chave primária: o Spock não escreve nesta tabela</StatusChip>
                      ) : null}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )
      ) : null}
    </div>
  );
}
