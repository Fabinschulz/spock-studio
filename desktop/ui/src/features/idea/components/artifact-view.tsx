import { Disclosure, FilterChip, StatusChip } from '@/shared/components';
import {
  ideaArchitectureView,
  ideaBacklogView,
  ideaSpecificationView,
  type IdeaArtifact,
  type IdeaStage
} from '@/shared/schema';
import { useState, type ReactNode } from 'react';

import { InterfaceFormat } from './interface-format';
import styles from './stage.module.scss';

export function ArtifactView({ stage, artifact }: { stage: IdeaStage; artifact: IdeaArtifact }) {
  if (stage === 'specification') return <Specification artifact={artifact} />;
  if (stage === 'architecture') return <Architecture artifact={artifact} />;
  return <Backlog artifact={artifact} />;
}

// MoSCoW em português: o código em inglês que o modelo escreve fica no `title`, para quem confere com o arquivo.
const PRIORITY = {
  must: { label: 'Obrigatório', tone: 'warning' },
  should: { label: 'Importante', tone: 'info' },
  could: { label: 'Desejável', tone: 'neutral' }
} as const;
type Priority = keyof typeof PRIORITY;

function Specification({ artifact }: { artifact: IdeaArtifact }) {
  const spec = ideaSpecificationView.parse(artifact);
  const [filter, setFilter] = useState<Priority | 'all'>('all');
  const count = (priority: Priority) => spec.requirements.filter((item) => item.priority === priority).length;
  const present = (Object.keys(PRIORITY) as Priority[]).filter((priority) => count(priority) > 0);
  const shown = filter === 'all' ? spec.requirements : spec.requirements.filter((item) => item.priority === filter);

  return (
    <div className={styles.artifact}>
      <header className={styles.lead}>
        <h3 className={styles.title}>{spec.title}</h3>
        <p className={styles.problem}>{spec.problem}</p>
      </header>

      <div className={styles.columns}>
        <Block title="Usuários">
          <Chips items={spec.users} />
        </Block>
        <Block title="Objetivos">
          <Bullets items={spec.goals} />
        </Block>
      </div>

      <Block title="Requisitos" hint={`${spec.requirements.length} no total`}>
        {present.length > 1 ? (
          <div className={styles.filters} role="group" aria-label="Filtrar requisitos por prioridade">
            <FilterChip
              label="Todos"
              count={spec.requirements.length}
              selected={filter === 'all'}
              onClick={() => setFilter('all')}
            />
            {present.map((priority) => (
              <FilterChip
                key={priority}
                label={PRIORITY[priority].label}
                count={count(priority)}
                selected={filter === priority}
                onClick={() => setFilter(priority)}
              />
            ))}
          </div>
        ) : null}
        <ul className={styles.items} aria-label="Requisitos">
          {shown.map((item) => (
            <li key={item.id} className={styles.item}>
              <div className={styles.itemHead}>
                <Id>{item.id}</Id>
                <span title={item.priority}>
                  <StatusChip tone={PRIORITY[item.priority as Priority]?.tone ?? 'neutral'}>
                    {PRIORITY[item.priority as Priority]?.label ?? item.priority}
                  </StatusChip>
                </span>
              </div>
              <p className={styles.itemText}>{item.text}</p>
            </li>
          ))}
        </ul>
      </Block>

      {spec.nonFunctional.length > 0 ? (
        <Block title="Requisitos não funcionais">
          <ul className={styles.items} aria-label="Requisitos não funcionais">
            {spec.nonFunctional.map((item) => (
              <li key={item.id} className={styles.item}>
                <div className={styles.itemHead}>
                  <Id>{item.id}</Id>
                </div>
                <p className={styles.itemText}>{item.text}</p>
              </li>
            ))}
          </ul>
        </Block>
      ) : null}

      <div className={styles.columns}>
        {spec.outOfScope.length > 0 ? (
          <Block title="Fora do escopo" hint="o que esta versão não faz">
            <Chips items={spec.outOfScope} muted />
          </Block>
        ) : null}
        {spec.openQuestions.length > 0 ? (
          <section className={styles.callout}>
            <h4 className={styles.blockTitle}>Perguntas em aberto</h4>
            <span className={styles.hint}>Vale decidir antes de aprovar, se der.</span>
            <Bullets items={spec.openQuestions} />
          </section>
        ) : null}
      </div>
    </div>
  );
}

