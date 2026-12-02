import React from 'react';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { AlertsPage } from '../AlertsPage';
import { clearAlertEvents, listAlertEvents, type AlertEvent, type AlertEventPage } from '../../services/alertEventsApi';
import { mockViewport, type ViewportMock } from '../../testUtils/viewport';

jest.mock('../../services/alertEventsApi');

const mockList = listAlertEvents as jest.MockedFunction<typeof listAlertEvents>;
const mockClear = clearAlertEvents as jest.MockedFunction<typeof clearAlertEvents>;

const event = (over: Partial<AlertEvent> = {}): AlertEvent => ({
  id: 'e1',
  occurredAtUtc: '2026-12-02T13:45:10Z',
  timeText: '2026-12-02 14:45:10',
  kind: 'run',
  status: 'failure',
  statusText: 'Failure',
  queueId: 'q1',
  queueLabel: 'Farm A',
  sequenceId: 's1',
  sequenceLabel: 'Daily quest',
  text: 'Level 40 reached',
  ...over
});

const page = (items: AlertEvent[], total = items.length, pageNumber = 1): AlertEventPage => ({
  items,
  total,
  page: pageNumber,
  pageSize: 25
});

const flush = async () => {
  await act(async () => {
    await Promise.resolve();
    await Promise.resolve();
  });
};

