import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { App } from '../App';
import * as configService from '../services/config';

jest.mock('../pages/CommandsPage', () => ({ CommandsPage: () => <div role="heading" aria-level={2}>Commands</div> }));
jest.mock('../pages/GamesPage', () => ({ GamesPage: () => <div role="heading" aria-level={2}>Games</div> }));
jest.mock('../pages/SequencesPage', () => ({ SequencesPage: () => <div role="heading" aria-level={2}>Sequences</div> }));

const mockSnapshot: configService.ConfigurationSnapshot = {
  generatedAtUtc: '2026-01-01T00:00:00Z',
  serviceVersion: '1.0.0',
  dynamicPort: null,
  refreshCount: 1,
  envScanned: 10,
  envIncluded: 2,
  envExcluded: 8,
  parameters: {
    'GAMEBOT_TESSERACT_LANG': { name: 'GAMEBOT_TESSERACT_LANG', source: 'File', value: 'eng', isSecret: false },
    'GAMEBOT_AUTH_TOKEN': { name: 'GAMEBOT_AUTH_TOKEN', source: 'Environment', value: '***', isSecret: true },
    'GAMEBOT_USE_ADB': { name: 'GAMEBOT_USE_ADB', source: 'Default', value: 'true', isSecret: false },
    'GAMEBOT_API_KEY': { name: 'GAMEBOT_API_KEY', source: 'File', value: 'secret-value', isSecret: true },
    'GAMEBOT_PORT': { name: 'GAMEBOT_PORT', source: 'NetworkFile', value: '5081', isSecret: false },
  }
};

