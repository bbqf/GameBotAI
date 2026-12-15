import React from 'react';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { GameInstallPage, targetsOf } from '../GameInstallPage';
import { listGames } from '../../services/games';
import {
  InstallApiError,
  getInstallRun,
  getInstallScreenUrl,
  acceptInstallRisk,
  answerGamepackOffer,
  cancelInstallRun,
  createInstallSource,
  deleteInstallSource,
  getInstallStatus,
  listInstallSources,
  listPackageFiles,
  listInstallEmulators,
  listInstalls,
  startInstall,
  type InstallJob,
  type InstallRunView
} from '../../services/gameInstallApi';

jest.mock('../../services/games', () => ({ listGames: jest.fn() }));
jest.mock('../../services/gameInstallApi', () => {
  const actual = jest.requireActual('../../services/gameInstallApi');
  return {
    ...actual,
    listInstallEmulators: jest.fn(),
    startInstall: jest.fn(),
    getInstallRun: jest.fn(),
    cancelInstallRun: jest.fn(),
    getInstallStatus: jest.fn(),
    getInstallScreenUrl: jest.fn(),
    listInstalls: jest.fn(),
    acceptInstallRisk: jest.fn(),
    answerGamepackOffer: jest.fn(),
    listPackageFiles: jest.fn(),
    listInstallSources: jest.fn(),
    createInstallSource: jest.fn(),
    updateInstallSource: jest.fn(),
    deleteInstallSource: jest.fn()
  };
});

const mockGames = listGames as jest.MockedFunction<typeof listGames>;
const mockEmulators = listInstallEmulators as jest.MockedFunction<typeof listInstallEmulators>;
const mockStart = startInstall as jest.MockedFunction<typeof startInstall>;
const mockRun = getInstallRun as jest.MockedFunction<typeof getInstallRun>;
const mockStatus = getInstallStatus as jest.MockedFunction<typeof getInstallStatus>;
const mockHistory = listInstalls as jest.MockedFunction<typeof listInstalls>;
const mockScreen = getInstallScreenUrl as jest.MockedFunction<typeof getInstallScreenUrl>;
const mockAccept = acceptInstallRisk as jest.MockedFunction<typeof acceptInstallRisk>;
const mockAnswer = answerGamepackOffer as jest.MockedFunction<typeof answerGamepackOffer>;
const mockCancelRun = cancelInstallRun as jest.MockedFunction<typeof cancelInstallRun>;
const mockFiles = listPackageFiles as jest.MockedFunction<typeof listPackageFiles>;
const mockSources = listInstallSources as jest.MockedFunction<typeof listInstallSources>;
const mockCreateSource = createInstallSource as jest.MockedFunction<typeof createInstallSource>;
const mockDeleteSource = deleteInstallSource as jest.MockedFunction<typeof deleteInstallSource>;

const job = (over: Partial<InstallJob>): InstallJob => ({
  id: 'j1', runId: 'r1', order: 1, gameId: 'g1', gameName: 'Puzzles', packageName: 'com.global.ztmslg',
  instanceIndex: 0, instanceName: 'Monday', deviceSerial: 'emulator-5554', sourceType: 'googlePlay', fileNames: [],
  timeoutMinutes: 30, state: 'queued', fixSteps: [], actions: [], createdAtUtc: '2026-12-14T10:00:00Z', ...over
});

const view = (jobs: InstallJob[], state: InstallRunView['run']['state'] = 'running'): InstallRunView => ({
  run: {
    id: 'r1', gameId: 'g1', sourceType: 'googlePlay', jobIds: jobs.map((j) => j.id), state,
    summary: {
      installed: jobs.filter((j) => j.state === 'installed').length, upToDate: 0,
      failed: jobs.filter((j) => j.state === 'failed').length, cancelled: 0, total: jobs.length
    },
    createdAtUtc: '2026-12-14T10:00:00Z'
  },
  jobs
});

