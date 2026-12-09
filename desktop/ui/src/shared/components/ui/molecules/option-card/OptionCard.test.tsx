import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { OptionCard, OptionCardGroup } from './OptionCard';

function renderGroup(values: string[]) {
  render(
    <OptionCardGroup legend="Escolha">
      {values.map((value) => (
        <OptionCard key={value} name="grupo" value={value} checked={false} onSelect={() => undefined} title={value} />
      ))}
    </OptionCardGroup>
  );
  return screen.getByRole('radio', { name: values[0] }).closest('label')!.parentElement!;
}

describe('OptionCardGroup', () => {
  it('informa à grade quantas opções existem, para o CSS evitar a opção sozinha na segunda linha', () => {
    expect(renderGroup(['a', 'b', 'c', 'd'])).toHaveAttribute('data-count', '4');
  });

  it('não conta o que não é opção', () => {
    render(
      <OptionCardGroup legend="Escolha">
        <OptionCard name="grupo" value="a" checked={false} onSelect={() => undefined} title="a" />
        {null}
        {false}
        <OptionCard name="grupo" value="b" checked={false} onSelect={() => undefined} title="b" />
      </OptionCardGroup>
    );

    expect(screen.getByRole('radio', { name: 'a' }).closest('label')!.parentElement).toHaveAttribute('data-count', '2');
  });
});
