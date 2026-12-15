import React from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { EmulatorSettingsForm, type EmulatorSettingsFormProps } from '../EmulatorSettingsForm';

const limits = {
  allowedMemoryMb: [1024, 2048, 4096],
  allowedFrameRates: [20, 30, 40, 60],
  cpuCoresMin: 1,
  cpuCoresMax: 4,
  dpiMin: 120,
  dpiMax: 640,
  sizeMin: 320,
  sizeMax: 4096,
  nameMaxLength: 40,
  nameForbiddenCharacters: ',"\\/:*?<>|'
};

const current = { width: 540, height: 960, dpi: 240, cpuCores: 4, memoryMb: 4096, frameRate: 30, lockWindow: true, autoRotate: true, root: false };

const renderForm = (props: Partial<EmulatorSettingsFormProps> = {}) => {
  const onSubmit = jest.fn();
  const onCancel = jest.fn();
  render(
    <EmulatorSettingsForm
      current={current}
      limits={limits}
      capabilities={['frameRate', 'root']}
      hostCpuCores={8}
      hostMemoryMb={16384}
      running={false}
      rootLocked={false}
      busy={false}
      fieldErrors={{}}
      onSubmit={onSubmit}
      onCancel={onCancel}
      {...props}
    />
  );
  return { onSubmit, onCancel };
};

const input = (name: string) => screen.getByLabelText(name) as HTMLInputElement;
const save = () => screen.getByRole('button', { name: 'Save' });

describe('EmulatorSettingsForm', () => {
  it('sends only the changed values of the size, CPU, memory and frame rate', () => {
    const { onSubmit } = renderForm();
    expect(save()).toBeDisabled();

    fireEvent.change(input('Width'), { target: { value: '720' } });
    fireEvent.change(input('Height'), { target: { value: '1280' } });
    fireEvent.change(input('DPI'), { target: { value: '320' } });
    fireEvent.change(input('CPU cores'), { target: { value: '2' } });
    fireEvent.change(input('Memory (MB)'), { target: { value: '2048' } });
    fireEvent.change(input('Frame rate (FPS)'), { target: { value: '60' } });
    fireEvent.click(save());

    expect(onSubmit).toHaveBeenCalledWith({ width: 720, height: 1280, dpi: 320, cpuCores: 2, memoryMb: 2048, frameRate: 60 });
  });

  it('sends all values for the recommended settings', () => {
    const { onSubmit } = renderForm({ sendAll: true, submitLabel: 'Save recommended' });
    fireEvent.click(screen.getByRole('switch', { name: 'Auto rotate' }));
    fireEvent.click(screen.getByRole('button', { name: 'Save recommended' }));
    expect(onSubmit).toHaveBeenCalledWith({ ...current, autoRotate: false });
  });

  it('changes the toggles and does not send an empty number', () => {
    const { onSubmit } = renderForm();
    fireEvent.change(input('Width'), { target: { value: '' } });
    expect(save()).toBeDisabled();
    fireEvent.click(screen.getByRole('switch', { name: 'Lock window' }));
    fireEvent.click(screen.getByRole('switch', { name: 'Root' }));
    fireEvent.click(save());
    expect(onSubmit).toHaveBeenCalledWith({ lockWindow: false, root: true });
  });

  it('shows "Not known" and keeps a value that is not in the list', () => {
    renderForm({
      current: { width: null, height: null, dpi: null, cpuCores: null, memoryMb: 3000, frameRate: 0, lockWindow: null, autoRotate: null, root: null },
      effectiveFrameRate: 25
    });
    expect(input('Width').value).toBe('');
    expect(screen.getByRole('option', { name: 'Not known' })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: '3000' })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: '25' })).toBeInTheDocument();
  });

  it('shows "Not known" for memory and frame rate with no value', () => {
    renderForm({ current: { ...current, memoryMb: null, frameRate: null }, effectiveFrameRate: null });
    expect(screen.getAllByRole('option', { name: 'Not known' })).toHaveLength(2);
  });

  it('shows the field errors, the host warning and the restart hint', () => {
    renderForm({ fieldErrors: { width: 'Use 320 to 4096.', memoryMb: 'Use an allowed value.' }, hostCpuCores: 2, running: true });
    expect(screen.getByText('Use 320 to 4096.')).toBeInTheDocument();
    expect(screen.getByText('Use an allowed value.')).toBeInTheDocument();
    expect(screen.getByText('This computer has 2 CPU cores.')).toBeInTheDocument();
    expect(screen.queryByText(/GameBot stops it/)).not.toBeInTheDocument();
    fireEvent.change(input('DPI'), { target: { value: '320' } });
    expect(screen.getByText(/GameBot stops it, saves the settings, and starts it again/)).toBeInTheDocument();
  });

  it('locks root with the reason', () => {
    renderForm({ rootLocked: true });
    expect(screen.getByRole('switch', { name: 'Root' })).toBeDisabled();
    expect(screen.getByText(/Root is on because of an account backup/)).toBeInTheDocument();
  });

  it('hides the frame rate and root for a type with no such capability', () => {
    renderForm({ capabilities: [] });
    expect(screen.queryByLabelText('Frame rate (FPS)')).not.toBeInTheDocument();
    expect(screen.queryByRole('switch', { name: 'Root' })).not.toBeInTheDocument();
  });

  it('calls cancel', () => {
    const { onCancel } = renderForm();
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(onCancel).toHaveBeenCalled();
  });

  it('turns the buttons off while busy', () => {
    renderForm({ busy: true });
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeDisabled();
    expect(save()).toBeDisabled();
  });
});
