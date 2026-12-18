import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ProgressTrack, Timeline } from './Application';
import { Conversation } from './Conversation';
import { Button, Field, Pagination, SentimentBadge } from './ui';

describe('components', () => {
  it('marks the current stage for assistive technology', () => {
    render(<ProgressTrack status="UnderReview" />);
    expect(screen.getByText('Under review').closest('li')).toHaveAttribute('aria-current', 'step');
  });

  it('shows a side state as the stage it interrupts', () => {
    render(<ProgressTrack status="InfoRequired" />);
    expect(screen.getByText('Action needed')).toBeInTheDocument();
  });

  it('shows the newest timeline entry first', () => {
    render(<Timeline entries={[
      { from: null, to: 'Draft', changedBy: 'You', note: null, at: '2026-11-01T10:00:00Z' },
      { from: 'Draft', to: 'Submitted', changedBy: 'You', note: null, at: '2026-11-02T10:00:00Z' },
    ]} />);
    expect(screen.getAllByRole('listitem')[0]).toHaveTextContent('Submitted');
  });

  it('never renders message text as HTML', () => {
    const { container } = render(<Conversation own="Agent" messages={[
      { id: '1', author: 'Customer', authorName: 'A', body: '<img src=x onerror=alert(1)>', isInternal: false, sentAt: '2026-11-01T10:00:00Z' },
    ]} />);
    expect(container.querySelector('img')).toBeNull();
    expect(screen.getByText('<img src=x onerror=alert(1)>')).toBeInTheDocument();
  });

  it('links an error to its input', () => {
    render(<Field label="Amount" error="Too low">{(p) => <input {...p} />}</Field>);
    expect(screen.getByLabelText('Amount')).toHaveAccessibleDescription('Too low');
    expect(screen.getByLabelText('Amount')).toBeInvalid();
  });

  it('blocks clicks while busy', async () => {
    const click = vi.fn();
    render(<Button busy onClick={click}>Save</Button>);
    await userEvent.click(screen.getByRole('button'));
    expect(click).not.toHaveBeenCalled();
  });

  it('hides pagination for a single page and moves otherwise', async () => {
    const onPage = vi.fn();
    const { rerender, container } = render(<Pagination page={1} pageSize={20} total={20} onPage={onPage} />);
    expect(container).toBeEmptyDOMElement();
    rerender(<Pagination page={1} pageSize={20} total={21} onPage={onPage} />);
    await userEvent.click(screen.getByRole('button', { name: 'Next' }));
    expect(onPage).toHaveBeenCalledWith(2);
  });

  it('names the sentiment in text, not only in colour', () => {
    render(<SentimentBadge sentiment="VeryNegative" />);
    expect(screen.getByText('Very negative')).toBeInTheDocument();
  });
});
