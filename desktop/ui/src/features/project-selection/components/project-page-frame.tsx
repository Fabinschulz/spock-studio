import { Page } from '@/shared/components';
import { Fragment, type ReactNode } from 'react';

import type { SelectedProject } from '../domain/types';
import { NoProjectState } from './no-project-state';

interface ProjectPageFrameProps {
  project: SelectedProject | null;
  /** O título da tela enquanto não há projeto aberto. */
  title: string;
  /** Prefixo de domínio no cabeçalho quando ainda não há projeto (ex.: Inteligência). */
  meta?: string;
  children: (project: SelectedProject) => ReactNode;
}

/** Com projeto, remonta ao trocar de projeto, para nada de um aparecer, nem por um instante, no outro. */
export function ProjectPageFrame({ project, title, meta, children }: ProjectPageFrameProps) {
  if (!project) {
    return (
      <Page title={title} meta={meta}>
        <NoProjectState />
      </Page>
    );
  }
  return <Fragment key={project.projectId}>{children(project)}</Fragment>;
}
