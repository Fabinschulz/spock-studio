import { expectNoA11yViolations } from '@/test/a11y';
import { render, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { EvidenceList } from '../../../components/evidence/evidence-list';
import type { EvidenceView } from '../../../domain/run-workspace';

const item = (filePath: string, freshness: EvidenceView['freshness'], chunk = '1'): EvidenceView => ({
  chunkId: `${filePath}#${chunk}`,
  filePath,
  excerpt: null,
  score: null,
  hash: 'abcdef012345',
  citedByImpact: false,
  freshness
});

// O arquivo que pede conferência também aparece no aviso; a linha da lista é a que traz o trecho.
const rowOf = (path: string) =>
  screen
    .getAllByText(path, { selector: 'span' })
    .map((element) => element.closest('li')!)
    .find((row) => row.textContent?.includes('Trecho'))!;

describe('EvidenceList e o frescor da evidência', () => {
  it('cada linha diz, em texto discreto, como o arquivo está em relação ao que o índice leu', async () => {
    const { container } = render(
      <EvidenceList
        items={[
          item('src/igual.ts', 'current'),
          item('src/editado.ts', 'changed'),
          item('src/apagado.ts', 'missing'),
          item('src/secreto.ts', 'unknown')
        ]}
      />
    );

    expect(rowOf('src/igual.ts')).toHaveTextContent('Ainda igual ao que o índice leu');
    expect(rowOf('src/editado.ts')).toHaveTextContent('Mudou depois de indexado');
    expect(rowOf('src/apagado.ts')).toHaveTextContent('O arquivo não existe mais');
    expect(rowOf('src/secreto.ts')).toHaveTextContent('Não deu para conferir');
    expect(container).not.toHaveTextContent(/depois da execução/i);
    await expectNoA11yViolations(container);
  });

  it('o grupo "Pedem conferência" lista cada arquivo que mudou ou sumiu uma vez só', async () => {
    const { container } = render(
      <EvidenceList
        items={[
          item('src/editado.ts', 'changed', 'a'),
          item('src/editado.ts', 'changed', 'b'),
          item('src/apagado.ts', 'missing'),
          item('src/igual.ts', 'current')
        ]}
      />
    );

    const review = screen.getByRole('region', { name: 'Pedem conferência (2)' });
    const entries = within(review).getAllByRole('listitem');
    expect(entries.map((entry) => entry.textContent)).toEqual([
      'src/editado.ts · Mudou depois de indexado',
      'src/apagado.ts · O arquivo não existe mais'
    ]);
    await expectNoA11yViolations(container);
  });

  it('sem nada que mudou ou sumiu, o grupo não aparece', () => {
    render(
      <EvidenceList
        items={[item('src/igual.ts', 'current'), item('src/secreto.ts', 'unknown'), item('src/velho.ts', null)]}
      />
    );

    expect(screen.queryByTestId('evidence-review')).not.toBeInTheDocument();
    expect(screen.queryByText(/Pedem conferência/)).not.toBeInTheDocument();
  });

  it('evidência antiga, sem o campo, e referência da Organização não conferida ficam sem rótulo', () => {
    render(<EvidenceList items={[item('src/velho.ts', null), item('@reference/catalogo/backend.md', 'unknown')]} />);

    expect(rowOf('src/velho.ts')).not.toHaveTextContent(/índice leu|indexado|não existe|conferir/);
    expect(rowOf('@reference/catalogo/backend.md')).not.toHaveTextContent(/conferir/);
  });
});