describe('AlertsPage on the desktop', () => {
  let viewport: ViewportMock;

  beforeEach(() => {
    jest.resetAllMocks();
    viewport = mockViewport(1280, 800);
  });

  afterEach(() => viewport.restore());

  it('shows the table with the columns Time, Status, Queue, Sequence, and Text', async () => {
    mockList.mockResolvedValue(page([event()]));

    render(<AlertsPage />);

    const table = await screen.findByRole('table', { name: 'Alert events' });
    const headers = within(table).getAllByRole('columnheader').map((h) => h.textContent);
    expect(headers).toEqual(['Time', 'Status', 'Queue', 'Sequence', 'Text']);
    expect(screen.getByRole('heading', { level: 2, name: 'Alerts' })).toBeInTheDocument();
    expect(within(table).getByText('2026-12-02 14:45:10')).toBeInTheDocument();
    expect(within(table).getByText('Farm A')).toBeInTheDocument();
    expect(within(table).getByText('Daily quest')).toBeInTheDocument();
    expect(within(table).getByText('Level 40 reached')).toBeInTheDocument();
  });

  it.each([
    ['success', 'Success', 'done'],
    ['recovered', 'Recovered', 'done'],
    ['liveAgain', 'Live again', 'done'],
    ['failure', 'Failure', 'failed'],
    ['notLive', 'Not live', 'failed'],
    ['recoveryFailed', 'Recovery failed', 'failed'],
    ['cancelled', 'Cancelled', 'paused'],
    ['goalReached', 'Goal reached', 'goal'],
    ['message', 'Message', 'unknown']
  ] as const)('shows the status %s as the chip "%s" with the state %s', async (status, text, state) => {
    mockList.mockResolvedValue(page([event({ status, statusText: text })]));

    render(<AlertsPage />);

    const chip = await screen.findByRole('status', { name: `Status: ${text}` });
    expect(chip).toHaveClass(`ui-chip--${state}`);
  });

  it('shows a dash for an empty sequence or text and the full text in the tooltip', async () => {
    const long = 'A long text '.repeat(20);
    mockList.mockResolvedValue(page([
      event({ id: 'a', sequenceLabel: '', text: undefined, status: 'notLive', statusText: 'Not live' }),
      event({ id: 'b', text: long })
    ]));

    render(<AlertsPage />);

    const table = await screen.findByRole('table', { name: 'Alert events' });
    const rows = within(table).getAllByRole('row').slice(1);
    const cells = within(rows[0]).getAllByRole('cell');
    expect(cells[3]).toHaveTextContent('—');
    expect(cells[4]).toHaveTextContent('—');
    const longCell = within(rows[1]).getAllByRole('cell')[4];
    expect(longCell).toHaveAttribute('title', long);
  });

  it('shows "Loading…" on the first load only', async () => {
    let resolve: (value: AlertEventPage) => void = () => undefined;
    mockList.mockReturnValueOnce(new Promise<AlertEventPage>((r) => { resolve = r; }));
    mockList.mockResolvedValue(page([event()]));

    render(<AlertsPage />);

    expect(screen.getByText('Loading…')).toBeInTheDocument();
    await act(async () => { resolve(page([event()])); });
    expect(screen.queryByText('Loading…')).not.toBeInTheDocument();
  });

  it('shows "No items." for an empty list', async () => {
    mockList.mockResolvedValue(page([]));

    render(<AlertsPage />);

    expect(await screen.findByText('No items.')).toBeInTheDocument();
  });

  it('shows the load error with Try again, and the retry loads the rows', async () => {
    mockList.mockRejectedValueOnce(new Error('offline'));
    mockList.mockResolvedValue(page([event()]));

    render(<AlertsPage />);

    expect(await screen.findByText('The alert events could not be loaded.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByText('Farm A')).toBeInTheDocument();
  });

  describe('Clear list (feature 216)', () => {
    const clearButton = () => screen.getByRole('button', { name: 'Clear list' });

    it('is off when there are no events and no filter', async () => {
      mockList.mockResolvedValue(page([]));

      render(<AlertsPage />);

      await screen.findByText('No items.');
      expect(clearButton()).toBeDisabled();
    });

    it('asks with the count of all events, then removes them and shows the result', async () => {
      mockList.mockResolvedValueOnce(page([event()], 1));
      mockList.mockResolvedValueOnce(page([event()], 42));
      mockList.mockResolvedValue(page([]));
      mockClear.mockResolvedValue({ removed: 42 });

      render(<AlertsPage />);
      await screen.findByText('Farm A');
      fireEvent.click(clearButton());

      const dialog = await screen.findByRole('dialog', { name: 'Clear 42 alert events?' });
      expect(within(dialog).getByText(/You cannot undo this\./)).toBeInTheDocument();
      expect(mockList).toHaveBeenLastCalledWith({ page: 1, pageSize: 1 });
      fireEvent.click(within(dialog).getByRole('button', { name: 'Clear' }));

      expect(await screen.findByText('42 alert events were removed.')).toBeInTheDocument();
      expect(mockClear).toHaveBeenCalledTimes(1);
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      expect(await screen.findByText('No items.')).toBeInTheDocument();
    });

    it('Cancel closes the dialog and removes nothing', async () => {
      mockList.mockResolvedValue(page([event()], 1));

      render(<AlertsPage />);
      await screen.findByText('Farm A');
      fireEvent.click(clearButton());
      const dialog = await screen.findByRole('dialog', { name: 'Clear 1 alert event?' });
      fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }));

      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
      expect(mockClear).not.toHaveBeenCalled();
    });

    it('shows the error when the clear fails', async () => {
      mockList.mockResolvedValue(page([event()], 1));
      mockClear.mockRejectedValue(new Error('disk'));

      render(<AlertsPage />);
      await screen.findByText('Farm A');
      fireEvent.click(clearButton());
      fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Clear' }));

      expect(await screen.findByText('The alert events could not be removed.')).toBeInTheDocument();
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });

    it('shows a message and no dialog when no event exists at the click', async () => {
      mockList.mockResolvedValueOnce(page([event()], 1));
      mockList.mockResolvedValue(page([]));

      render(<AlertsPage />);
      await screen.findByText('Farm A');
      fireEvent.click(clearButton());

      expect(await screen.findByText('There are no alert events to remove.')).toBeInTheDocument();
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });
  });

  it('shows the load error, not a crash, when the response has no item list', async () => {
    mockList.mockResolvedValue({} as AlertEventPage);

    render(<AlertsPage />);

    expect(await screen.findByText('The alert events could not be loaded.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 2, name: 'Alerts' })).toBeInTheDocument();
  });

  it('keeps the rows and shows the error in the message area when a poll fails', async () => {
    jest.useFakeTimers();
    try {
      mockList.mockResolvedValueOnce(page([event()]));
      mockList.mockRejectedValue(new Error('offline'));
      render(<AlertsPage />);
      await flush();
      expect(screen.getByText('Farm A')).toBeInTheDocument();

      await act(async () => { jest.advanceTimersByTime(5000); });
      await flush();

      expect(screen.getByText('Farm A')).toBeInTheDocument();
      const alert = screen.getByRole('alert');
      expect(alert).toHaveTextContent('The alert events could not be loaded.');
      expect(alert.parentElement).toHaveClass('ui-message-area');
    } finally {
      jest.useRealTimers();
    }
  });

  it('polls every 5 seconds and keeps the page number', async () => {
    jest.useFakeTimers();
    try {
      mockList.mockResolvedValue(page([event()], 60, 1));
      render(<AlertsPage />);
      await flush();
      fireEvent.click(screen.getByRole('button', { name: 'Next' }));
      await flush();
      expect(mockList).toHaveBeenLastCalledWith(expect.objectContaining({ page: 2 }));
      const callsBefore = mockList.mock.calls.length;

      await act(async () => { jest.advanceTimersByTime(5000); });
      await flush();

      expect(mockList.mock.calls.length).toBe(callsBefore + 1);
      expect(mockList).toHaveBeenLastCalledWith(expect.objectContaining({ page: 2 }));
    } finally {
      jest.useRealTimers();
    }
  });

  it('shows "Page N of M" and disables the buttons at the ends', async () => {
    mockList.mockResolvedValue(page([event()], 60, 1));

    render(<AlertsPage />);

    expect(await screen.findByText('Page 1 of 3')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Previous' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Next' })).toBeEnabled();
  });

  it('goes to the last page when the total falls below the current page', async () => {
    mockList.mockImplementation(async (query) => {
      if (query?.page === 2) return page([], 10, 2);
      return mockList.mock.calls.length === 1 ? page([event()], 60, 1) : page([event()], 10, 1);
    });
    render(<AlertsPage />);
    await screen.findByText('Page 1 of 3');
    fireEvent.click(screen.getByRole('button', { name: 'Next' }));

    await screen.findByText('Page 1 of 1');
    expect(mockList).toHaveBeenLastCalledWith(expect.objectContaining({ page: 1 }));
  });
});

