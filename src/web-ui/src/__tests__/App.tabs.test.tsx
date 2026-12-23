import React, { useState } from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { App } from '../App';
import * as queuesApi from '../services/queues';

jest.mock('../services/queues');
jest.mock('../services/alertEventsApi', () => ({
  listAlertEvents: () => Promise.resolve({ items: [], total: 0, page: 1, pageSize: 25 })
}));

/** A page with one item: the button opens it. A new mount shows the list again. */
const ListPage: React.FC<{ name: string; initialEditId?: string; fromAddress?: string }> = ({ name, initialEditId, fromAddress }) => {
  const [open, setOpen] = useState<string | null>(initialEditId ?? fromAddress ?? null);
  return open
    ? <p>{name} item {open}</p>
    : <button type="button" onClick={() => setOpen('x')}>{name} list</button>;
};

const readParam = (key: string) => new URLSearchParams(window.location.search).get(key) ?? undefined;

jest.mock('../pages/CommandsPage', () => ({
  CommandsPage: (p: { initialEditId?: string }) => <ListPage name="Commands" initialEditId={p.initialEditId} />
}));
jest.mock('../pages/GamesPage', () => ({ GamesPage: () => <ListPage name="Games" /> }));
jest.mock('../pages/SequencesPage', () => ({ SequencesPage: () => <ListPage name="Sequences" /> }));
jest.mock('../pages/images/ImagesListPage', () => ({ ImagesListPage: () => <ListPage name="Images" /> }));
jest.mock('../pages/QueuesPage', () => ({ QueuesPage: () => <ListPage name="Queues" /> }));
jest.mock('../pages/AlertsPage', () => ({ ALERTS_AREA_PATH: '/alerts', AlertsPage: () => <p>Alerts page</p> }));
jest.mock('../pages/EmulatorsPage', () => ({ EMULATORS_AREA_PATH: '/emulators', EmulatorsPage: () => <p>Emulators page</p> }));
jest.mock('../pages/GameInstallPage', () => ({
  GAME_INSTALL_AREA_PATH: '/game-install',
  GameInstallPage: () => <ListPage name="Install" fromAddress={readParam('gameId')} />
}));
jest.mock('../pages/MonitoringPage', () => ({
  MONITORING_AREA_PATH: '/monitoring',
  MonitoringPage: () => <ListPage name="Monitor" fromAddress={readParam('session')} />
}));

const tab = (name: string) => fireEvent.click(screen.getByRole('tab', { name }));
const openItem = (name: string) => fireEvent.click(screen.getByRole('button', { name: `${name} list` }));
const isList = (name: string) => screen.getByRole('button', { name: `${name} list` });

describe('Desktop tabs open their main view (feature 239)', () => {
  const originalFetch = global.fetch;

  beforeEach(() => {
    (queuesApi.listQueues as jest.Mock).mockResolvedValue([]);
    global.fetch = jest.fn().mockResolvedValue({ ok: true, status: 200 }) as unknown as typeof fetch;
  });

  afterEach(() => {
    global.fetch = originalFetch;
    window.history.replaceState(null, '', '/');
    jest.restoreAllMocks();
  });

  it('shows the Monitor list after a visit to another tab, and on a second click of Monitor', () => {
    window.history.replaceState(null, '', '/?area=monitoring&session=s1');
    render(<App />);
    expect(screen.getByText('Monitor item s1')).toBeInTheDocument();

    tab('Queues');
    tab('Monitor');
    expect(isList('Monitor')).toBeInTheDocument();
    expect(window.location.search).not.toContain('session=');

    openItem('Monitor');
    tab('Monitor');
    expect(isList('Monitor')).toBeInTheDocument();
  });

  it('shows the Queues list after a visit to Alerts', () => {
    window.history.replaceState(null, '', '/?area=queues');
    render(<App />);
    openItem('Queues');

    tab('Alerts');
    tab('Queues');

    expect(isList('Queues')).toBeInTheDocument();
  });

  it('opens a linked command one time, and the Authoring tab opens the sequences', () => {
    window.history.replaceState(null, '', '/?tab=Commands&id=c1');
    render(<App />);
    expect(screen.getByText('Commands item c1')).toBeInTheDocument();

    tab('Queues');
    tab('Authoring');
    expect(isList('Sequences')).toBeInTheDocument();
    tab('Commands');
    expect(isList('Commands')).toBeInTheDocument();
  });

  it('removes the item of an old path, so that a reload shows the list', () => {
    window.history.replaceState(null, '', '/commands/c1/edit');
    const first = render(<App />);
    expect(screen.getByText('Commands item c1')).toBeInTheDocument();

    tab('Commands');
    expect(isList('Commands')).toBeInTheDocument();
    expect(window.location.pathname).toBe('/');

    first.unmount();
    render(<App />);
    expect(isList('Commands')).toBeInTheDocument();
  });

  it('leaves the Not Found page of the old Triggers address', () => {
    window.history.replaceState(null, '', '/triggers');
    render(<App />);
    expect(screen.getByRole('heading', { name: 'Not Found' })).toBeInTheDocument();

    tab('Queues');
    expect(isList('Queues')).toBeInTheDocument();
    expect(window.location.pathname).toBe('/');
  });

  it('opens Sequences from Games, and the image list from an open image', () => {
    window.history.replaceState(null, '', '/?tab=Games');
    render(<App />);
    openItem('Games');
    tab('Authoring');
    expect(isList('Sequences')).toBeInTheDocument();

    tab('Images');
    openItem('Images');
    tab('Images');
    expect(isList('Images')).toBeInTheDocument();
  });

  it('removes the game of the Game install page', () => {
    window.history.replaceState(null, '', '/?area=game-install&gameId=g1');
    render(<App />);
    expect(screen.getByText('Install item g1')).toBeInTheDocument();

    tab('Emulators');
    tab('Game install');

    expect(isList('Install')).toBeInTheDocument();
    expect(window.location.search).not.toContain('gameId');
  });

  it('keeps the order of the sub-tabs with Sequences as the default, and adds no history entry', () => {
    const push = jest.spyOn(window.history, 'pushState');
    render(<App />);
    const nav = screen.getByRole('navigation', { name: 'Authoring Navigation' });
    expect(Array.from(nav.querySelectorAll('[role="tab"]')).map((t) => t.textContent))
      .toEqual(['Sequences', 'Commands', 'Games', 'Images', 'Backup & Restore']);
    expect(isList('Sequences')).toBeInTheDocument();

    tab('Queues');
    tab('Monitor');
    tab('Settings');

    expect(screen.getByText('Emulators page')).toBeInTheDocument();
    expect(push).not.toHaveBeenCalled();
  });
});
