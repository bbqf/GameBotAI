import React from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { RecommendedSettingsCard } from '../RecommendedSettingsCard';
import type { EmulatorTypeInfo, RecommendedSettings } from '../../../services/emulatorsApi';

const type: EmulatorTypeInfo = {
  typeId: 'ldplayer',
  name: 'LDPlayer',
  available: true,
  capabilities: ['frameRate', 'root'],
  limits: {
    allowedMemoryMb: [2048, 3072, 4096],
    allowedFrameRates: [20, 30, 40, 60],
    cpuCoresMin: 1,
    cpuCoresMax: 4,
    dpiMin: 120,
    dpiMax: 640,
    sizeMin: 320,
    sizeMax: 4096,
    nameMaxLength: 40,
    nameForbiddenCharacters: ',"\\/:*?<>|'
  }
};

const defaults = { width: 540, height: 960, dpi: 240, cpuCores: 4, memoryMb: 4096, frameRate: 30, lockWindow: true, autoRotate: true, root: false };

const renderCard = (settings = defaults, busy = false) => {
  const onSave = jest.fn();
  const recommended: RecommendedSettings = { typeId: 'ldplayer', settings, defaults, isDefault: settings === defaults };
  render(<RecommendedSettingsCard recommended={recommended} type={type} hostCpuCores={8} hostMemoryMb={16384} busy={busy} fieldErrors={{}} onSave={onSave} />);
  return { onSave };
};

describe('RecommendedSettingsCard', () => {
  it('shows the values as one line', () => {
    renderCard();
    expect(screen.getByText(/540 x 960, 240 DPI, 4 CPU, 4096 MB, 30 FPS, lock window, auto rotate/)).toBeInTheDocument();
  });

  it('leaves out the frame rate and the switches that are off, and shows root when it is on', () => {
    renderCard({ ...defaults, frameRate: 0, lockWindow: false, autoRotate: false, root: true });
    const line = screen.getByText(/540 x 960/).textContent ?? '';
    expect(line).not.toContain('FPS');
    expect(line).not.toContain('lock window');
    expect(line).not.toContain('auto rotate');
    expect(line).toContain(', root');
  });

  it('opens the form, saves all values, and closes with Cancel', () => {
    const { onSave } = renderCard();
    fireEvent.click(screen.getByRole('button', { name: 'Change the recommended settings' }));
    fireEvent.change(screen.getByLabelText('CPU cores'), { target: { value: '2' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save recommended settings' }));
    expect(onSave).toHaveBeenCalledWith({ ...defaults, cpuCores: 2 });

    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.getByRole('button', { name: 'Change the recommended settings' })).toBeInTheDocument();
  });

  it('fills the default values with Reset to defaults', () => {
    const { onSave } = renderCard({ ...defaults, memoryMb: 3072, cpuCores: 2 });
    fireEvent.click(screen.getByRole('button', { name: 'Change the recommended settings' }));
    expect((screen.getByLabelText('Memory (MB)') as HTMLSelectElement).value).toBe('3072');

    fireEvent.click(screen.getByRole('button', { name: 'Reset to defaults' }));
    expect((screen.getByLabelText('Memory (MB)') as HTMLSelectElement).value).toBe('4096');
    expect((screen.getByLabelText('CPU cores') as HTMLSelectElement).value).toBe('4');
    fireEvent.click(screen.getByRole('button', { name: 'Save recommended settings' }));
    expect(onSave).toHaveBeenCalledWith(defaults);
  });

  it('turns Reset to defaults off while busy', () => {
    renderCard(defaults, true);
    fireEvent.click(screen.getByRole('button', { name: 'Change the recommended settings' }));
    expect(screen.getByRole('button', { name: 'Reset to defaults' })).toBeDisabled();
  });
});