function Architecture({ artifact }: { artifact: IdeaArtifact }) {
  const architecture = ideaArchitectureView.parse(artifact);
  return (
    <div className={styles.artifact}>
      <header className={styles.lead}>
        <h3 className={styles.title}>{architecture.style}</h3>
        <p className={styles.problem}>{architecture.summary}</p>
      </header>

      {architecture.components.length > 0 ? (
        <Block title="Componentes" hint={`${architecture.components.length} no total`}>
          <ul className={styles.items} aria-label="Componentes">
            {architecture.components.map((item) => (
              <li key={item.id} className={styles.item}>
                <div className={styles.itemHead}>
                  <Id>{item.id}</Id> <strong className={styles.itemTitle}>{item.name}</strong>
                  <Tags label="Atende a" items={item.requirements} />
                </div>
                <p className={styles.itemText}>{item.responsibility}</p>
              </li>
            ))}
          </ul>
        </Block>
      ) : null}

      {architecture.stack.length > 0 ? (
        <Block title="Stack" hint="a escolha de cada área e o porquê">
          <ul className={styles.items} aria-label="Stack">
            {architecture.stack.map((item) => (
              <li key={item.area} className={styles.item}>
                <div className={styles.itemHead}>
                  <strong className={styles.itemTitle}>{item.area}</strong>
                  <StatusChip tone="info">{item.choice}</StatusChip>
                  <Tags label="Atende a" items={item.requirements} />
                </div>
                <p className={styles.reason}>{item.reason}</p>
                <Disclosure summary="Como o Spock chegou a esta escolha">
                  <ul className={styles.criteria}>
                    {item.question ? (
                      <li>
                        Critério: pergunta {item.question} do catálogo, opção {item.option}, fatores{' '}
                        {item.factors.join(', ')}
                      </li>
                    ) : null}
                    {item.alternatives.map((alternative) => (
                      <li key={alternative.choice}>
                        Descartado: {alternative.choice} ({alternative.whyNot})
                      </li>
                    ))}
                    {item.tradeoffs ? <li>Trade-off: {item.tradeoffs}</li> : null}
                    {item.exception ? <li>Exceção: {item.exception}</li> : null}
                  </ul>
                </Disclosure>
              </li>
            ))}
          </ul>
        </Block>
      ) : null}

      {architecture.interfaceAnalysis ? <InterfaceFormat analysis={architecture.interfaceAnalysis} /> : null}

      {architecture.factors.length > 0 ? (
        <Block title="Fatores da escolha">
          <ul className={styles.items} aria-label="Fatores da escolha">
            {architecture.factors.map((factor) => (
              <li key={factor.id} className={styles.item}>
                <div className={styles.itemHead}>
                  <Id>{factor.id}</Id>{' '}
                  <span className={styles.hint}>
                    ({factor.criterion}, favorece {factor.favors})
                  </span>
                </div>
                <p className={styles.itemText}>{factor.fact}</p>
              </li>
            ))}
          </ul>
        </Block>
      ) : null}

      <div className={styles.columns}>
        {architecture.risks.length > 0 ? (
          <Block title="Riscos">
            <Bullets items={architecture.risks.map((item) => `${item.text} Mitigação: ${item.mitigation}`)} />
          </Block>
        ) : null}
        {architecture.decisions.length > 0 ? (
          <Block title="Decisões">
            <Bullets
              items={architecture.decisions.map((item) => (
                <>
                  <strong>{item.title}</strong>: {item.choice}. {item.reason}
                </>
              ))}
            />
          </Block>
        ) : null}
      </div>
    </div>
  );
}

function Backlog({ artifact }: { artifact: IdeaArtifact }) {
  const backlog = ideaBacklogView.parse(artifact);
  return (
    <div className={styles.artifact}>
      {backlog.interfaceAnalysis ? <InterfaceFormat analysis={backlog.interfaceAnalysis} compact level={3} /> : null}
      {backlog.epics.map((epic) => (
        <Block
          key={epic.id}
          level={3}
          title={`${epic.id} ${epic.title}`}
          hint={`${epic.stories.length} ${epic.stories.length === 1 ? 'história' : 'histórias'}`}
        >
          <ul className={styles.items} aria-label={`Histórias de ${epic.title}`}>
            {epic.stories.map((story) => (
              <li key={story.id} className={styles.item}>
                <div className={styles.itemHead}>
                  <Id>{story.id}</Id> <strong className={styles.itemTitle}>{story.title}</strong>
                  <div className={styles.tags}>
                    <StatusChip>{story.estimate}</StatusChip>
                    <Tags label="Atende a" items={story.requirements} />
                  </div>
                </div>
                <Disclosure summary={`Critérios de aceite (${story.acceptance.length})`}>
                  <ul className={styles.criteria}>
                    {story.acceptance.map((criterion) => (
                      <li key={criterion}>{criterion}</li>
                    ))}
                  </ul>
                </Disclosure>
              </li>
            ))}
          </ul>
        </Block>
      ))}
    </div>
  );
}

// Sob o título da etapa, cada bloco é um nível abaixo; os épicos do backlog não têm título acima deles.
function Block({
  title,
  hint,
  level = 4,
  children
}: {
  title: string;
  hint?: string;
  level?: 3 | 4;
  children: ReactNode;
}) {
  const Heading = level === 3 ? 'h3' : 'h4';
  return (
    <section className={styles.block}>
      <div className={styles.blockHead}>
        <Heading className={styles.blockTitle}>{title}</Heading>
        {hint ? <span className={styles.hint}>{hint}</span> : null}
      </div>
      {children}
    </section>
  );
}

function Id({ children }: { children: ReactNode }) {
  return <span className={styles.id}>{children}</span>;
}

// Os itens vêm do modelo e podem repetir texto; a posição é estável enquanto a etapa não muda.
function Chips({ items, muted = false }: { items: string[]; muted?: boolean }) {
  return (
    <ul className={muted ? `${styles.chips} ${styles.muted}` : styles.chips}>
      {items.map((item, index) => (
        <li key={index} className={styles.chip}>
          {item}
        </li>
      ))}
    </ul>
  );
}

function Bullets({ items }: { items: ReactNode[] }) {
  return (
    <ul className={styles.bullets}>
      {items.map((item, index) => (
        <li key={index}>{item}</li>
      ))}
    </ul>
  );
}

function Tags({ label, items }: { label: string; items: string[] }) {
  if (items.length === 0) return null;
  return (
    <span className={styles.hint}>
      {label} {items.join(', ')}
    </span>
  );
}
