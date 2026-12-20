import { VERDICT_SOURCE_HELP, verdictSourceLabel } from '@/features/runs';
import type { Resource } from '@/shared/hooks';
import type { ContextDeliveryEffect } from '@/shared/schema';
import { plural, runKindLabel } from '@/shared/utils';
import { Disclosure } from '@mariliz/ui-kit';

import {
  breakdownKinds,
  cellSample,
  hasAnyRun,
  NO_DATA,
  qualityLabel,
  sizeLabel,
  stateText,
  verdictText,
  type BreakdownCell,
  type KindBreakdown
} from '../../domain/delivery-breakdown';
import styles from './delivery-breakdown.module.scss';

interface Row {
  key: string;
  label: string;
  cell: BreakdownCell;
}

/**
 * O efeito do contexto aberto pela qualidade do que foi entregue e pelo tamanho do impacto da tarefa, tipo por tipo. É contagem, nunca taxa, nota ou
 * ordem: o veredito é o da fonte do tipo (cada uma com a sua régua, nunca somadas) e o estado final é a segunda leitura. Quem recebe contexto pode ser
 * quem tem a tarefa mais bem descrita, e o tamanho do impacto não é dificuldade, então a tela diz que a relação é observada e não prova causa.
 */
export function DeliveryBreakdown({ effect }: { effect: Resource<ContextDeliveryEffect> }) {
  // Carregando ou com erro, quem já diz isso é a comparação simples logo acima, que lê o mesmo recurso.
  return effect.status === 'ready' ? <BreakdownBody effect={effect.value} /> : null;
}

function BreakdownBody({ effect }: { effect: ContextDeliveryEffect }) {
  const breakdown = effect.breakdown;
  // Motor anterior ao detalhamento: a comparação simples acima já diz o que dá para dizer.
  if (!breakdown || effect.withContext.runs === 0) return null;
  const kinds = breakdownKinds(effect);
  if (!hasAnyRun(kinds)) return null;

  return (
    <Disclosure summary="Separar por qualidade do contexto e por tamanho do impacto">
      <div className={styles.breakdown}>
        <p className={styles.note}>
          {`Relação observada, não causa. Cada tabela só conta execuções e mostra o resultado como contagem: não há taxa, nota nem ordem de melhor ou pior. Com menos de ${effect.minimumClosedRuns} execuções terminadas num grupo, a linha diz quantas faltam e não deve ser comparada.`}
        </p>
        <p className={styles.note}>
          {`Lê ${plural(breakdown.deliveriesRead, 'entrega', 'entregas')} do registro, que guarda no máximo as últimas ${breakdown.retentionLimit} por projeto. Entram só os tipos de execução que receberam contexto, a partir da primeira entrega registrada.`}
        </p>
        {kinds.map((entry) => (
          <KindSection key={entry.kind} entry={entry} effect={effect} />
        ))}
      </div>
    </Disclosure>
  );
}

