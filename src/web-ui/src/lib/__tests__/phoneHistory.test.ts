import {
  buildAddress, clearItemParams, initFirstEntry, isFirstEntry, parseAddress, pushScreen, replaceScreen
} from '../phoneHistory';

describe('phoneHistory', () => {
  beforeEach(() => {
    window.history.replaceState(null, '', '/?area=queues');
  });

  it('reads the More area from the address (feature 205)', () => {
    expect(parseAddress({ search: '?area=more' })).toEqual({ area: 'more', queueId: null });
  });

  it('builds addresses', () => {
    expect(buildAddress({ area: 'queues', queueId: null })).toBe('?area=queues');
    expect(buildAddress({ area: 'queues', queueId: 'q1' })).toBe('?area=queues&queue=q1');
  });

  it('parses addresses and falls back for unknown values', () => {
    expect(parseAddress({ search: '?area=queues&queue=q1' })).toEqual({ area: 'queues', queueId: 'q1' });
    expect(parseAddress({ search: '?area=nope&queue=q1' })).toEqual({ area: 'queues', queueId: null });
    expect(parseAddress({ search: '' })).toEqual({ area: 'queues', queueId: null });
    expect(parseAddress({ search: '?area=update&queue=q1' })).toEqual({ area: 'update', queueId: null });
  });

  it('increases idx on push and adds no entry for the same position', () => {
    initFirstEntry();
    const length = window.history.length;
    expect(pushScreen({ area: 'queues', queueId: null })).toBe(false);
    expect(window.history.length).toBe(length);
    expect(pushScreen({ area: 'queues', queueId: 'q1' })).toBe(true);
    expect(window.history.state.idx).toBe(1);
    expect(window.location.search).toBe('?area=queues&queue=q1');
    pushScreen({ area: 'notifications', queueId: null });
    expect(window.history.state.idx).toBe(2);
  });

  it('keeps idx on replace', () => {
    initFirstEntry();
    pushScreen({ area: 'notifications', queueId: null });
    replaceScreen({ area: 'queues', queueId: null });
    expect(window.history.state.idx).toBe(1);
    expect(window.location.search).toBe('?area=queues');
  });

  it('reads the session only for the Monitor area (feature 239)', () => {
    expect(parseAddress({ search: '?area=monitoring&session=s1' })).toEqual({ area: 'monitoring', queueId: null, sessionId: 's1' });
    expect(parseAddress({ search: '?area=monitoring' })).not.toHaveProperty('sessionId');
    expect(parseAddress({ search: '?area=alerts&session=s1' })).not.toHaveProperty('sessionId');
    expect(buildAddress({ area: 'monitoring', queueId: null, sessionId: 's1' })).toBe('?area=monitoring&session=s1');
  });

  it('adds an entry with no session from the Monitor detail to the Monitor list (feature 239)', () => {
    window.history.replaceState(null, '', '/?area=monitoring&session=s1');
    initFirstEntry();

    expect(pushScreen({ area: 'monitoring', queueId: null })).toBe(true);

    expect(window.location.search).toBe('?area=monitoring');
  });

  it('removes all item parameters on a push (feature 239)', () => {
    window.history.replaceState(null, '', '/?area=queues&queue=q1&entry=e1&session=s1&fromQueue=q2&gameId=g1&instanceIndex=3&create=c&id=i');

    pushScreen({ area: 'alerts', queueId: null });

    expect(window.location.search).toBe('?area=alerts');
  });

  it('removes all item parameters from the current entry and keeps its state (feature 239)', () => {
    window.history.replaceState({ idx: 3 }, '', '/?area=game-install&tab=Games&gameId=g1&instanceIndex=2');

    clearItemParams();

    expect(window.location.search).toBe('?area=game-install&tab=Games');
    expect(window.history.state).toEqual({ idx: 3 });
  });

  it.each(['emulators', 'game-install', 'account-backups'])('knows the area %s (feature 239)', (area) => {
    expect(parseAddress({ search: `?area=${area}` })).toEqual({ area, queueId: null });
  });

  it('knows the first entry, also after a simulated reload', () => {
    initFirstEntry();
    expect(isFirstEntry()).toBe(true);
    pushScreen({ area: 'update', queueId: null });
    expect(isFirstEntry()).toBe(false);
    // A reload keeps history.state, so a second init must not reset idx.
    initFirstEntry();
    expect(window.history.state.idx).toBe(1);
    expect(isFirstEntry()).toBe(false);
  });
});
