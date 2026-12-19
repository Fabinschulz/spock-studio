import type { SelectedProject } from '@/features/project-selection';
import { ActorMark, AppIcon, Term } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { Button, useFormContext } from '@mariliz/ui-kit';
import { useId, type ReactNode } from 'react';
import { useNavigate } from 'react-router';

import { dataLeavingComputer } from '../domain/request-options';
import styles from './request-summary.module.scss';

function Block({ title, children }: { title: string; children: ReactNode }) {
  const titleId = useId();
  return (
    <section className={styles.block} aria-labelledby={titleId}>
      <h3 id={titleId} className={styles.blockTitle}>
        {title}
      </h3>
      {children}
    </section>
  );
}

/** Onde o impacto será analisado: só o que a tela já sabe do projeto aberto. */
function ProjectBlock({ project }: { project: SelectedProject }) {
  const navigate = useNavigate();
  return (
    <Block title="Projeto">
      <p className={styles.projectName}>{project.displayName}</p>
      <code className={styles.projectPath}>{project.displayPath}</code>
      <Button
        type="button"
        variant="text"
        color="inherit"
        size="small"
        className={styles.projectAction}
        startIcon={<AppIcon name="settings" size="sm" />}
        onClick={() => navigate(pathTo('configure'))}
      >
        Configurar projeto
      </Button>
    </Block>
  );
}

function StepsBlock() {
  return (
    <Block title="O que acontece ao iniciar">
      <ol className={styles.steps}>
        <li>
          <ActorMark actor="spock" /> planeja e analisa fora do repositório.
        </li>
        <li>
          <ActorMark actor="person" /> acompanha cada etapa na tela de execução.
        </li>
        <li>
          <ActorMark actor="spock" /> não grava nada no repositório sem a sua aprovação.
          <span className={styles.lock} aria-hidden="true">
            <AppIcon name="secure" size="inherit" />
          </span>
        </li>
      </ol>
    </Block>
  );
}

/** Muda com a escolha do modelo: é a resposta direta a "o que vai sair daqui?". */
function DataLeavingBlock() {
  const { watch } = useFormContext();
  const data = dataLeavingComputer(Boolean(watch('useModel')));
  return (
    <Block title="O que sai do computador">
      <p className={data.leaves ? styles.leaves : styles.stays}>
        <span aria-hidden="true">
          <AppIcon name={data.leaves ? 'cloud' : 'safe'} size="sm" />
        </span>
        {data.title}
      </p>
      <p className={styles.detail}>
        {data.detail}
        {data.leaves ? (
          <>
            {' '}
            O gasto fica limitado ao <Term id="token">teto de tokens</Term> por execução, que você ajusta em Conexões ›
            Modelos de IA.
          </>
        ) : null}
      </p>
    </Block>
  );
}

/** O resumo do que vai acontecer, ao lado do formulário: o projeto, os passos e o que sai do computador. */
export function RequestSummary({ project }: { project: SelectedProject }) {
  const titleId = useId();
  return (
    <section className={styles.summary} aria-labelledby={titleId}>
      <h2 id={titleId} className={styles.title}>
        Antes de iniciar
      </h2>
      <ProjectBlock project={project} />
      <StepsBlock />
      <DataLeavingBlock />
    </section>
  );
}
