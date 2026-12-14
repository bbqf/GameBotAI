import React from 'react';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { GamesPage } from '../GamesPage';
import { listGames } from '../../services/games';
import { listAccountDeclarations } from '../../services/accountBackupsApi';
import { openAppPath } from '../../lib/reload';

jest.mock('../../services/games');
jest.mock('../../services/accountBackupsApi', () => ({ listAccountDeclarations: jest.fn() }));
jest.mock('../../lib/reload', () => ({ ...jest.requireActual('../../lib/reload'), openAppPath: jest.fn() }));

const mockGames = listGames as jest.MockedFunction<typeof listGames>;
const mockDeclarations = listAccountDeclarations as jest.MockedFunction<typeof listAccountDeclarations>;

beforeEach(() => {
  jest.resetAllMocks();
  mockGames.mockResolvedValue([
    { id: 'pns', name: 'PNS', packageName: 'com.global.ztmslg' },
    { id: 'nopkg', name: 'No package' },
    { id: 'other', name: 'Other', packageName: 'com.other' }
  ] as any);
  mockDeclarations.mockResolvedValue([{ packageName: 'com.global.ztmslg', paths: [], source: 'builtIn' }]);
});

const openMenu = async (name: string, item: string | RegExp) => {
  fireEvent.click(await screen.findByRole('button', { name: `More actions for ${name}` }));
  return screen.findByRole('menuitem', { name: item });
};

describe('GamesPage: the Backups action (feature 231, FR-013, FR-061)', () => {
  it('opens the Account backups page with the game', async () => {
    render(<GamesPage />);
    await waitFor(() => expect(mockDeclarations).toHaveBeenCalled());
    fireEvent.click(await openMenu('PNS', /^Backups$/));
    expect(openAppPath).toHaveBeenCalledWith('/account-backups?gameId=pns');
  });

  it('is not available with no package name', async () => {
    render(<GamesPage />);
    const item = await openMenu('No package', /Set the package name of the game first/);
    expect(item).toHaveTextContent('Set the package name of the game first.');
    expect(item).toHaveAttribute('aria-disabled', 'true');
  });

  it('is not available for a game that GameBot cannot back up', async () => {
    render(<GamesPage />);
    await waitFor(() => expect(mockDeclarations).toHaveBeenCalled());
    const item = await openMenu('Other', /GameBot does not know how to back up this game/);
    expect(item).toHaveAttribute('aria-disabled', 'true');
  });
});
