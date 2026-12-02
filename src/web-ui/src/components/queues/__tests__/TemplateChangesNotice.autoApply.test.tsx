import React from 'react';
import { act, render, screen } from '@testing-library/react';
import { APPLIED_TEXT_MS, TemplateChangesNotice } from '../TemplateChangesNotice';
import { getTemplateDiff } from '../../../services/queues';

jest.mock('../../../services/queues');
jest.mock('../ReviewTemplateChangesDialog', () => ({ ReviewTemplateChangesDialog: () => <div data-testid="review-dialog-stub" /> }));

const diffMock = getTemplateDiff as jest.MockedFunction<typeof getTemplateDiff>;

const difference = (n: number) => ({
  key: `added:e${n}`, type: 'added', entryId: `e${n}`, sequenceName: `Seq ${n}`, summary: `Add Seq ${n}`,
  selectedByDefault: true, affectsSchedule: false,
});

const autoApply = (over: Record<string, unknown> = {}) => ({
  pending: false, requestedAt: null, sequenceRunning: false, lastResult: null, ...over,
});

const diff = (count: number, auto?: Record<string, unknown>, over: Record<string, unknown> = {}) => ({
  queueId: 'q1', templateId: 't1', needsUpgrade: false, baseToken: 'tok',
  differences: Array.from({ length: count }, (_, i) => difference(i + 1)),
  ...(auto ? { autoApply: auto } : {}), ...over,
});

const renderNotice = async () => {
  const result = render(<TemplateChangesNotice queueId="q1" hasTemplate paused={false} />);
  await act(async () => { await Promise.resolve(); });
  return result;
};

beforeEach(() => {
  jest.useFakeTimers();
  jest.resetAllMocks();
});
afterEach(() => jest.useRealTimers());

describe('TemplateChangesNotice with the automatic apply (feature 217)', () => {
  it('says that the changes apply after the current sequence, with no Review button', async () => {
    diffMock.mockResolvedValue(diff(1, autoApply({ pending: true, sequenceRunning: true })) as any);
    await renderNotice();

    expect(screen.getByText('Changes apply after the current sequence.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Review changes' })).not.toBeInTheDocument();
  });

  it('says that the changes apply now when no sequence runs', async () => {
    diffMock.mockResolvedValue(diff(1, autoApply({ pending: true, sequenceRunning: false })) as any);
    await renderNotice();

    expect(screen.getByText('Changes apply now.')).toBeInTheDocument();
  });

  it('shows the applied text for 10 seconds, then nothing', async () => {
    const at = new Date(Date.now()).toISOString();
    diffMock.mockResolvedValue(diff(0, autoApply({ lastResult: { at, state: 'applied', appliedCount: 2, errors: [] } })) as any);
    const { container } = await renderNotice();

    expect(screen.getByText('2 changes applied to the running queue.')).toBeInTheDocument();
    await act(async () => { jest.advanceTimersByTime(APPLIED_TEXT_MS + 100); });

    expect(container).toBeEmptyDOMElement();
  });

  it('uses the singular for one applied change', async () => {
    diffMock.mockResolvedValue(diff(0, autoApply({ lastResult: { at: new Date().toISOString(), state: 'applied', appliedCount: 1, errors: [] } })) as any);
    await renderNotice();

    expect(screen.getByText('1 change applied to the running queue.')).toBeInTheDocument();
  });

  it('does not show an old applied result', async () => {
    const at = new Date(Date.now() - 60_000).toISOString();
    diffMock.mockResolvedValue(diff(0, autoApply({ lastResult: { at, state: 'applied', appliedCount: 2, errors: [] } })) as any);
    const { container } = await renderNotice();

    expect(container).toBeEmptyDOMElement();
  });

  it('replaces the applied text at once when a new difference waits', async () => {
    const at = new Date().toISOString();
    diffMock.mockResolvedValue(diff(1, autoApply({ pending: true, sequenceRunning: true, lastResult: { at, state: 'applied', appliedCount: 2, errors: [] } })) as any);
    await renderNotice();

    expect(screen.queryByText(/applied to the running queue/)).not.toBeInTheDocument();
    expect(screen.getByText('Changes apply after the current sequence.')).toBeInTheDocument();
  });

  it('keeps the upgrade text and the Review button for a template that needs an upgrade', async () => {
    diffMock.mockResolvedValue(diff(0, autoApply({ lastResult: { at: new Date().toISOString(), state: 'needs_upgrade', appliedCount: 0, errors: [] } }), { needsUpgrade: true }) as any);
    await renderNotice();

    expect(screen.getByText('The template needs an upgrade before its changes can apply.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Review changes' })).toBeInTheDocument();
  });

  it('shows the reason and the Review button when the automatic apply failed', async () => {
    diffMock.mockResolvedValue(diff(1, autoApply({ lastResult: { at: new Date().toISOString(), state: 'failed', appliedCount: 0, errors: ['The entry 4 uses a sequence that does not exist.'] } })) as any);
    await renderNotice();

    expect(screen.getByText('The changes could not be applied: The entry 4 uses a sequence that does not exist.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Review changes' })).toBeInTheDocument();
  });

  it('keeps the old text and the Review button when the service sends no autoApply object', async () => {
    diffMock.mockResolvedValue(diff(2) as any);
    await renderNotice();

    expect(screen.getByText('2 changes wait in the template.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Review changes' })).toBeInTheDocument();
  });
});
