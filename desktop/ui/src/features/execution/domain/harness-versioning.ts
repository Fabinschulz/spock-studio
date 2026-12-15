import type { ProjectHarness } from '@/shared/schema';

const MAX_FILES = 6;

export interface HarnessNotVersioned {
  /** Os arquivos do Harness que estão na pasta do projeto e não estão na base da tarefa. */
  files: string[];
  /** O mesmo texto que o motor escreve no aviso do preparo: diz a base, o efeito e o que fazer. */
  message: string;
}

/**
 * O Harness que o Configurar aplicou fica sem commit na pasta do projeto, e a worktree da tarefa é cortada do commit da base:
 * ela nasce sem ele. Só `missing` é aviso; "não sei" (leitura que falhou, motor antigo) e "tudo versionado" não dizem nada.
 */
export function harnessNotVersioned(harness: ProjectHarness | null | undefined): HarnessNotVersioned | null {
  const versioning = harness?.versioning;
  if (!versioning || versioning.state !== 'missing') return null;
  return { files: versioning.missingFiles, message: versioning.message };
}

/** Os nomes para o pedido ao agente, sem listar um projeto inteiro. */
export function missingFilesText(files: readonly string[]): string {
  const shown = files.slice(0, MAX_FILES).join(', ');
  return files.length > MAX_FILES ? `${shown} e mais ${files.length - MAX_FILES}` : shown;
}
