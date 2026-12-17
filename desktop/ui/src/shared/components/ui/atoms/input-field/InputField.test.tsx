import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { describe, expect, it } from 'vitest';

import { AppProviders } from '@/shared/components/providers';
import { expectNoA11yViolations } from '@/test/a11y';
import { SearchField } from '../search-field';

import { InputField } from './InputField';

function Named() {
  const [value, setValue] = useState('');
  return (
    <InputField
      label="Nome do projeto"
      helperText="Aparece no menu."
      value={value}
      onChange={(event) => setValue(event.target.value)}
    />
  );
}

describe('InputField', () => {
  it('liga rótulo e texto de apoio ao campo e fica no tamanho pequeno', async () => {
    const { container } = render(
      <AppProviders>
        <Named />
      </AppProviders>
    );
    const field = screen.getByRole('textbox', { name: 'Nome do projeto' });

    await userEvent.type(field, 'loja-web');

    expect(field).toHaveValue('loja-web');
    expect(field).toHaveAccessibleDescription('Aparece no menu.');
    expect(container.querySelector('.MuiInputBase-sizeSmall')).not.toBeNull();
    // O rótulo fica sempre acima: encolhido desde o início.
    expect(container.querySelector('.MuiInputLabel-shrink')).not.toBeNull();
    await expectNoA11yViolations(container);
  });

  it('mantém o que quem usa passa nos slots, como objeto ou como função', () => {
    render(
      <AppProviders>
        <InputField label="Com adorno" slotProps={{ input: { endAdornment: <span>fim</span> } }} />
        <InputField label="Com função" slotProps={{ htmlInput: () => ({ 'data-testid': 'dinamico' }) }} />
      </AppProviders>
    );

    expect(screen.getByText('fim')).toBeInTheDocument();
    expect(screen.getByTestId('dinamico')).toBeInTheDocument();
  });

  it('serve de select com as opções do kit', async () => {
    function Choice() {
      const [value, setValue] = useState('dev');
      return (
        <InputField
          select
          label="De"
          value={value}
          onChange={(event) => setValue(event.target.value)}
          slotProps={{ select: { native: true } }}
        >
          <option value="dev">Desenvolvimento</option>
          <option value="hml">Homologação</option>
        </InputField>
      );
    }
    render(
      <AppProviders>
        <Choice />
      </AppProviders>
    );

    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'De' }), 'hml');

    expect(screen.getByRole('combobox', { name: 'De' })).toHaveValue('hml');
  });
});

describe('SearchField', () => {
  it('é um InputField de busca com nome acessível e sem rótulo visível', async () => {
    function Search() {
      const [value, setValue] = useState('');
      return (
        <SearchField
          label="Buscar telas"
          placeholder="Buscar"
          value={value}
          onChange={(event) => setValue(event.target.value)}
          shortcut="/"
        />
      );
    }
    const { container } = render(
      <AppProviders>
        <Search />
      </AppProviders>
    );
    const field = screen.getByRole('searchbox', { name: 'Buscar telas' });

    await userEvent.type(field, 'pr');

    expect(field).toHaveValue('pr');
    expect(container.querySelector('label')).toBeNull();
    await expectNoA11yViolations(container);
  });
});
