import { act, renderHook } from '@testing-library/react';
import { saveQueueTemplate } from '../../../services/queueTemplates';
import { AUTO_SAVE_DELAY_MS, AutoSaveRow, useTemplateAutoSave } from '../useTemplateAutoSave';

jest.mock('../../../services/queueTemplates');

const saveMock = saveQueueTemplate as jest.MockedFunction<typeof saveQueueTemplate>;

const row = (rowId: string, over: Partial<AutoSaveRow> = {}): AutoSaveRow => ({
  rowId,
  sequenceId: `seq-${rowId}`,
  schedule: { templateEntryId: rowId, scheduleType: 'OncePerRun', timerTimeOfDay: '' },
  ...over,
});

const saved = (ids: string[]) => ({ id: 't1', name: 'Daily', entries: ids.map((entryId) => ({ entryId })) }) as any;

const flushPromises = async () => { await act(async () => { await Promise.resolve(); await Promise.resolve(); }); };

beforeEach(() => {
  jest.useFakeTimers();
  jest.resetAllMocks();
  saveMock.mockImplementation(async (input: any) => saved(input.entries.map((_: unknown, i: number) => input.entries[i].entryId ?? `new${i}`)));
});
afterEach(() => jest.useRealTimers());

const setup = (connectionState: 'online' | 'lost' = 'online') =>
  renderHook(({ state }) => useTemplateAutoSave({ templateName: 'Daily', connectionState: state }), { initialProps: { state: connectionState } });

describe('useTemplateAutoSave (feature 217)', () => {
  it('saves at once for an immediate change', async () => {
    const { result } = setup();

    act(() => result.current.schedule([row('a')], { immediate: true }));
    await flushPromises();

    expect(saveMock).toHaveBeenCalledTimes(1);
    expect(saveMock.mock.calls[0][0]).toEqual({
      name: 'Daily', entries: [{ entryId: 'a', sequenceId: 'seq-a', scheduleType: 'OncePerRun' }], overwrite: true,
    });
    expect(result.current.state.status).toBe('saved');
  });

  it('waits 800 ms after the last input and restarts the wait on each input', async () => {
    const { result } = setup();

    act(() => result.current.schedule([row('a')]));
    expect(result.current.state.status).toBe('waiting');
    act(() => { jest.advanceTimersByTime(AUTO_SAVE_DELAY_MS - 100); });
    act(() => result.current.schedule([row('a'), row('b')]));
    act(() => { jest.advanceTimersByTime(AUTO_SAVE_DELAY_MS - 100); });
    expect(saveMock).not.toHaveBeenCalled();
    act(() => { jest.advanceTimersByTime(100); });
    await flushPromises();

    expect(saveMock).toHaveBeenCalledTimes(1);
    expect(saveMock.mock.calls[0][0].entries).toHaveLength(2);
  });

  it('runs one save at a time and sends the latest rows after the save in flight', async () => {
    let release: (() => void) | undefined;
    saveMock.mockImplementationOnce(() => new Promise((resolve) => { release = () => resolve(saved(['a'])); }));
    const { result } = setup();

    act(() => result.current.schedule([row('a')], { immediate: true }));
    expect(result.current.state.status).toBe('saving');
    act(() => result.current.schedule([row('a'), row('b')], { immediate: true }));
    expect(saveMock).toHaveBeenCalledTimes(1);
    await act(async () => { release?.(); await Promise.resolve(); });
    await flushPromises();

    expect(saveMock).toHaveBeenCalledTimes(2);
    expect(saveMock.mock.calls[1][0].entries).toHaveLength(2);
    expect(result.current.state.status).toBe('saved');
  });

  it('goes to the error state with the message, keeps the rows, and sends them again on retry', async () => {
    saveMock.mockRejectedValueOnce(new Error('Template is locked.'));
    const { result } = setup();

    act(() => result.current.schedule([row('a')], { immediate: true }));
    await flushPromises();
    expect(result.current.state).toEqual({ status: 'error', error: 'Template is locked.' });

    act(() => result.current.retry());
    await flushPromises();

    expect(saveMock).toHaveBeenCalledTimes(2);
    expect(saveMock.mock.calls[1][0]).toEqual(saveMock.mock.calls[0][0]);
    expect(result.current.state.status).toBe('saved');
  });

  it('flush sends a waiting save at once', async () => {
    const { result } = setup();

    act(() => result.current.schedule([row('a')]));
    act(() => result.current.flush());
    await flushPromises();

    expect(saveMock).toHaveBeenCalledTimes(1);
  });

  it('sends the last saved version of a changed Timer row that is not valid, and reports the field error', async () => {
    const { result } = setup();
    const good = row('a');
    act(() => result.current.seed([good, row('b')]));
    const bad = row('a', { schedule: { templateEntryId: 'a', scheduleType: 'Timer', timerMode: 'timeOfDay', timerTimeOfDay: '' } });

    act(() => result.current.schedule([bad, row('b', { schedule: { templateEntryId: 'b', scheduleType: 'OncePerRun', timerTimeOfDay: '', enabled: false } })], { immediate: true }));
    await flushPromises();

    expect(saveMock.mock.calls[0][0].entries).toEqual([
      { entryId: 'a', sequenceId: 'seq-a', scheduleType: 'OncePerRun' },
      { entryId: 'b', sequenceId: 'seq-b', scheduleType: 'OncePerRun', enabled: false },
    ]);
    expect(result.current.state).toEqual({ status: 'error', error: 'A timer entry needs a time of day.' });
  });

  it('keeps a new row that is not valid out of the save', async () => {
    const { result } = setup();
    const fresh: AutoSaveRow = { rowId: 'new-0', sequenceId: 'seq-n', schedule: { scheduleType: 'Timer', timerMode: 'relative', timerRelativeOffset: '', timerTimeOfDay: '' } };

    act(() => result.current.schedule([row('a'), fresh], { immediate: true }));
    await flushPromises();

    expect(saveMock.mock.calls[0][0].entries).toEqual([{ entryId: 'a', sequenceId: 'seq-a', scheduleType: 'OncePerRun' }]);
    expect(result.current.state.status).toBe('error');
  });

  it('sends nothing while the connection is lost, and sends the latest rows when it is back', async () => {
    const { result, rerender } = setup('lost');

    act(() => result.current.schedule([row('a')], { immediate: true }));
    act(() => result.current.schedule([row('a'), row('b')], { immediate: true }));
    await flushPromises();
    expect(saveMock).not.toHaveBeenCalled();

    rerender({ state: 'online' });
    await flushPromises();

    expect(saveMock).toHaveBeenCalledTimes(1);
    expect(saveMock.mock.calls[0][0].entries).toHaveLength(2);
  });

  it('warns before the page closes while a save is not done', async () => {
    const { result } = setup();

    act(() => result.current.schedule([row('a')]));
    const waiting = new Event('beforeunload', { cancelable: true });
    window.dispatchEvent(waiting);
    expect(waiting.defaultPrevented).toBe(true);

    act(() => result.current.flush());
    await flushPromises();
    const done = new Event('beforeunload', { cancelable: true });
    window.dispatchEvent(done);
    expect(done.defaultPrevented).toBe(false);
  });

  it('sends a waiting save when the editor closes', async () => {
    const { result, unmount } = setup();

    act(() => result.current.schedule([row('a')]));
    unmount();
    await flushPromises();

    expect(saveMock).toHaveBeenCalledTimes(1);
  });
});
