import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';

import { EventTimeline } from '../../../components/activity/event-timeline';
import { buildEventTimeline } from '../../../domain/event-timeline';
import type { TimelineEvent } from '../../../domain/run-timeline';

const at = (seconds: number, ms = 0) => new Date(Date.UTC(2026, 11, 18, 14, 0, seconds, ms)).toISOString();

function ev(seq: number, type: string, when?: string, data: Record<string, unknown> = {}): TimelineEvent {
  return { seq, type, data, ...(when ? { at: when } : {}) };
}

const timed: TimelineEvent[] = [
  ev(0, 'workflow.started', at(0)),
  ev(1, 'context.retrieved', at(1), { filePath: 'a.md' }),
  ev(2, 'context.retrieved', at(2, 500), { filePath: 'b.md' }),
  ev(3, 'agent.completed', at(74, 500), { agentId: 'architecture' })
];

function renderTimeline(events: TimelineEvent[]) {
  return render(<EventTimeline timeline={buildEventTimeline(events)} timeZone="UTC" />);
}

describe('EventTimeline', () => {
  it('mostra a hora em <time>, a duração entre eventos e o grupo de trechos', () => {
    renderTimeline(timed);

    const list = screen.getByRole('list', { name: 'O que aconteceu' });
    const [started, group, completed] = within(list)
      .getAllByRole('listitem')
      .filter((item) => item.parentElement === list);
    expect(started).toHaveTextContent('14:00:00');
    expect(started).toHaveTextContent('Execução iniciada');
    expect(started).not.toHaveTextContent('+');
    expect(group).toHaveTextContent('2 trechos recuperados');
    expect(group).toHaveTextContent('+1,0 s');
    expect(completed).toHaveTextContent('+1 min 12 s');

    const time = within(started!).getByText('14:00:00');
    expect(time.tagName).toBe('TIME');
    expect(time).toHaveAttribute('datetime', at(0));
    expect(time).toHaveAttribute('title', expect.stringContaining('18/12/2026'));
    expect(screen.queryByText('Este histórico não registrou a hora dos eventos.')).not.toBeInTheDocument();
  });

  it('guarda os trechos no grupo e os revela ao expandir', async () => {
    renderTimeline(timed);

    const details = screen.getByText('2 trechos recuperados').closest('details')!;
    expect(details).not.toHaveAttribute('open');
    await userEvent.click(screen.getByText('2 trechos recuperados'));
    expect(details).toHaveAttribute('open');
    const nested = within(details).getByRole('list', { name: '2 trechos recuperados' });
    expect(
      within(nested)
        .getAllByRole('listitem')
        .map((item) => item.textContent)
    ).toEqual([
      expect.stringContaining('Trecho recuperado de a.md'),
      expect.stringContaining('Trecho recuperado de b.md')
    ]);
    expect(nested).toHaveTextContent('+1,5 s');
  });

  it('sem hora no histórico, mostra a ordem e uma única nota, sem hora nem duração', () => {
    const { container } = renderTimeline(timed.map(({ at: _at, ...event }) => event));

    expect(screen.getAllByText('Este histórico não registrou a hora dos eventos.')).toHaveLength(1);
    expect(container.querySelector('time')).toBeNull();
    expect(container).not.toHaveTextContent('+');
    expect(screen.getByText('Execução iniciada')).toBeInTheDocument();
  });

  it('com hora só em parte dos eventos, mostra a ordem sem hora e sem a nota', () => {
    const [first, ...rest] = timed;
    const { container } = renderTimeline([first!, ...rest.map(({ at: _at, ...event }) => event)]);

    expect(container.querySelector('time')).toBeNull();
    expect(screen.queryByText('Este histórico não registrou a hora dos eventos.')).not.toBeInTheDocument();
  });

  it('passa no axe, com e sem hora', async () => {
    const withTime = renderTimeline(timed);
    await expectNoA11yViolations(withTime.container);
    withTime.unmount();
    const without = renderTimeline(timed.map(({ at: _at, ...event }) => event));
    await expectNoA11yViolations(without.container);
  });
});
