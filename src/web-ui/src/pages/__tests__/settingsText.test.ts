import { LOG_STATUS_CHIP, capitalize, gamepackChip, gamepackState, logStatusChip, mainActionVersion, parseReleaseNotes, sessionStatusChip, updateStatusChip } from '../settingsText';

const v = (version: string, extra: Record<string, boolean> = {}) => ({ version, changelog: '', installed: false, updateAvailable: false, ...extra });

describe('settingsText', () => {
  it('maps each log status to a chip text', () => {
    expect(Object.entries(LOG_STATUS_CHIP).map(([k, c]) => [k, c.text])).toEqual([
      ['running', 'Running'], ['success', 'Done'], ['failure', 'Failed'], ['goalReached', 'Goal reached'], ['goal_reached', 'Goal reached'], ['skipped', 'Skipped'], ['not_executed', 'Not run'], ['no_break', 'No break'],
    ]);
    expect(LOG_STATUS_CHIP.failure.state).toBe('failed');
    expect(logStatusChip('other').text).toBe('Other');
  });

  it('capitalizes the first letter', () => {
    expect(capitalize('command')).toBe('Command');
    expect(capitalize('')).toBe('');
  });

  it('finds the gamepack state', () => {
    expect(gamepackState({ installedVersion: null, versions: [v('1.0.0')] })).toBe('notInstalled');
    expect(gamepackState({ installedVersion: '1.0.0', versions: [v('1.1.0', { updateAvailable: true }), v('1.0.0', { installed: true })] })).toBe('update');
    expect(gamepackState({ installedVersion: '1.0.0', versions: [v('1.0.0', { installed: true })] })).toBe('installed');
    expect(gamepackChip('update').text).toBe('Update');
    expect(gamepackChip('notInstalled').text).toBe('Not installed');
    expect(gamepackChip('installed').text).toBe('Installed');
  });

  it('finds the main action version', () => {
    expect(mainActionVersion({ installedVersion: null, versions: [v('2.0.0'), v('1.0.0')] })).toBe('2.0.0');
    expect(mainActionVersion({ installedVersion: '1.0.0', versions: [v('2.0.0', { updateAvailable: true }), v('1.0.0')] })).toBe('2.0.0');
    expect(mainActionVersion({ installedVersion: '1.0.0', versions: [v('1.0.0')] })).toBeNull();
  });

  it('finds the update chip', () => {
    expect(updateStatusChip('upToDate', false)?.text).toBe('Up to date');
    expect(updateStatusChip('updateAvailable', false)?.text).toBe('Update available');
    expect(updateStatusChip('checkFailed', false)?.text).toBe('Check failed');
    expect(updateStatusChip('upToDate', true)?.text).toBe('Installing…');
    expect(updateStatusChip(undefined, false)).toBeNull();
  });

  it('parses release notes', () => {
    expect(parseReleaseNotes('Intro\n- one\n* two\n\nEnd')).toEqual([
      { kind: 'paragraph', text: 'Intro' },
      { kind: 'list', items: ['one', 'two'] },
      { kind: 'paragraph', text: 'End' },
    ]);
  });

  it('gives the session chip of each session state (feature 212: row and run details use one chip)', () => {
    expect(sessionStatusChip('Running')).toEqual({ state: 'running', text: 'Running' });
    expect(sessionStatusChip('stopping')).toEqual({ state: 'paused', text: 'Stopping' });
    expect(sessionStatusChip('pending')).toEqual({ state: 'unknown', text: 'Pending' });
    expect(sessionStatusChip('Succeeded')).toEqual({ state: 'done', text: 'Done' });
    expect(sessionStatusChip('error')).toEqual({ state: 'failed', text: 'Failed' });
    expect(sessionStatusChip(undefined)).toEqual({ state: 'unknown', text: 'Unknown' });
  });
});
