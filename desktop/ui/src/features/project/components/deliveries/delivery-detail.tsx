import { intentLabel, sectionLabel } from '@/features/context';
import { Disclosure, LinkButton, StatusChip } from '@/shared/components';
import { executionPath } from '@/shared/routing';
import type { ContextDelivery } from '@/shared/schema';
import { formatEngineDate, runStateLabel } from '@/shared/utils';
import { useState, type ReactNode } from 'react';
import { useNavigate } from 'react-router';

import { itemsByClassification, limitItems, omissionGroups } from '../../domain/delivery-detail';
import { channelLabel, freshnessLabel, roleLabel, toolLabel, whyDelivered } from '../../domain/delivery-labels';
import { budgetRatio, omittedCount } from '../../domain/delivery-summary';
import { count } from '../../domain/knowledge-text';
import { BudgetBar } from './budget-bar';
import styles from './delivery-detail.module.scss';
import { DeliveryFlow } from './delivery-flow';

/** Itens por entrega antes do "Ver todas": uma entrega pode trazer dezenas, e a lista é para conferir, não para rolar. */
export const VISIBLE_ITEMS = 10;

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className={styles.section}>
      <h3 className={styles.title}>{title}</h3>
      {children}
    </section>
  );
}

type Fact = [string, ReactNode];

const mono = (value: string) => <span className={styles.mono}>{value}</span>;

function Facts({ items }: { items: Fact[] }) {
  return (
    <dl className={styles.facts}>
      {items.map(([label, value]) => (
        <div key={label} className={styles.fact}>
          <dt>{label}</dt>
          <dd>{value}</dd>
        </div>
      ))}
    </dl>
  );
}

/**
 * O detalhe de uma entrega, na ordem das perguntas de quem a abre: para quem e quando, por que, o que foi, quais informações,
 * o que ficou de fora e o impacto. O texto entregue não é guardado pelo motor, então o painel mostra origem, classificação,
 * atualidade e hash, nunca o conteúdo. Quem usa deve dar `key` por entrega: o "Ver todas" volta ao fechado.
 */
export function DeliveryDetail({
  delivery,
  runState
}: {
  delivery: ContextDelivery;
  /** Como a execução relacionada terminou; nulo quando o registro de execuções não a tem e indefinido quando ainda não foi lida. */
  runState?: string | null;
}) {
  const navigate = useNavigate();
  const [allItems, setAllItems] = useState(false);
  const groups = itemsByClassification(delivery.sources);
  const shown = limitItems(groups, allItems ? null : VISIBLE_ITEMS);
  const hidden = delivery.sources.length - shown.reduce((total, group) => total + group.items.length, 0);
  const omissions = omissionGroups(delivery);
  const outside = omittedCount(delivery);
  const ratio = budgetRatio(delivery);
  const budget = `${delivery.usedTokens} de ${delivery.budgetTokens} tokens`;

  return (
    <div className={styles.detail}>
      <Section title="Para quem e quando">
        <Facts
          items={[
            ['Ferramenta', toolLabel(delivery)],
            ['Canal', channelLabel(delivery.channel)],
            ['Papel', roleLabel(delivery.role)],
            ['Quando', formatEngineDate(delivery.deliveredAt)],
            ...(delivery.taskKey ? ([['Tarefa', delivery.taskKey]] as Fact[]) : []),
            ...(delivery.runId && runState !== undefined
              ? ([['Resultado da execução', runState === null ? 'Sem dado' : runStateLabel(runState)]] as Fact[])
              : [])
          ]}
        />
        {delivery.runId ? (
          <div>
            <LinkButton onClick={() => navigate(executionPath(delivery.runId!))}>Execução relacionada</LinkButton>
          </div>
        ) : null}
      </Section>

      <Section title="Por que foi entregue">
        <p>{whyDelivered(delivery)}</p>
        <p className={styles.muted}>Intenção: {intentLabel(delivery.intent)}.</p>
        {delivery.reused ? (
          <p className={styles.muted}>
            Pacote reaproveitado: já estava montado ({formatEngineDate(delivery.composedAt)}) e foi entregue de novo.
          </p>
        ) : null}
      </Section>

      <Section title="O que foi entregue">
        <DeliveryFlow delivery={delivery} />
      </Section>

      <Section title="Quais informações foram usadas">
        {delivery.sources.length === 0 ? (
          <p className={styles.muted}>Este registro não lista as fontes.</p>
        ) : (
          <>
            {shown.map((group) => (
              <div key={group.code} className={styles.group}>
                <h4 className={styles.groupTitle}>
                  <StatusChip tone={group.tone}>{group.label}</StatusChip>
                </h4>
                <ul className={styles.items} aria-label={`${group.label}, itens da entrega`}>
                  {group.items.map((source) => (
                    <li key={`${source.section}/${source.ref}`} className={styles.item}>
                      {mono(source.ref)}
                      <span className={styles.muted}>
                        {sectionLabel(source.section)} · {freshnessLabel(source.freshness)}
                      </span>
                    </li>
                  ))}
                </ul>
              </div>
            ))}
            {hidden > 0 ? (
              <div>
                <LinkButton onClick={() => setAllItems(true)}>Ver todas ({delivery.sources.length})</LinkButton>
              </div>
            ) : null}
          </>
        )}
      </Section>

      <Section title="O que ficou de fora">
        {omissions.length === 0 ? (
          <p className={styles.muted}>Nenhum item ficou de fora.</p>
        ) : (
          <ul className={styles.items} aria-label="Itens que ficaram de fora, por motivo">
            {omissions.map((group) => (
              <li key={group.code} className={styles.item}>
                <span>
                  {group.headline} ({group.count})
                </span>
                {group.refs.length > 0 ? <span className={styles.mono}>{group.refs.join(', ')}</span> : null}
              </li>
            ))}
          </ul>
        )}
      </Section>

      <Section title="Impacto">
        <div className={styles.budget}>
          <BudgetBar ratio={ratio} label="Orçamento de tokens usado" text={budget} />
          <span>{budget}</span>
        </div>
        <p className={styles.muted}>
          {outside === 0 ? 'Nenhum item ficou de fora.' : `${count(outside, 'item ficou', 'itens ficaram')} de fora.`}
        </p>
        <p className={styles.muted}>O Spock ainda não mede quanto esta entrega melhorou o resultado.</p>
      </Section>

      <Disclosure summary="Detalhes técnicos">
        <Facts
          items={[
            ['Hash do pacote', mono(delivery.packageHash)],
            ['Versão do contexto', mono(delivery.contextVersion)],
            ...(delivery.indexGeneration ? ([['Geração do índice', mono(delivery.indexGeneration)]] as Fact[]) : []),
            ['Contagem de tokens', delivery.tokenMethod],
            ['Consumidor', delivery.consumer],
            ['Montado em', formatEngineDate(delivery.composedAt)]
          ]}
        />
        {delivery.sources.length > 0 ? (
          <ul className={styles.items} aria-label="Hash de cada fonte">
            {delivery.sources.map((source) => (
              <li key={`${source.section}/${source.ref}`} className={styles.item}>
                <span className={styles.mono}>{source.ref}</span>
                <span className={styles.muted}>
                  {source.hash}
                  {source.observedAt ? ` · visto ${formatEngineDate(source.observedAt)}` : ''}
                </span>
              </li>
            ))}
          </ul>
        ) : null}
      </Disclosure>
    </div>
  );
}
