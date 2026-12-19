import { readdirSync, statSync } from 'node:fs';
import { join, relative, sep } from 'node:path';
import { describe, expect, it } from 'vitest';

/**
 * A estrutura de `src/features/<feature>/` é regra, não costume (docs/architecture/frontend-architecture.md): testes só em `tests/`
 * e, na raiz, só a API pública e as páginas. Quem cria um arquivo no lugar errado vê este teste falhar com o caminho dele.
 */
// O vitest roda na pasta do app (desktop/ui); em jsdom `import.meta.url` não é um caminho de arquivo.
const FEATURES = join(process.cwd(), 'src', 'features');

function walk(dir: string): string[] {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    return statSync(path).isDirectory() ? walk(path) : [path];
  });
}

const files = walk(FEATURES).map((path) => relative(FEATURES, path).split(sep).join('/'));
const TEST_FILE = /\.test\.(ts|tsx)$/;

/** O que pode ficar solto na raiz de uma feature: a API pública, as páginas e o estilo delas. */
const ROOT_FILE = /^(index\.ts|[a-z0-9-]+-page\.tsx|[a-z0-9-]+\.module\.scss)$/;

describe('estrutura de src/features', () => {
  it('todo teste mora em <feature>/tests/', () => {
    const outside = files.filter((file) => TEST_FILE.test(file) && !file.split('/').includes('tests'));
    expect(outside).toEqual([]);
  });

  it('dublê, fixture e helper de teste moram em <feature>/tests/support/', () => {
    const outside = files.filter((file) => /(^|\/)test-support\//.test(file));
    expect(outside).toEqual([]);
  });

  it('a raiz de uma feature só tem index.ts, páginas e o estilo delas', () => {
    const loose = files.filter((file) => file.split('/').length === 2 && !ROOT_FILE.test(file.split('/')[1]!));
    expect(loose).toEqual([]);
  });
});