beforeEach(() => {
  jest.resetAllMocks();
  window.history.replaceState(null, '', '/game-install');
  mockGames.mockResolvedValue([{ id: 'g1', name: 'Puzzles', packageName: 'com.global.ztmslg' }]);
  mockHistory.mockResolvedValue([]);
  mockStatus.mockResolvedValue({ gameId: 'g1', deviceSerial: 'emulator-5554', deviceState: 'device', installed: false, installSource: 'unknown', hasPlayStore: true, hasGoogleAccount: true, hasTrustedCertificate: false });
});

describe('GameInstallPage', () => {
  it('selects the only game and the only emulator, shows the status, and starts the install', async () => {
    mockEmulators.mockResolvedValue({ ldPlayerFound: true, items: [{ index: 0, name: 'Monday', state: 'running', deviceSerial: 'emulator-5554' }] });
    mockStart.mockResolvedValue(view([job({ state: 'checking' })]));
    mockRun.mockResolvedValue(view([job({ state: 'checking' })]));

    render(<GameInstallPage />);

    expect(await screen.findByText('The game is not installed.')).toBeInTheDocument();
    expect(screen.getByText('A Google account is signed in.')).toBeInTheDocument();
    expect(screen.getByLabelText('Monday (running)')).toBeChecked();

    fireEvent.click(screen.getByRole('button', { name: 'Install the game' }));

    await waitFor(() => expect(mockStart).toHaveBeenCalledWith({ gameId: 'g1', sourceType: 'googlePlay', timeoutMinutes: 30, instanceIndexes: [0] }));
    expect(await screen.findAllByText('Checking the emulator…')).not.toHaveLength(0);
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument();
  });

  it('shows the summary and Try again for the failed emulators only', async () => {
    mockEmulators.mockResolvedValue({
      ldPlayerFound: true,
      items: [
        { index: 0, name: 'Monday', state: 'running', deviceSerial: 'emulator-5554' },
        { index: 1, name: 'Exo', state: 'stopped', deviceSerial: 'emulator-5556' }
      ]
    });
    mockStart
      .mockResolvedValueOnce(view([
        job({ state: 'installed', installedVersionName: '7.0.159' }),
        job({ id: 'j2', order: 2, instanceIndex: 1, instanceName: 'Exo', deviceSerial: 'emulator-5556', state: 'failed', userMessage: 'No Google account.', fixSteps: ['Sign in.'] })
      ], 'completed'))
      .mockResolvedValueOnce(view([job({ id: 'j3', state: 'queued', instanceIndex: 1, deviceSerial: 'emulator-5556' })]));

    render(<GameInstallPage />);
    await screen.findByLabelText('Exo (stopped)');
    fireEvent.click(screen.getByLabelText('Monday (running)'));
    fireEvent.click(screen.getByLabelText('Exo (stopped)'));
    fireEvent.click(screen.getByRole('button', { name: 'Install the game' }));

    expect(await screen.findByText('Installed on 1 of 2 emulators. 1 failed.')).toBeInTheDocument();
    const exo = screen.getByRole('article', { name: 'Install on Exo' });
    expect(within(exo).getByText('No Google account.')).toBeInTheDocument();
    expect(within(exo).getByText('Sign in.')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    await waitFor(() => expect(mockStart).toHaveBeenLastCalledWith({ gameId: 'g1', sourceType: 'googlePlay', timeoutMinutes: 30, instanceIndexes: [1] }));
  });

  it('polls the run until it ends', async () => {
    jest.useFakeTimers();
    try {
      mockEmulators.mockResolvedValue({ ldPlayerFound: true, items: [{ index: 0, name: 'Monday', state: 'running', deviceSerial: 'emulator-5554' }] });
      mockStart.mockResolvedValue(view([job({ state: 'startingEmulator' })]));
      // The poll hook calls at once when the run starts, then every 2 s.
      mockRun
        .mockResolvedValueOnce(view([job({ state: 'startingEmulator' })]))
        .mockResolvedValue(view([job({ state: 'installed' })], 'completed'));

      render(<GameInstallPage />);
      await screen.findByText('The game is not installed.');
      fireEvent.click(screen.getByRole('button', { name: 'Install the game' }));
      expect(await screen.findAllByText('Starting the emulator…')).not.toHaveLength(0);

      await act(async () => { jest.advanceTimersByTime(2100); });

      expect(await screen.findByText('Installed on 1 of 1 emulator.')).toBeInTheDocument();
      expect(mockRun).toHaveBeenCalledWith('r1');
    } finally {
      jest.useRealTimers();
    }
  });

  it('tells the user when LDPlayer has no emulator, and when LDPlayer is not found', async () => {
    mockEmulators.mockResolvedValueOnce({ ldPlayerFound: true, items: [] });
    mockEmulators.mockResolvedValueOnce({ ldPlayerFound: false, items: [] });

    render(<GameInstallPage />);
    expect(await screen.findByText('LDPlayer has no emulator.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Install the game' })).toBeDisabled();

    fireEvent.click(screen.getByRole('button', { name: 'Refresh' }));
    expect(await screen.findByText('GameBot did not find LDPlayer or a running emulator.')).toBeInTheDocument();
  });

  it('selects the game of the gameId address parameter', async () => {
    window.history.replaceState(null, '', '/game-install?gameId=g2');
    mockGames.mockResolvedValue([{ id: 'g1', name: 'Puzzles', packageName: 'a.b' }, { id: 'g2', name: 'Farm', packageName: 'c.d' }]);
    mockEmulators.mockResolvedValue({ ldPlayerFound: true, items: [] });

    render(<GameInstallPage />);

    await waitFor(() => expect(screen.getByLabelText('Game')).toHaveValue('g2'));
  });

  it('selects the emulator of the instanceIndex address parameter (feature 234)', async () => {
    window.history.replaceState(null, '', '/game-install?instanceIndex=1');
    mockEmulators.mockResolvedValue({
      ldPlayerFound: true,
      items: [
        { index: 0, name: 'Monday', state: 'running', deviceSerial: 'emulator-5554' },
        { index: 1, name: 'Exo', state: 'running', deviceSerial: 'emulator-5556' }
      ]
    });

    render(<GameInstallPage />);

    expect(await screen.findByLabelText('Exo (running)')).toBeChecked();
    expect(screen.getByLabelText('Monday (running)')).not.toBeChecked();
  });

  it('shows the problem text and the fix steps when the start fails', async () => {
    mockEmulators.mockResolvedValue({ ldPlayerFound: true, items: [{ index: 0, name: 'Monday', state: 'running', deviceSerial: 'emulator-5554' }] });
    mockStart.mockRejectedValue(new InstallApiError(409, 'game_package_missing', 'GameBot does not know the Android name of this game.', ['Set it on the Games page.']));

    render(<GameInstallPage />);
    await screen.findByText('The game is not installed.');
    fireEvent.click(screen.getByRole('button', { name: 'Install the game' }));

    expect(await screen.findByText('GameBot does not know the Android name of this game.')).toBeInTheDocument();
    expect(screen.getByText('Set it on the Games page.')).toBeInTheDocument();
  });

  it('shows a notice when the host cannot install', async () => {
    mockEmulators.mockRejectedValue(new InstallApiError(501, 'not_supported', 'Not supported.'));

    render(<GameInstallPage />);

    expect(await screen.findByText(/GameBot cannot install games on this computer/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Install the game' })).not.toBeInTheDocument();
  });
});

describe('GameInstallPage, US1 Google Play', () => {
  const one = { ldPlayerFound: true, items: [{ index: 0, name: 'Monday', state: 'running' as const, deviceSerial: 'emulator-5554' }] };

  beforeEach(() => {
    (URL as any).revokeObjectURL = jest.fn();
  });

  it('shows the sign-in step with the live screen and the time that is left', async () => {
    mockEmulators.mockResolvedValue(one);
    const deadline = new Date(Date.now() + 14 * 60 * 1000 + 30 * 1000).toISOString();
    const waiting = view([job({ state: 'waitingForSignIn', signInDeadlineUtc: deadline })]);
    mockStart.mockResolvedValue(waiting);
    mockRun.mockResolvedValue(waiting);
    mockScreen.mockResolvedValue('blob:screen-1');

    render(<GameInstallPage />);
    await screen.findByText('The game is not installed.');
    fireEvent.click(screen.getByRole('button', { name: 'Install the game' }));

    expect(await screen.findByText('Sign in with your Google account in the emulator window.')).toBeInTheDocument();
    expect(await screen.findByRole('img', { name: 'Screen of Monday' })).toHaveAttribute('src', 'blob:screen-1');
    expect(screen.getByRole('timer')).toHaveTextContent(/Time left: 14:(29|30)/);
    expect(mockScreen).toHaveBeenCalledWith('j1');
  });

  it('shows the error with Try again, Install without Google, and a closed Details part', async () => {
    mockEmulators.mockResolvedValue(one);
    const failed = view([job({
      state: 'failed', errorCode: 'play_store_missing', userMessage: 'This emulator has no Google Play Store.',
      fixSteps: ['Use Install without Google.'], actions: ['installWithoutGoogle', 'tryAgain'], details: 'pm path gave nothing'
    })], 'completed');
    mockStart.mockResolvedValue(failed);

    render(<GameInstallPage />);
    await screen.findByText('The game is not installed.');
    fireEvent.click(screen.getByRole('button', { name: 'Install the game' }));

    const result = await screen.findByRole('article', { name: 'Install on Monday' });
    expect(within(result).getByText('This emulator has no Google Play Store.')).toBeInTheDocument();
    expect(within(result).getByRole('button', { name: 'Try again' })).toBeEnabled();
    const details = within(result).getByText('Details').closest('details')!;
    expect(details).not.toHaveAttribute('open');
    expect(within(details).getByText('play_store_missing')).toBeInTheDocument();

    mockStart.mockResolvedValue(view([job({ state: 'checking', sourceType: 'apkPure' })]));
    mockRun.mockResolvedValue(view([job({ state: 'checking', sourceType: 'apkPure' })]));
    fireEvent.click(within(result).getByRole('button', { name: 'Install without Google' }));
    await waitFor(() => expect(mockStart).toHaveBeenLastCalledWith({ gameId: 'g1', sourceType: 'apkPure', instanceIndexes: [0] }));
  });

  it('shows the installed result with the version', async () => {
    mockEmulators.mockResolvedValue(one);
    mockStart.mockResolvedValue(view([job({ state: 'installed', installedVersionName: '7.0.159' })], 'completed'));

    render(<GameInstallPage />);
    await screen.findByText('The game is not installed.');
    fireEvent.click(screen.getByRole('button', { name: 'Install the game' }));

    expect(await screen.findByText(/The game is installed \(version 7\.0\.159\)\. It updates itself from Google Play\./)).toBeInTheDocument();
  });

  it('refuses a time limit out of range and sends a good value as timeoutMinutes', async () => {
    mockEmulators.mockResolvedValue(one);
    mockStart.mockResolvedValue(view([job({ state: 'checking' })]));
    mockRun.mockResolvedValue(view([job({ state: 'checking' })]));

    render(<GameInstallPage />);
    await screen.findByText('The game is not installed.');
    const field = screen.getByLabelText('Time limit (minutes)');

    fireEvent.change(field, { target: { value: '181' } });
    expect(screen.getByText('Enter a whole number from 1 to 180.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Install the game' })).toBeDisabled();

    fireEvent.change(field, { target: { value: '45' } });
    fireEvent.click(screen.getByRole('button', { name: 'Install the game' }));
    await waitFor(() => expect(mockStart).toHaveBeenCalledWith(expect.objectContaining({ timeoutMinutes: 45 })));
  });
});

describe('GameInstallPage, US2 Install without Google', () => {
  const one = { ldPlayerFound: true, items: [{ index: 0, name: 'Monday', state: 'running' as const, deviceSerial: 'emulator-5554' }] };
  const SHA = 'AA:'.repeat(31) + 'AA';
  const OTHER = 'BB:'.repeat(31) + 'BB';
  const deadline = () => new Date(Date.now() + 29 * 60 * 1000).toISOString();

  const startWithoutGoogle = async () => {
    render(<GameInstallPage />);
    await screen.findByText('The game is not installed.');
    fireEvent.click(screen.getByText('Other ways to install'));
    fireEvent.click(screen.getByRole('button', { name: 'Install without Google' }));
    await waitFor(() => expect(mockStart).toHaveBeenCalledWith({ gameId: 'g1', sourceType: 'apkPure', instanceIndexes: [0] }));
  };

  const running = (over: Partial<InstallJob>) => {
    const v = view([job({ sourceType: 'apkPure', ...over })]);
    mockStart.mockResolvedValue(v);
    mockRun.mockResolvedValue(v);
  };

  it('tells that the game then does not update itself', async () => {
    mockEmulators.mockResolvedValue(one);
    render(<GameInstallPage />);
    await screen.findByText('The game is not installed.');

    expect(screen.getByText('The game then does not update itself from Google Play.')).toBeInTheDocument();
  });

  it('shows the gamepack offer with its two buttons and sends the answer', async () => {
    mockEmulators.mockResolvedValue(one);
    running({ state: 'awaitingGamepackDecision', offeredGamepack: { name: 'puzzles-survival', version: '1.2' }, decisionDeadlineUtc: deadline() });
    mockAnswer.mockResolvedValue(job({ state: 'downloading' }));

    await startWithoutGoogle();

    expect(await screen.findByText('GameBot can check the game file with the game data from the catalog.')).toBeInTheDocument();
    expect(screen.getByText('Gamepack: puzzles-survival 1.2')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Continue without it' })).toBeEnabled();
    fireEvent.click(screen.getByRole('button', { name: 'Get the gamepack first' }));
    await waitFor(() => expect(mockAnswer).toHaveBeenCalledWith('j1', true));
  });

  it.each([
    ['noTrustedFingerprint', 'GameBot has no trusted certificate of the original game. It cannot check the file.', []],
    ['differentFingerprint', 'The certificate of the file is not the certificate of the original game.', [OTHER]]
  ])('shows the risk warning for %s and turns on Install anyway only after the check box', async (result, cause, trusted) => {
    mockEmulators.mockResolvedValue(one);
    running({
      state: 'awaitingRiskDecision', decisionDeadlineUtc: deadline(),
      certificateCheck: { result: result as 'noTrustedFingerprint', fileSha256: SHA, trusted: (trusted as string[]).map((sha256) => ({ packageName: 'com.global.ztmslg', sha256, gamepackName: 'pns' })), ignored: [], sourceLabel: 'APKPure' }
    });
    mockAccept.mockResolvedValue(job({ state: 'installing' }));

    await startWithoutGoogle();

    const warning = await screen.findByRole('alertdialog', { name: 'Warning about the game file' });
    expect(within(warning).getByText(cause)).toBeInTheDocument();
    expect(within(warning).getByText(/It can be a changed game with malware/)).toBeInTheDocument();
    expect(within(warning).getByText(SHA)).toBeInTheDocument();
    expect(within(warning).getByRole('timer')).toHaveTextContent(/Time left to decide: (28|29):/);
    const install = within(warning).getByRole('button', { name: 'Install anyway' });
    expect(install).toBeDisabled();

    fireEvent.click(within(warning).getByLabelText('I understand the risk'));
    expect(install).toBeEnabled();
    fireEvent.click(install);
    await waitFor(() => expect(mockAccept).toHaveBeenCalledWith('j1'));
  });

  it('cancels the run from the warning', async () => {
    mockEmulators.mockResolvedValue(one);
    running({ state: 'awaitingRiskDecision', certificateCheck: { result: 'noTrustedFingerprint', fileSha256: SHA, trusted: [], ignored: [], sourceLabel: 'APKPure' } });
    mockCancelRun.mockResolvedValue(undefined);

    await startWithoutGoogle();
    const warning = await screen.findByRole('alertdialog', { name: 'Warning about the game file' });
    fireEvent.click(within(warning).getByRole('button', { name: 'Cancel' }));

    await waitFor(() => expect(mockCancelRun).toHaveBeenCalledWith('r1'));
  });

  it('shows the override result with the date, the user, and the two fingerprints', async () => {
    mockEmulators.mockResolvedValue(one);
    running({
      state: 'installed', installedVersionName: '7.0.315',
      riskAcceptance: { acceptedBy: 'anna', acceptedAtUtc: '2026-12-14T10:05:00Z', checkResult: 'differentFingerprint', fileSha256: SHA, trustedSha256: [OTHER] }
    });

    await startWithoutGoogle();

    expect(await screen.findByText('Installed with your risk acceptance.')).toBeInTheDocument();
    expect(within(screen.getByLabelText('Risk acceptance')).getByText('anna')).toBeInTheDocument();
    expect(within(screen.getByLabelText('Risk acceptance')).getByText(SHA)).toBeInTheDocument();
    expect(within(screen.getByLabelText('Risk acceptance')).getByText(OTHER)).toBeInTheDocument();
    expect(screen.getByText('This game does not update itself. Click Update when the game asks for a new version.')).toBeInTheDocument();
  });

  it('shows the gamepack name when the certificate agrees, and the text for ignored gamepacks', async () => {
    mockEmulators.mockResolvedValue(one);
    running({
      state: 'installed',
      certificateCheck: {
        result: 'agrees', fileSha256: SHA, sourceLabel: 'APKPure',
        trusted: [{ packageName: 'com.global.ztmslg', sha256: SHA, gamepackName: 'puzzles-survival' }],
        ignored: [{ packageName: 'com.global.ztmslg', sha256: OTHER, gamepackName: 'my-pack' }]
      }
    });

    await startWithoutGoogle();

    expect(await screen.findByText('The file is the original game. Its certificate agrees with the certificate in the gamepack puzzles-survival.')).toBeInTheDocument();
    expect(screen.getByText(/did not use the certificates of these gamepacks.*: my-pack\./)).toBeInTheDocument();
  });

  it('shows the Update action for a game installed without Google, and not for Google Play', async () => {
    mockEmulators.mockResolvedValue(one);
    mockStatus.mockResolvedValue({ gameId: 'g1', deviceSerial: 'emulator-5554', deviceState: 'device', installed: true, installedVersionName: '7.0.159', installSource: 'apkPure', hasTrustedCertificate: true });
    running({ state: 'checking' });

    render(<GameInstallPage />);
    await screen.findByText('The game is installed (version 7.0.159).');
    expect(screen.getByText('This game does not update itself. Click Update when the game asks for a new version.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Update' }));
    await waitFor(() => expect(mockStart).toHaveBeenCalledWith({ gameId: 'g1', sourceType: 'apkPure', instanceIndexes: [0] }));
  });

  it('shows no Update action for a game from Google Play', async () => {
    mockEmulators.mockResolvedValue(one);
    mockStatus.mockResolvedValue({ gameId: 'g1', deviceSerial: 'emulator-5554', deviceState: 'device', installed: true, installSource: 'googlePlay', hasTrustedCertificate: false });

    render(<GameInstallPage />);
    await screen.findByText('The game is installed.');
    expect(screen.queryByRole('button', { name: 'Update' })).not.toBeInTheDocument();
  });
});

describe('GameInstallPage, US3 Advanced', () => {
  const one = { ldPlayerFound: true, items: [{ index: 0, name: 'Monday', state: 'running' as const, deviceSerial: 'emulator-5554' }] };
  const source = { id: 's1', name: 'Mirror', downloadUrl: 'https://files.example.org/pns.apk', packageName: 'com.global.ztmslg', createdAtUtc: '2026-12-14T10:00:00Z', updatedAtUtc: '2026-12-14T10:00:00Z' };

  const openAdvanced = async () => {
    render(<GameInstallPage />);
    await screen.findByText('The game is not installed.');
    const details = screen.getByText('Advanced').closest('details')!;
    expect(details).not.toHaveAttribute('open');
    expect(mockFiles).not.toHaveBeenCalled();
    act(() => {
      details.open = true;
      fireEvent(details, new Event('toggle'));
    });
    await waitFor(() => expect(mockFiles).toHaveBeenCalled());
  };

  beforeEach(() => {
    mockEmulators.mockResolvedValue(one);
    mockSources.mockResolvedValue([]);
    mockStart.mockResolvedValue(view([job({ state: 'checking', sourceType: 'local' })]));
    mockRun.mockResolvedValue(view([job({ state: 'checking', sourceType: 'local' })]));
  });

  it('is closed by default, lists the files, and starts a local install', async () => {
    mockFiles.mockResolvedValue({ folder: 'C:\\data\\packages', files: [
      { fileName: 'pns.apkm', kind: 'apkm', sizeBytes: 524288000, modifiedAtUtc: '2026-12-14T10:00:00Z', packageName: 'com.global.ztmslg', versionName: '7.0.159' }
    ] });

    await openAdvanced();

    const box = await screen.findByLabelText(/pns\.apkm · 500\.0 MB · .* · com\.global\.ztmslg 7\.0\.159/);
    const startButton = screen.getByRole('button', { name: 'Start install' });
    expect(startButton).toBeDisabled();
    fireEvent.click(box);
    fireEvent.click(startButton);
    await waitFor(() => expect(mockStart).toHaveBeenCalledWith({ gameId: 'g1', sourceType: 'local', fileNames: ['pns.apkm'], instanceIndexes: [0] }));
  });

  it('shows the folder message for an empty folder and for a missing folder', async () => {
    mockFiles.mockResolvedValue({ folder: 'C:\\data\\packages', files: [] });
    await openAdvanced();
    expect(await screen.findByText(/The package folder has no game files\. Put the game files .* in the folder C:\\data\\packages\./)).toBeInTheDocument();

    mockFiles.mockRejectedValue(new InstallApiError(409, 'packages_folder_missing', 'The game file folder is not set, is missing, or is empty.', ['Set the folder in the settings (GAMEBOT_PACKAGES_DIR), or put the game files in it.']));
    fireEvent.click(screen.getByRole('button', { name: 'Refresh the package files' }));
    expect(await screen.findByText('The game file folder is not set, is missing, or is empty.')).toBeInTheDocument();
    expect(screen.getByText('Set the folder in the settings (GAMEBOT_PACKAGES_DIR), or put the game files in it.')).toBeInTheDocument();
  });

  it('adds a source with the form and installs from it', async () => {
    mockFiles.mockResolvedValue({ folder: 'C:\\data\\packages', files: [] });
    mockCreateSource.mockResolvedValue(source);
    await openAdvanced();

    fireEvent.click(await screen.findByRole('button', { name: 'Add a source' }));
    const form = screen.getByRole('group', { name: 'Add a source' });
    expect(within(form).getByLabelText('Android package name')).toHaveValue('com.global.ztmslg');
    expect(within(form).getByText('Copy the fingerprint from the result of a local install.')).toBeInTheDocument();
    fireEvent.change(within(form).getByLabelText('Name'), { target: { value: 'Mirror' } });
    fireEvent.change(within(form).getByLabelText('Download address (https)'), { target: { value: 'https://files.example.org/pns.apk' } });
    mockSources.mockResolvedValue([source]);
    fireEvent.click(within(form).getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(mockCreateSource).toHaveBeenCalledWith({ name: 'Mirror', downloadUrl: 'https://files.example.org/pns.apk', packageName: 'com.global.ztmslg', certificateSha256: null }));
    fireEvent.click(await screen.findByRole('button', { name: 'Install from the source' }));
    await waitFor(() => expect(mockStart).toHaveBeenCalledWith({ gameId: 'g1', sourceType: 'savedSource', savedSourceId: 's1', instanceIndexes: [0] }));
  });

  it('asks before it deletes a source', async () => {
    mockFiles.mockResolvedValue({ folder: 'C:\\data\\packages', files: [] });
    mockSources.mockResolvedValue([source]);
    mockDeleteSource.mockResolvedValue(undefined);
    await openAdvanced();

    fireEvent.click(await screen.findByRole('button', { name: 'Delete Mirror' }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText(/deletes the saved source "Mirror"/)).toBeInTheDocument();
    expect(mockDeleteSource).not.toHaveBeenCalled();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));

    await waitFor(() => expect(mockDeleteSource).toHaveBeenCalledWith('s1'));
  });
});

describe('targetsOf', () => {
  it('uses the indexes when all emulators have one, and the serials when not', () => {
    expect(targetsOf([{ index: 2, name: 'a', state: 'running', deviceSerial: 's' }])).toEqual({ instanceIndexes: [2] });
    expect(targetsOf([{ index: null, name: 'a', state: 'running', deviceSerial: 's' }])).toEqual({ deviceSerials: ['s'] });
  });
});
