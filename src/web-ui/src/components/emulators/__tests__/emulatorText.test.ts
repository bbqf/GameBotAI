import {
  changedSettings,
  differenceText,
  hasChanges,
  hostWarning,
  nameProblem,
  settingsSummary,
  stateChip,
  summaryText
} from '../emulatorText';
import type { EmulatorRow } from '../../../services/emulatorsApi';

const row = (over: Partial<EmulatorRow> = {}): EmulatorRow => ({
  key: 'ldplayer:1', typeId: 'ldplayer', typeName: 'LDPlayer', index: 1, name: 'Monday', state: 'stopped',
  settings: { width: 540, height: 960, dpi: 240, cpuCores: 4, memoryMb: 4096, frameRate: 30 }, effectiveFrameRate: 30,
  differences: [], queues: [], rootLocked: false, ...over
});

const limits = { nameMaxLength: 40, nameForbiddenCharacters: ',"\\/:*?<>|' };

describe('emulatorText (feature 234)', () => {
  it('gives the chip of each state', () => {
    expect(stateChip('running')).toEqual({ state: 'running', text: 'Running' });
    expect(stateChip('stopped').text).toBe('Stopped');
    expect(stateChip('failed').state).toBe('failed');
    expect(stateChip('creating').text).toBe('Creating');
  });

  it('summarizes the settings', () => {
    expect(settingsSummary(row())).toBe('540 x 960, 240 DPI, 4 CPU, 4096 MB, 30 FPS');
    expect(settingsSummary(row({ settings: {} , effectiveFrameRate: null }))).toBe('not known');
  });

  it('shows the differences', () => {
    expect(differenceText(row())).toBe('Recommended');
    expect(differenceText(row({ differences: [{ name: 'memory', actual: '3072', expected: '4096' }] }))).toBe('memory: 3072, use 4096');
  });

  it('gives the summary line', () => {
    expect(summaryText(0, 0)).toBe('');
    expect(summaryText(3, 0)).toBe('All emulators use the recommended settings.');
    expect(summaryText(2, 1)).toBe('2 of 3 emulators use the recommended settings.');
  });

  it('checks a name like the server', () => {
    expect(nameProblem('', [], limits)).toBe('Type a name.');
    expect(nameProblem('a'.repeat(41), [], limits)).toBe('Use 40 characters or fewer.');
    expect(nameProblem('a/b', [], limits)).toBe('Do not use these characters: /');
    expect(nameProblem('farm-1', ['Farm-1'], limits)).toBe('An emulator with this name exists.');
    expect(nameProblem(' Farm 3 ', ['Farm-1'], limits)).toBe('');
  });

  it('keeps only the changed settings', () => {
    const changed = changedSettings({ memoryMb: 2048, cpuCores: 4 }, { memoryMb: 4096, cpuCores: 4, dpi: null });
    expect(changed).toEqual({ memoryMb: 4096 });
    expect(hasChanges(changed)).toBe(true);
    expect(hasChanges({})).toBe(false);
  });

  it('warns when a value is more than the computer has', () => {
    expect(hostWarning({ cpuCores: 4 }, 2, 16000)).toBe('This computer has 2 CPU cores.');
    expect(hostWarning({ memoryMb: 8192 }, 8, 4096)).toBe('This computer has 4096 MB of memory.');
    expect(hostWarning({ cpuCores: 2, memoryMb: 2048 }, 8, 16000)).toBe('');
  });
});
