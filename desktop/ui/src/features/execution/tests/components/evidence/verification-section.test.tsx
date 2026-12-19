import { expectNoA11yViolations } from '@/test/a11y';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { VerificationSection } from '../../../components/evidence/verification-section';
import type * as verifications from '../../../domain/verifications';
import type { Evaluation, Verification } from '../../../domain/verifications';

// Só o contrato de vários juízes precisa trocar a lista; todo o resto usa a regra de verdade.
const override = vi.hoisted(() => ({ list: null as unknown[] | null }));
vi.mock('../../../domain/verifications', async (importActual) => {
  const actual = await importActual<typeof verifications>();
  return {
    ...actual,
    deriveVerifications: (...args: Parameters<typeof actual.deriveVerifications>) =>
      override.list ?? actual.deriveVerifications(...args)
  };
});

const judged = (judge: 'passed' | 'failed', tokens = 340): Evaluation => ({
  verdict: 'deterministic',
  judge,
  tokens,
  judgment: {
    criteriaVersion: '1',
    scores: { plan_quality: 2, request_fit: 5 },
    rationale: 'O plano é genérico demais.',
    evidence: [],
    model: 'gpt-4o-mini',
    modelVersion: 'gpt-4o-mini-2024-07-18'
  }
});

const notRun: Evaluation = { verdict: 'deterministic', judge: 'not_run', tokens: 0 };

beforeEach(() => {
  override.list = null;
});

describe('VerificationSection', () => {
  it('diz quem decide e que a opinião do modelo só fica registrada', () => {
    render(<VerificationSection evaluation={judged('passed')} limitations={[]} />);

    expect(screen.getByText(/Quem decide: regras que o Spock confere \(veredito determinístico\)/)).toBeInTheDocument();
    expect(screen.getByText(/A opinião do modelo fica registrada e não decide o resultado/)).toBeInTheDocument();
    expect(screen.getByText(/Ela não decide o resultado da execução/)).toBeInTheDocument();
  });

  it('o juiz que passou mostra as notas em barras com o texto "N de 5"', async () => {
    const { container } = render(<VerificationSection evaluation={judged('passed')} limitations={[]} />);

    expect(screen.getByText('Passou')).toBeInTheDocument();
    expect(screen.getByText('Todos os critérios alcançaram a nota mínima.')).toBeInTheDocument();
    const meter = screen.getByRole('meter', { name: 'Atendimento ao pedido' });
    expect(meter).toHaveAttribute('aria-valuenow', '5');
    expect(meter).toHaveAttribute('aria-valuemax', '5');
    expect(screen.getByText('5 de 5')).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('abaixo do mínimo, o texto diz, e não só a cor', async () => {
    const { container } = render(<VerificationSection evaluation={judged('failed')} limitations={[]} />);

    expect(screen.getByText('Abaixo do mínimo')).toBeInTheDocument();
    expect(screen.getByText('Algum critério ficou abaixo da nota mínima.')).toBeInTheDocument();
    expect(screen.getByText('2 de 5 (abaixo do mínimo)')).toBeInTheDocument();
    expect(screen.getByRole('meter', { name: 'Qualidade do plano' })).toHaveAttribute('aria-valuetext', '2 de 5');
    await expectNoA11yViolations(container);
  });

  it('a justificativa fica recolhida e o modelo aparece em texto pequeno', async () => {
    render(<VerificationSection evaluation={judged('passed')} limitations={[]} />);
    const user = userEvent.setup();

    expect(screen.getByText(/gpt-4o-mini-2024-07-18/)).toBeInTheDocument();
    expect(screen.getByText('Ver a justificativa').closest('details')).not.toHaveAttribute('open');

    await user.click(screen.getByText('Ver a justificativa'));

    expect(screen.getByText('O plano é genérico demais.')).toBeVisible();
  });

  it('mostra os tokens da avaliação só quando houve gasto', () => {
    const { rerender } = render(<VerificationSection evaluation={judged('passed', 340)} limitations={[]} />);
    expect(screen.getByText('Tokens da avaliação: 340')).toBeInTheDocument();

    rerender(<VerificationSection evaluation={notRun} limitations={[]} />);
    expect(screen.queryByText(/Tokens da avaliação/)).not.toBeInTheDocument();
  });

  it('não executada: o motivo do motor, sem barras nem justificativa', async () => {
    const { container } = render(
      <VerificationSection
        evaluation={notRun}
        limitations={[{ code: 'JUDGE_NOT_RUN', message: 'O juiz por modelo não é o veredito desta fase.' }]}
      />
    );

    expect(screen.getByText('Avaliação por modelo')).toBeInTheDocument();
    expect(screen.getByText('Não executada')).toBeInTheDocument();
    expect(screen.getByText('O juiz por modelo não é o veredito desta fase.')).toBeInTheDocument();
    expect(screen.queryByRole('meter')).not.toBeInTheDocument();
    expect(screen.queryByText('Ver a justificativa')).not.toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('sem avaliação no resultado, diz que nada foi registrado', () => {
    render(<VerificationSection evaluation={undefined} limitations={[]} />);

    expect(screen.getByText('Esta execução não registrou verificações.')).toBeInTheDocument();
  });

  it('desenha uma linha por juiz, cada uma com o próprio estado', async () => {
    const second: Verification = {
      id: 'second-judge',
      label: 'Segundo juiz',
      status: 'not-run',
      reason: 'Ainda não configurado.',
      tokens: 0,
      scores: [],
      rationale: '',
      model: '',
      modelVersion: '',
      criteriaVersion: ''
    };
    const first: Verification = {
      id: 'model-judge',
      label: 'Avaliação por modelo',
      status: 'passed',
      reason: null,
      tokens: 10,
      scores: [{ criterion: 'plan_quality', label: 'Qualidade do plano', score: 4, passing: true }],
      rationale: 'Bom.',
      model: 'm',
      modelVersion: 'm-1',
      criteriaVersion: '1'
    };
    override.list = [first, second];

    const { container } = render(<VerificationSection evaluation={judged('passed')} limitations={[]} />);

    const rows = screen.getAllByRole('listitem').filter((item) => item.hasAttribute('data-testid'));
    expect(rows).toHaveLength(2);
    expect(within(rows[0]!).getByText('Passou')).toBeInTheDocument();
    expect(within(rows[1]!).getByText('Segundo juiz')).toBeInTheDocument();
    expect(within(rows[1]!).getByText('Não executada')).toBeInTheDocument();
    expect(within(rows[1]!).getByText('Ainda não configurado.')).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });
});
