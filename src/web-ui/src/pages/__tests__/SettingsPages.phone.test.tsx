import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { UpdatePage } from '../UpdatePage';
import { GamepacksPage } from '../GamepacksPage';
import { ConfigurationPage } from '../Configuration';
import { checkForUpdate, getUpdateStatus } from '../../services/update';
import { getCatalogSettings, listCatalog } from '../../services/gamepackCatalog';
import * as configService from '../../services/config';

jest.mock('../../hooks/useLayoutMode', () => ({ useLayoutMode: () => 'phone' }));
jest.mock('../../services/update', () => ({
  ...jest.requireActual('../../services/update'),
  getUpdateStatus: jest.fn(),
  checkForUpdate: jest.fn(),
  installUpdate: jest.fn()
}));
jest.mock('../../services/gamepackCatalog', () => ({
  ...jest.requireActual('../../services/gamepackCatalog'),
  getCatalogSettings: jest.fn(),
  putCatalogSettings: jest.fn(),
  listCatalog: jest.fn(),
  installFromCatalog: jest.fn()
}));

describe('Settings pages on a phone (feature 212)', () => {
  beforeEach(() => {
    jest.resetAllMocks();
  });

  it('Update shows the footer bar with Check and Install, and no page header', async () => {
    (getUpdateStatus as jest.Mock).mockResolvedValue({ installedVersion: '1.7.0', canInstallHere: true });
    (checkForUpdate as jest.Mock).mockResolvedValue({
      status: 'updateAvailable',
      installedVersion: '1.7.0',
      latestVersion: '1.8.0',
      notes: 'News',
      checkedAtUtc: '2026-11-29T10:00:00Z'
    });
    const { container } = render(<UpdatePage />);
    await screen.findByText('1.7.0');

    expect(container.querySelector('.ui-page-header')).toBeNull();
    const footer = container.querySelector('.ui-footer-bar') as HTMLElement;
    expect(footer).not.toBeNull();
    expect(within(footer).getByRole('button', { name: 'Check' })).toBeInTheDocument();
    expect(within(footer).queryByRole('button', { name: /^Install / })).toBeNull();

    fireEvent.click(within(footer).getByRole('button', { name: 'Check' }));
    const install = await within(footer).findByRole('button', { name: 'Install 1.8.0' });
    const buttons = within(footer).getAllByRole('button');
    expect(buttons[buttons.length - 1]).toBe(install);
  });

  it('Gamepacks shows a phone list with a main action and a menu', async () => {
    (getCatalogSettings as jest.Mock).mockResolvedValue({ location: null, allowInsecure: false, tokenSet: false });
    (listCatalog as jest.Mock).mockResolvedValue({
      gamepacks: [
        { name: 'alpha', installedVersion: '1.0.0', versions: [{ version: '1.2.0', changelog: 'News', installed: false, updateAvailable: true }] },
        { name: 'beta', installedVersion: null, versions: [{ version: '0.1.0', changelog: 'New', installed: false, updateAvailable: false }] },
        { name: 'gamma', installedVersion: '2.0.0', versions: [{ version: '2.0.0', changelog: 'Latest', installed: true, updateAvailable: false }] }
      ]
    });
    render(<GamepacksPage />);

    const list = await screen.findByRole('list', { name: 'Available gamepacks' });
    expect(within(list).getByText('alpha')).toBeInTheDocument();
    // The detail line shows "installed → latest" only for an update; otherwise the one version that matters.
    expect(within(list).getByText('1.0.0 → 1.2.0')).toBeInTheDocument();
    expect(within(list).getByText('0.1.0')).toBeInTheDocument();
    expect(within(list).getByText('2.0.0')).toBeInTheDocument();
    expect(within(list).queryByText(/— →/)).toBeNull();
    expect(within(list).getByRole('button', { name: 'Update alpha 1.2.0' })).toBeInTheDocument();
    expect(within(list).getByRole('button', { name: 'More actions for alpha' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Refresh' })).toBeInTheDocument();
  });

  it('Configuration opens the edit panel as a page and marks the view as editing', async () => {
    jest.spyOn(configService, 'getConfigSnapshot').mockResolvedValue({
      generatedAtUtc: '2026-01-01T00:00:00Z',
      serviceVersion: '1.0.0',
      dynamicPort: null,
      refreshCount: 1,
      envScanned: 0,
      envIncluded: 0,
      envExcluded: 0,
      parameters: { GAMEBOT_A: { name: 'GAMEBOT_A', source: 'File', value: 'x', isSecret: false } }
    });
    const { container } = render(
      <ConfigurationPage token="" onTokenChange={jest.fn()} onRememberChange={jest.fn()} onBaseUrlChange={jest.fn()} />
    );

    fireEvent.click(await screen.findByRole('button', { name: 'Edit GAMEBOT_A' }));

    const panel = screen.getByRole('dialog', { name: 'Edit GAMEBOT_A' });
    expect(panel).toHaveClass('ui-side-panel--page');
    expect(within(panel).getByRole('button', { name: 'Back' })).toBeInTheDocument();
    expect(container.querySelector('.configuration-view--editing')).not.toBeNull();
    expect(container.querySelector('.ui-page-header')).toBeNull();

    fireEvent.click(within(panel).getByRole('button', { name: 'Cancel' }));
    await waitFor(() => expect(container.querySelector('.configuration-view--editing')).toBeNull());
    jest.restoreAllMocks();
  });
});
