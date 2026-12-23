import React, { useState } from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { App } from '../App';
import { useUnsavedChangesPrompt } from '../hooks/useUnsavedChangesPrompt';

jest.mock('../services/alertEventsApi', () => ({
  listAlertEvents: () => Promise.resolve({ items: [], total: 0, page: 1, pageSize: 25 })
}));

/** An editor with the same unsaved-changes hook as the command, sequence, game, and queue settings editors. */
const Editor: React.FC = () => {
  const [value, setValue] = useState('');
  useUnsavedChangesPrompt(value !== '');
  return <input aria-label="Name" value={value} onChange={(e) => setValue(e.target.value)} />;
};

jest.mock('../pages/SequencesPage', () => ({ SequencesPage: () => <Editor /> }));
jest.mock('../pages/CommandsPage', () => ({ CommandsPage: () => <p>Commands page</p> }));
jest.mock('../pages/AlertsPage', () => ({ ALERTS_AREA_PATH: '/alerts', AlertsPage: () => <p>Alerts page</p> }));
jest.mock('../pages/EmulatorsPage', () => ({ EMULATORS_AREA_PATH: '/emulators', EmulatorsPage: () => <p>Emulators page</p> }));
jest.mock('../pages/Configuration', () => ({
  CONFIGURATION_AREA_PATH: '/configuration',
  ConfigurationPage: () => <Editor />
}));

const tab = (name: string) => fireEvent.click(screen.getByRole('tab', { name }));
const type = (value: string) => fireEvent.change(screen.getByLabelText('Name'), { target: { value } });

describe('Desktop leave guard (feature 239)', () => {
  let confirm: jest.SpyInstance;

  beforeEach(() => {
    window.history.replaceState(null, '', '/?tab=Sequences');
    confirm = jest.spyOn(window, 'confirm').mockReturnValue(false);
  });

  afterEach(() => {
    window.history.replaceState(null, '', '/');
    jest.restoreAllMocks();
  });

  it.each([['Queues', 'main tab'], ['Commands', 'sub-tab'], ['Settings', 'Settings tab']])(
    'asks one time on a click on %s (%s), and Cancel keeps the page and the address',
    (name) => {
      render(<App />);
      type('draft');
      const address = window.location.search;

      tab(name);

      expect(confirm).toHaveBeenCalledTimes(1);
      expect(screen.getByLabelText('Name')).toHaveValue('draft');
      expect(screen.getByRole('tab', { name: 'Sequences' })).toHaveAttribute('aria-selected', 'true');
      expect(window.location.search).toBe(address);
    }
  );

  it('opens the main view of the selected tab after OK', () => {
    confirm.mockReturnValue(true);
    render(<App />);
    type('draft');

    tab('Alerts');

    expect(confirm).toHaveBeenCalledTimes(1);
    expect(screen.getByText('Alerts page')).toBeInTheDocument();
  });

  it('asks on a Settings entry', () => {
    render(<App />);
    tab('Settings');
    tab('Configuration');
    type('draft');

    tab('Emulators');

    expect(confirm).toHaveBeenCalledTimes(1);
    expect(screen.getByLabelText('Name')).toHaveValue('draft');
  });

  it('asks nothing with no change', () => {
    render(<App />);

    tab('Alerts');

    expect(confirm).not.toHaveBeenCalled();
    expect(screen.getByText('Alerts page')).toBeInTheDocument();
  });
});