function KindSection({ entry, effect }: { entry: KindBreakdown; effect: ContextDeliveryEffect }) {
  const manyFrom = effect.breakdown?.impactManyFilesFrom ?? 0;
  const minimum = effect.minimumClosedRuns;
  const { kind, source, data } = entry;

  const quality: Row[] = data.byQuality.map((row) => ({
    key: row.quality,
    label: qualityLabel(row.quality),
    cell: row.cell
  }));
  const size: Row[] = data.bySize.flatMap((row) => [
    { key: `${row.size}-with`, label: `${sizeLabel(row.size, manyFrom)}, com contexto`, cell: row.withContext },
    { key: `${row.size}-without`, label: `${sizeLabel(row.size, manyFrom)}, sem contexto`, cell: row.withoutContext }
  ]);
  const both: Row[] = data.byQualityAndSize.map((row) => ({
    key: `${row.quality}-${row.size}`,
    label: `${qualityLabel(row.quality)}; ${sizeLabel(row.size, manyFrom)}`,
    cell: row.cell
  }));

  return (
    <section className={styles.kind} aria-label={`Detalhamento: ${runKindLabel(kind)}`}>
      <h3 className={styles.kindTitle}>{runKindLabel(kind)}</h3>
      <p className={styles.note}>
        {source === null
          ? 'Este tipo de execução não tem veredito, então só o estado final é lido.'
          : `Resultado principal: veredito da ${verdictSourceLabel(source).toLowerCase()}. ${VERDICT_SOURCE_HELP[source] ?? ''} O estado final é a segunda leitura.`}
        {kind === 'workflow'
          ? ' Todo workflow concluído termina como "com ressalvas" por desenho do motor, então o estado final dele não distingue nada entre concluídos: leia o veredito.'
          : ''}
      </p>

      <BreakdownTable
        title="Por qualidade do contexto entregue"
        rows={quality}
        source={source}
        minimum={minimum}
        footnote={`Só execuções que receberam contexto. "${qualityLabel('complete')}": nenhum item ficou de fora por falta de espaço e nenhuma fonte estava marcada como velha na hora da entrega (arquivo que mudou ou sumiu desde a indexação, conhecimento com arquivo ancorado alterado, dado de integração antigo). "${qualityLabel('degraded')}": houve item de fora por falta de espaço ou fonte velha, em qualquer entrega da execução. Fonte de atualidade desconhecida não conta como velha. "${qualityLabel('unknown')}": a entrega não trouxe nenhuma fonte. O registro não guarda o texto entregue, então a tela não mede se o contexto servia à tarefa: só esses sinais.`}
      />
      <BreakdownTable
        title="Por tamanho do impacto"
        rows={size}
        source={source}
        minimum={minimum}
        footnote={`Não é uma nota de dificuldade: é o tamanho do impacto, o número de arquivos que o impacto do workflow cita (o mapa lê no máximo 5 sem modelo e 8 com modelo; por isso o corte é ${manyFrom}). Execução sem esse dado fica em "${NO_DATA}": a de antes de o motor gravar o impacto, a que falhou antes dele e qualquer tipo que não seja workflow.`}
      />
      <BreakdownTable
        title="Qualidade e tamanho juntos"
        rows={both}
        source={source}
        minimum={minimum}
        footnote={`Só execuções que receberam contexto e têm os dois dados. Cada célula precisa de ${plural(minimum, 'execução terminada', 'execuções terminadas')}; as que ficaram sem dado em um dos eixos estão nas tabelas de um eixo só.`}
      />
    </section>
  );
}

function BreakdownTable({
  title,
  rows,
  source,
  minimum,
  footnote
}: {
  title: string;
  rows: Row[];
  source: string | null;
  minimum: number;
  footnote: string;
}) {
  return (
    <div className={styles.block}>
      <div className={styles.tableWrap}>
        <table className={styles.table}>
          <caption className={styles.caption}>{title}</caption>
          <thead>
            <tr>
              <th scope="col">Grupo</th>
              <th scope="col">Execuções</th>
              <th scope="col">Amostra</th>
              <th scope="col">{source === null ? 'Veredito' : `Veredito (${verdictSourceLabel(source)})`}</th>
              <th scope="col">Estado final</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((row) => {
              const sample = cellSample(row.cell, minimum);
              return (
                <tr key={row.key}>
                  <th scope="row">{row.label}</th>
                  <td>{row.cell.runs}</td>
                  <td>
                    {sample.enough
                      ? `${plural(sample.closed, 'terminada', 'terminadas')}`
                      : `${plural(sample.closed, 'terminada', 'terminadas')}: faltam ${sample.missing}`}
                  </td>
                  <td>{verdictText(source, row.cell)}</td>
                  <td>{stateText(row.cell)}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <p className={styles.note}>{footnote}</p>
    </div>
  );
}