describe('Configuration area', () => {
  beforeEach(() => {
    // The app writes the area into the address. Start each test from the default area.
    window.history.replaceState(null, '', '/');
    jest.spyOn(configService, 'getConfigSnapshot').mockResolvedValue(mockSnapshot);
    jest.spyOn(configService, 'updateParameters').mockResolvedValue(mockSnapshot);
    jest.spyOn(configService, 'reorderParameters').mockResolvedValue(mockSnapshot);
    jest.spyOn(configService, 'getConfigFileParams').mockResolvedValue({ fileName: 'test.json', parameters: {} });
  });

  afterEach(() => {
    jest.restoreAllMocks();
  });

  const openConfigurationArea = async (): Promise<void> => {
    fireEvent.click(screen.getByRole('tab', { name: 'Settings' }));
    fireEvent.click(screen.getByRole('tab', { name: 'Configuration' }));
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Configuration' })).toBeInTheDocument());
    await waitFor(() => expect(configService.getConfigSnapshot).toHaveBeenCalled());
  };

  const openEditPanel = async (name: string): Promise<HTMLElement> => {
    render(<App />);
    await openConfigurationArea();
    await waitFor(() => expect(screen.getByText(name)).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: `Edit ${name}` }));
    return screen.getByRole('dialog', { name: `Edit ${name}` });
  };

  it('shows the Connection card with the address, token, and remember switch', async () => {
    render(<App />);
    await openConfigurationArea();
    expect(screen.getByRole('heading', { name: 'Connection' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Parameters' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Policy files' })).toBeInTheDocument();
    expect(screen.getByLabelText('Service address')).toBeInTheDocument();
    expect(screen.getByLabelText('Access token')).toBeInTheDocument();
    expect(screen.getByRole('switch', { name: 'Remember the token' })).toBeInTheDocument();
    expect(screen.getByText('On this device only.')).toBeInTheDocument();
    expect(document.querySelectorAll('.ui-page-header').length).toBe(1);
  });

  it('renders parameter list from config snapshot', async () => {
    render(<App />);
    await openConfigurationArea();
    await waitFor(() => expect(screen.getByText('GAMEBOT_TESSERACT_LANG')).toBeInTheDocument());
    expect(screen.getByText('GAMEBOT_USE_ADB')).toBeInTheDocument();
    expect(screen.getByText('GAMEBOT_AUTH_TOKEN')).toBeInTheDocument();
  });

  it('shows source chips', async () => {
    render(<App />);
    await openConfigurationArea();
    await waitFor(() => expect(screen.getByText('GAMEBOT_TESSERACT_LANG')).toBeInTheDocument());
    expect(screen.getAllByText('File').length).toBe(2);
    expect(screen.getByText('Environment')).toBeInTheDocument();
    expect(screen.getByText('Default')).toBeInTheDocument();
    expect(screen.getByText('Network file')).toBeInTheDocument();
  });

  it('shows filter input and filters parameters', async () => {
    render(<App />);
    await openConfigurationArea();
    await waitFor(() => expect(screen.getByLabelText('Filter parameters')).toBeInTheDocument());
    fireEvent.change(screen.getByLabelText('Filter parameters'), { target: { value: 'TESSERACT' } });
    expect(screen.getByText('GAMEBOT_TESSERACT_LANG')).toBeInTheDocument();
    expect(screen.queryByText('GAMEBOT_USE_ADB')).not.toBeInTheDocument();
  });

  it('shows empty state when filter matches nothing', async () => {
    render(<App />);
    await openConfigurationArea();
    await waitFor(() => expect(screen.getByLabelText('Filter parameters')).toBeInTheDocument());
    fireEvent.change(screen.getByLabelText('Filter parameters'), { target: { value: 'zzzznonexistent' } });
    expect(screen.getByText('No matching parameters')).toBeInTheDocument();
  });

  it('has no Apply All button and no inline value input', async () => {
    render(<App />);
    await openConfigurationArea();
    await waitFor(() => expect(screen.getByText('GAMEBOT_TESSERACT_LANG')).toBeInTheDocument());
    expect(screen.queryByText('Apply All')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Value for GAMEBOT_TESSERACT_LANG')).not.toBeInTheDocument();
  });

  it('shows Edit for a changeable row and Read-only for the others', async () => {
    render(<App />);
    await openConfigurationArea();
    await waitFor(() => expect(screen.getByText('GAMEBOT_TESSERACT_LANG')).toBeInTheDocument());
    expect(screen.getByRole('button', { name: 'Edit GAMEBOT_TESSERACT_LANG' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Edit GAMEBOT_USE_ADB' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Edit GAMEBOT_AUTH_TOKEN' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Edit GAMEBOT_PORT' })).not.toBeInTheDocument();
    expect(screen.getAllByRole('img', { name: 'Read-only' }).length).toBe(2);
  });

  it('opens the edit panel and sends one key on Apply', async () => {
    const panel = await openEditPanel('GAMEBOT_TESSERACT_LANG');
    const apply = within(panel).getByRole('button', { name: 'Apply' });
    expect(apply).toBeDisabled();
    fireEvent.change(within(panel).getByLabelText('Value'), { target: { value: 'deu' } });
    expect(apply).toBeEnabled();
    fireEvent.click(apply);
    await waitFor(() => expect(configService.updateParameters).toHaveBeenCalledTimes(1));
    expect(configService.updateParameters).toHaveBeenCalledWith({ GAMEBOT_TESSERACT_LANG: 'deu' });
    await waitFor(() => expect(screen.queryByRole('dialog', { name: /Edit GAMEBOT_TESSERACT_LANG/ })).not.toBeInTheDocument());
  });

  it('sends null when the default switch is on', async () => {
    const panel = await openEditPanel('GAMEBOT_TESSERACT_LANG');
    fireEvent.click(within(panel).getByRole('switch', { name: 'Use the default value' }));
    fireEvent.click(within(panel).getByRole('button', { name: 'Apply' }));
    await waitFor(() => expect(configService.updateParameters).toHaveBeenCalledWith({ GAMEBOT_TESSERACT_LANG: null }));
  });

  it('starts a secret with an empty password field and Apply off', async () => {
    const panel = await openEditPanel('GAMEBOT_API_KEY');
    expect(screen.queryByText('secret-value')).not.toBeInTheDocument();
    const field = within(panel).getByLabelText('Value') as HTMLInputElement;
    expect(field.type).toBe('password');
    expect(field.value).toBe('');
    expect(within(panel).getByRole('button', { name: 'Apply' })).toBeDisabled();
    fireEvent.change(field, { target: { value: 'new-secret' } });
    expect(within(panel).getByRole('button', { name: 'Apply' })).toBeEnabled();
  });

  it('keeps the panel open and shows the error when Apply fails', async () => {
    jest.spyOn(configService, 'updateParameters').mockRejectedValueOnce(new Error('The value is not valid'));
    const panel = await openEditPanel('GAMEBOT_TESSERACT_LANG');
    fireEvent.change(within(panel).getByLabelText('Value'), { target: { value: 'bad' } });
    fireEvent.click(within(panel).getByRole('button', { name: 'Apply' }));
    expect(await within(panel).findByText('Failed to apply changes')).toBeInTheDocument();
    expect(screen.getByRole('dialog', { name: 'Edit GAMEBOT_TESSERACT_LANG' })).toBeInTheDocument();
  });

  it('sends nothing on Cancel', async () => {
    const panel = await openEditPanel('GAMEBOT_TESSERACT_LANG');
    fireEvent.change(within(panel).getByLabelText('Value'), { target: { value: 'deu' } });
    fireEvent.click(within(panel).getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('dialog', { name: /Edit GAMEBOT_TESSERACT_LANG/ })).not.toBeInTheDocument();
    expect(configService.updateParameters).not.toHaveBeenCalled();
  });

  it('opens a policy file in place and loads it only then', async () => {
    jest.spyOn(configService, 'getConfigFileParams').mockResolvedValue({
      fileName: 'logging-policy.json',
      parameters: { 'LogLevel': { name: 'LogLevel', source: 'File', value: 'info', isSecret: false } }
    });
    render(<App />);
    await openConfigurationArea();
    expect(configService.getConfigFileParams).not.toHaveBeenCalled();
    const row = screen.getByRole('button', { name: /Logging policy/ });
    expect(row).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(row);
    expect(row).toHaveAttribute('aria-expanded', 'true');
    await waitFor(() => expect(screen.getByText('LogLevel')).toBeInTheDocument());
    expect(configService.getConfigFileParams).toHaveBeenCalledWith('logging-policy.json');
    expect(row).toHaveTextContent('1 parameter');
    fireEvent.click(row);
    expect(screen.queryByText('LogLevel')).not.toBeInTheDocument();
  });

  it('shows error state with retry button on fetch failure', async () => {
    jest.spyOn(configService, 'getConfigSnapshot').mockRejectedValueOnce(new Error('Network error'));
    render(<App />);
    await openConfigurationArea();
    await waitFor(() => expect(screen.getByText('Failed to load configuration')).toBeInTheDocument());
    const alerts = screen.getAllByRole('alert');
    expect(alerts.length).toBeGreaterThanOrEqual(1);
    expect(alerts[0]).toHaveTextContent('Failed to load configuration');
    expect(screen.getByRole('button', { name: 'Retry' })).toBeInTheDocument();
  });
});
