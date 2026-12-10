import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes, useNavigate } from 'react-router';
import { describe, expect, it } from 'vitest';

import { returnState } from '@/shared/routing';

import { ReturnBar } from './ReturnBar';

function Settings() {
  const navigate = useNavigate();
  return <button onClick={() => navigate('/conexoes/modelos/outra')}>Ir a outra tela de configuração</button>;
}

function renderFlow() {
  render(
    <MemoryRouter
      initialEntries={[
        '/execucao/run-1',
        {
          pathname: '/conexoes/modelos',
          state: returnState({ to: 'runs', label: 'a execução', path: '/execucao/run-1' })
        }
      ]}
      initialIndex={1}
    >
      <ReturnBar />
      <Routes>
        <Route path="/execucao/:id" element={<p>Tela da execução</p>} />
        <Route path="/conexoes/modelos" element={<Settings />} />
        <Route path="/conexoes/modelos/outra" element={<p>Outra tela de configuração</p>} />
      </Routes>
    </MemoryRouter>
  );
}

describe('barra de retorno', () => {
  it('leva de volta à etapa de onde a pessoa saiu e some ao chegar', async () => {
    renderFlow();
    await userEvent.click(screen.getByRole('button', { name: 'Voltar para a execução' }));

    expect(screen.getByText('Tela da execução')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Voltar para/ })).not.toBeInTheDocument();
  });

  it('continua à vista quando a pessoa circula por outras telas de configuração', async () => {
    renderFlow();
    await userEvent.click(screen.getByRole('button', { name: 'Ir a outra tela de configuração' }));

    expect(screen.getByText('Outra tela de configuração')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Voltar para a execução' })).toBeInTheDocument();
  });

  it('pode ser dispensada', async () => {
    renderFlow();
    await userEvent.click(screen.getByRole('button', { name: 'Dispensar' }));

    expect(screen.queryByRole('button', { name: /Voltar para/ })).not.toBeInTheDocument();
  });

  it('não aparece para quem chegou pelo menu', () => {
    render(
      <MemoryRouter initialEntries={['/conexoes/modelos']}>
        <ReturnBar />
      </MemoryRouter>
    );
    expect(screen.queryByRole('button', { name: /Voltar para/ })).not.toBeInTheDocument();
  });
});