describe('AlertsPage filter and sort on the desktop', () => {
  let viewport: ViewportMock;

  beforeEach(() => {
    jest.resetAllMocks();
    viewport = mockViewport(1280, 800);
    mockList.mockResolvedValue(page([event()]));
  });

  afterEach(() => {
    jest.useRealTimers();
    viewport.restore();
  });

  it('shows the five filter fields with placeholders and aria-labels and no labels above them', async () => {
    render(<AlertsPage />);
    await screen.findByText('Farm A');

    for (const name of ['Filter by time', 'Filter by status', 'Filter by queue', 'Filter by sequence', 'Filter by text']) {
      expect(screen.getByRole('textbox', { name })).toHaveAttribute('placeholder', name);
    }
    expect(document.querySelectorAll('.ui-filter-bar label')).toHaveLength(0);
  });

  it('sends a filter after 300 ms and goes back to page 1', async () => {
    jest.useFakeTimers();
    mockList.mockResolvedValue(page([event()], 60, 1));
    render(<AlertsPage />);
    await flush();
    fireEvent.click(screen.getByRole('button', { name: 'Next' }));
    await flush();

    fireEvent.change(screen.getByRole('textbox', { name: 'Filter by queue' }), { target: { value: 'rm b' } });
    await act(async () => { jest.advanceTimersByTime(299); });
    expect(mockList).not.toHaveBeenCalledWith(expect.objectContaining({ filterQueue: 'rm b' }));
    await act(async () => { jest.advanceTimersByTime(1); });
    await flush();

    expect(mockList).toHaveBeenLastCalledWith(expect.objectContaining({ filterQueue: 'rm b', page: 1 }));
  });

  it('sorts with a click on a header: asc first, then desc, and Time starts with desc', async () => {
    render(<AlertsPage />);
    await screen.findByText('Farm A');

    fireEvent.click(screen.getByRole('button', { name: 'Status' }));
    await waitFor(() => expect(mockList).toHaveBeenLastCalledWith(expect.objectContaining({ sortBy: 'status', sortDirection: 'asc' })));
    fireEvent.click(screen.getByRole('button', { name: 'Status' }));
    await waitFor(() => expect(mockList).toHaveBeenLastCalledWith(expect.objectContaining({ sortBy: 'status', sortDirection: 'desc' })));
    fireEvent.click(screen.getByRole('button', { name: 'Queue' }));
    fireEvent.click(screen.getByRole('button', { name: 'Time' }));
    await waitFor(() => expect(mockList).toHaveBeenLastCalledWith(expect.objectContaining({ sortBy: 'time', sortDirection: 'desc' })));
  });

  it('keeps the filter bar when the result is empty', async () => {
    mockList.mockResolvedValue(page([]));
    render(<AlertsPage />);

    expect(await screen.findByText('No items.')).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Filter by text' })).toBeInTheDocument();
  });
});

describe('AlertsPage on a phone', () => {
  let viewport: ViewportMock;

  beforeEach(() => {
    jest.resetAllMocks();
    viewport = mockViewport(360, 640);
  });

  afterEach(() => viewport.restore());

  it('shows two-line rows and opens the full text in a dialog on a tap', async () => {
    mockList.mockResolvedValue(page([event({ text: 'The full text of the message' })]));

    render(<AlertsPage />);

    expect(await screen.findByText('Farm A · Daily quest')).toBeInTheDocument();
    expect(screen.queryByRole('table')).toBeNull();
    expect(screen.getByRole('status', { name: 'Status: Failure' })).toBeInTheDocument();
    expect(screen.getByText('2026-12-02 14:45:10')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /Farm A/ }));

    const dialog = screen.getByRole('dialog', { name: 'Failure · 2026-12-02 14:45:10' });
    expect(within(dialog).getByText('Farm A')).toBeInTheDocument();
    expect(within(dialog).getByText('Daily quest')).toBeInTheDocument();
    expect(within(dialog).getByText('The full text of the message')).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Close' }));
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('shows one Filter field that sends q, and no sort button', async () => {
    jest.useFakeTimers();
    try {
      mockList.mockResolvedValue(page([event()]));
      render(<AlertsPage />);
      await flush();

      fireEvent.change(screen.getByRole('searchbox', { name: 'Filter' }), { target: { value: 'quest' } });
      await act(async () => { jest.advanceTimersByTime(300); });
      await flush();

      expect(mockList).toHaveBeenLastCalledWith(expect.objectContaining({ q: 'quest' }));
      expect(screen.queryByRole('textbox', { name: 'Filter by queue' })).toBeNull();
      expect(screen.queryByRole('columnheader')).toBeNull();
    } finally {
      jest.useRealTimers();
    }
  });

  it('shows only the one label when the other is empty, or a dash when both are empty', async () => {
    mockList.mockResolvedValue(page([
      event({ id: 'a', sequenceLabel: '' }),
      event({ id: 'b', queueLabel: '', sequenceLabel: '' })
    ]));

    render(<AlertsPage />);

    expect(await screen.findByText('Farm A')).toBeInTheDocument();
    expect(screen.getByText('—')).toBeInTheDocument();
  });
});
