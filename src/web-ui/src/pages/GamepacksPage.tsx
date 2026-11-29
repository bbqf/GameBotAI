import React, { useCallback, useEffect, useState } from 'react';
import {
  CatalogApiError,
  CatalogGamepack,
  CatalogInstallRejectedError,
  CatalogInstallResult,
  CatalogSettings,
  getCatalogSettings,
  installFromCatalog,
  listCatalog,
  putCatalogSettings
} from '../services/gamepackCatalog';
import { Button } from '../components/ui/Button';
import { InfoDialog } from '../components/ui/InfoDialog';
import { ListView } from '../components/ui/ListView';
import { PageHeader } from '../components/ui/PageHeader';
import { RowActionMenu } from '../components/ui/RowActionMenu';
import { StatusChip } from '../components/ui/StatusChip';
import { Toggle } from '../components/ui/Toggle';
import type { ListColumn, RowAction } from '../components/ui/types';
import { useLayoutMode } from '../hooks/useLayoutMode';
import { gamepackChip, gamepackState, mainActionVersion } from './settingsText';
import './GamepacksPage.css';

export const GAMEPACKS_AREA_PATH = '/gamepacks';

// Plain words for each reason code. The page never shows a raw code alone.
const reasonText: Record<string, string> = {
  not_configured: 'No catalog is set. Enter a catalog location and save it.',
  invalid_location: 'The catalog location is not valid.',
  unreachable: 'The catalog cannot be reached.',
  unauthorized: 'The catalog refused the token.',
  forbidden: 'The catalog does not allow this token.',
  not_found: 'The catalog does not have this file.',
  index_invalid: 'The catalog index is missing or not valid.',
  index_too_large: 'The catalog index is too large.',
  file_missing: 'The catalog does not have the gamepack file.',
  file_too_large: 'The file is too large.',
  hash_mismatch: 'The file does not match its hash. The install stopped.',
  redirect_refused: 'The catalog sent the request to another place. The request stopped.',
  timeout: 'The catalog did not answer in time.',
  entry_not_listed: 'The catalog does not list this version.',
  signature_rejected: 'The signature check rejected the gamepack.'
};

const errorText = (err: unknown, fallback: string): string => {
  if (err instanceof CatalogApiError) {
    const plain = reasonText[err.code];
    if (plain) return err.message && err.message !== plain ? `${plain} ${err.message}` : plain;
    return err.message || fallback;
  }
  return err instanceof Error ? err.message : fallback;
};

// The text shows when an error has no reason (for example a network error).
const UNKNOWN_CAUSE_TEXT = 'The cause is not known. See the service log.';

// A notice can have a list of lines under the text (the failure summary).
type Notice = { kind: 'ok' | 'error'; text: string; lines?: string[] };

// One line for each summary entry: "<count> <label>. <remedy>". The text comes from the server.
export const summaryText = (result: CatalogInstallResult | undefined): string[] =>
  (result?.summary?.entries ?? []).map((e) => `${e.count} ${e.label}. ${e.remedy}`);

const takeOverSentence = (result: CatalogInstallResult): string =>
  result.wouldInstallWithTakeOver === undefined
    ? ''
    : result.wouldInstallWithTakeOver
      ? 'Take-over would resolve all problems.'
      : 'Take-over would not resolve all problems.';

// The last dry run. A take-over install is allowed only after a valid dry run with the same version and take-over choice.
type LastDryRun = { key: string; takeOver: boolean; valid: boolean; takenOver: number };

const TAKE_OVER_FIRST_HINT = 'Run the dry run with take-over first.';

export const GamepacksPage: React.FC = () => {
  const phone = useLayoutMode() === 'phone';
  const [settings, setSettings] = useState<CatalogSettings | null>(null);
  const [location, setLocation] = useState('');
  const [allowInsecure, setAllowInsecure] = useState(false);
  const [token, setToken] = useState('');
  const [settingsNotice, setSettingsNotice] = useState<Notice | null>(null);
  const [packs, setPacks] = useState<CatalogGamepack[] | null>(null);
  const [listError, setListError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [dryRun, setDryRun] = useState(false);
  const [takeOver, setTakeOver] = useState(false);
  const [lastDryRun, setLastDryRun] = useState<LastDryRun | null>(null);
  const [busyKey, setBusyKey] = useState<string | null>(null);
  const [installNotice, setInstallNotice] = useState<Notice | null>(null);
  const [changesOf, setChangesOf] = useState<CatalogGamepack | null>(null);

  // The list loads on open and on the Refresh button only. There is no timer (FR-015).
  const reload = useCallback(async () => {
    setLoading(true);
    setListError(null);
    try {
      const list = await listCatalog();
      setPacks(list.gamepacks);
    } catch (err) {
      setPacks(null);
      setListError(errorText(err, 'The list could not be loaded.'));
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    let cancelled = false;
    getCatalogSettings()
      .then((s) => {
        if (cancelled) return;
        setSettings(s);
        setLocation(s.location ?? '');
        // A missing value means off. The checkbox must always get a boolean, so it stays a controlled input.
        setAllowInsecure(s.allowInsecure === true);
      })
      .catch((err) => {
        if (!cancelled) setSettingsNotice({ kind: 'error', text: errorText(err, 'The settings could not be loaded.') });
      });
    void reload();
    return () => {
      cancelled = true;
    };
  }, [reload]);

  const handleSave = async (event: React.FormEvent) => {
    event.preventDefault();
    setSettingsNotice(null);
    try {
      // The token field is never filled from the server. Empty means keep the saved token.
      const saved = await putCatalogSettings({
        location: location.trim() === '' ? null : location.trim(),
        allowInsecure,
        token: token === '' ? null : token
      });
      setSettings(saved);
      setToken('');
      setSettingsNotice({ kind: 'ok', text: 'The settings are saved.' });
      await reload();
    } catch (err) {
      setSettingsNotice({ kind: 'error', text: errorText(err, 'The settings were not saved.') });
    }
  };

  const handleClearToken = async () => {
    setSettingsNotice(null);
    try {
      const saved = await putCatalogSettings({ location: settings?.location ?? null, allowInsecure: settings?.allowInsecure ?? false, token: '' });
      setSettings(saved);
      setSettingsNotice({ kind: 'ok', text: 'The token is cleared.' });
    } catch (err) {
      setSettingsNotice({ kind: 'error', text: errorText(err, 'The token was not cleared.') });
    }
  };

  const handleInstall = async (name: string, version: string) => {
    const key = `${name}@${version}`;
    setBusyKey(key);
    setInstallNotice(null);
    try {
      const result = await installFromCatalog(name, version, dryRun, takeOver);
      const counts = `Created ${result.created}, updated ${result.updated}, removed ${result.removed}.`;
      if (dryRun) {
        const takenOver = result.takenOver ?? 0;
        setLastDryRun({ key, takeOver, valid: result.valid, takenOver });
        const takeOverText = takeOver ? ` Take over ${takenOver}.` : '';
        const problems = (result.problems ?? [])
          .map((p) => p.message)
          .filter((m): m is string => !!m)
          .join(' ');
        const lines = summaryText(result);
        if (result.valid) {
          const headline = result.summary?.headline ? ` ${result.summary.headline}` : '';
          setInstallNotice({
            kind: 'ok',
            text: `Dry run for ${name} ${version}: the install would work. Nothing changed. ${counts}${takeOverText}${headline}`
          });
        }
        else if (lines.length > 0) {
          const sentence = takeOverSentence(result);
          setInstallNotice({
            kind: 'error',
            text: `Dry run for ${name} ${version}: the install would fail. Nothing changed.${takeOverText}${sentence ? ` ${sentence}` : ''}`,
            lines
          });
        }
        else {
          // An old server gives no summary. The page shows the problem messages.
          setInstallNotice({
            kind: 'error',
            text: `Dry run for ${name} ${version}: the install would fail. Nothing changed.${takeOverText}${problems ? ` ${problems}` : ''}`
          });
        }
      } else {
        setInstallNotice({ kind: 'ok', text: `Installed ${name} ${version}. ${counts}` });
        setLastDryRun(null);
        await reload();
      }
    } catch (err) {
      if (dryRun) setLastDryRun(null);
      const head = `${dryRun ? 'Dry run' : 'Install'} of ${name} ${version} failed. Nothing changed.`;
      const lines = err instanceof CatalogInstallRejectedError ? summaryText(err.result) : [];
      if (lines.length > 0) {
        setInstallNotice({ kind: 'error', text: head, lines });
      }
      else {
        const reason = errorText(err, '').trim();
        setInstallNotice({ kind: 'error', text: `${head} ${reason || UNKNOWN_CAUSE_TEXT}` });
      }
    } finally {
      setBusyKey(null);
    }
  };

  const handleTakeOverChange = (checked: boolean) => {
    setTakeOver(checked);
    setLastDryRun(null);
    setInstallNotice(null);
  };

  // With take-over on and Dry run off, the button needs a valid dry run for the same version and choice.
  const needsDryRun = (key: string): boolean =>
    takeOver &&
    !dryRun &&
    !(lastDryRun !== null && lastDryRun.valid && lastDryRun.key === key && lastDryRun.takeOver === takeOver);

  const refreshButton = (
    <Button variant="secondary" icon="reload" disabled={loading} onClick={() => void reload()}>Refresh</Button>
  );

  // The hint shows while a main action waits for a valid dry run.
  const showTakeOverHint = (packs ?? []).some((pack) => {
    const version = mainActionVersion(pack);
    return version !== null && needsDryRun(`${pack.name}@${version}`);
  });

  const rowMenu = (pack: CatalogGamepack): RowAction[] => {
    const main = mainActionVersion(pack);
    const items: RowAction[] = pack.versions
      .filter((v) => v.version !== main && !v.installed)
      .map((v) => ({
        id: `install-${v.version}`,
        label: `Install ${v.version}`,
        icon: 'download' as const,
        disabled: busyKey !== null || needsDryRun(`${pack.name}@${v.version}`),
        onSelect: () => void handleInstall(pack.name, v.version)
      }));
    items.push({ id: 'changes', label: 'Show changes', icon: 'logs', onSelect: () => setChangesOf(pack) });
    return items;
  };

  const mainAction = (pack: CatalogGamepack): React.ReactNode => {
    const state = gamepackState(pack);
    const version = mainActionVersion(pack);
    if (state === 'installed' || !version) return null;
    const key = `${pack.name}@${version}`;
    const label = state === 'update' ? 'Update' : 'Install';
    return (
      <Button
        variant={state === 'update' ? 'primary' : 'secondary'}
        ariaLabel={`${label} ${pack.name} ${version}`}
        disabled={busyKey !== null || needsDryRun(key)}
        onClick={() => void handleInstall(pack.name, version)}
      >
        {busyKey === key ? 'Working...' : label}
      </Button>
    );
  };

  const renderActions = (pack: CatalogGamepack): React.ReactNode => (
    <>
      {mainAction(pack)}
      <RowActionMenu label={`More actions for ${pack.name}`} actions={rowMenu(pack)} />
    </>
  );

  const renderPhoneActions = (pack: CatalogGamepack): React.ReactNode => (
    <>
      {mainAction(pack)}
      <RowActionMenu size="touch" label={`More actions for ${pack.name}`} actions={rowMenu(pack)} />
    </>
  );

  const latestText = (pack: CatalogGamepack): string => {
    const latest = pack.versions[0];
    if (!latest) return '';
    const change = latest.changelog?.replace(/\s+/g, ' ').trim();
    return change ? `${latest.version} · ${change}` : latest.version;
  };

  const columns: ListColumn<CatalogGamepack>[] = [
    { id: 'name', header: 'Gamepack', width: 200, render: (p) => <strong>{p.name}</strong>, text: (p) => p.name },
    { id: 'installed', header: 'Installed', width: 110, render: (p) => <span className="ui-num">{p.installedVersion || '—'}</span> },
    {
      id: 'status',
      header: 'Status',
      width: 150,
      render: (p) => {
        const chip = gamepackChip(gamepackState(p));
        return <StatusChip state={chip.state} text={chip.text} />;
      }
    },
    {
      id: 'latest',
      header: 'Latest version',
      width: 'flex',
      render: (p) => <span className="ui-muted gamepacks-latest">{latestText(p)}</span>,
      text: (p) => latestText(p)
    }
  ];

  return (
    <div className="gamepacks-page">
      {phone ? (
        <div className="gamepacks-phone-actions">{refreshButton}</div>
      ) : (
        <PageHeader title="Gamepacks" actions={refreshButton} />
      )}

      {(installNotice || listError) && (
      <div className="ui-message-area">
        {installNotice && (
          <div role={installNotice.kind === 'error' ? 'alert' : 'status'} className={installNotice.kind === 'error' ? 'error' : undefined}>
            {installNotice.text}
            {installNotice.lines && (
              <ul className="gamepacks-summary">
                {installNotice.lines.map((line) => (
                  <li key={line}>{line}</li>
                ))}
              </ul>
            )}
          </div>
        )}
        {listError && <p role="alert" className="error">{listError}</p>}
      </div>
      )}

      {/* The list has its own column headings, so no visible section heading (as on Execution logs). */}
      <section className="gamepacks-section" aria-label="Available gamepacks">
        {packs && packs.length > 0 ? (
          <ListView<CatalogGamepack>
            ariaLabel="Available gamepacks"
            columns={columns}
            rows={packs}
            getRowKey={(p) => p.name}
            renderActions={renderActions}
            renderPhoneActions={renderPhoneActions}
            actionsColumn={{ header: 'Actions', width: 190 }}
            phone={{
              title: (p) => p.name,
              chip: (p) => {
                const chip = gamepackChip(gamepackState(p));
                return <StatusChip state={chip.state} text={chip.text} />;
              },
              // "1.0.0 → 1.2.0" only for an update; otherwise the one version that matters.
              meta: (p) => {
                const latest = p.versions[0]?.version ?? '—';
                const state = gamepackState(p);
                if (state === 'update') return `${p.installedVersion} → ${latest}`;
                return state === 'installed' ? p.installedVersion ?? latest : latest;
              }
            }}
          />
        ) : (
          <div className="gamepacks-empty" role="status">
            {packs ? 'The catalog has no gamepacks.' : loading ? 'Loading...' : ''}
          </div>
        )}
      </section>

      <section className="ui-card-block gamepacks-card" aria-label="Install options">
        <h3>Install options</h3>
        <div className="gamepacks-options">
          <div className="ui-field">
            <Toggle checked={dryRun} onChange={setDryRun} label="Dry run" describedBy="gp-dry-run-help" />
            <div id="gp-dry-run-help" className="ui-field__help">Checks the gamepack. Nothing changes.</div>
          </div>
          <div className="ui-field">
            <Toggle checked={takeOver} onChange={handleTakeOverChange} label="Take over objects with the same name" describedBy="gp-take-over-help" />
            <div id="gp-take-over-help" className="ui-field__help">The gamepack replaces them. The old content goes to a backup.</div>
          </div>
        </div>
        {showTakeOverHint && <div className="ui-field__help" role="note">{TAKE_OVER_FIRST_HINT}</div>}
      </section>

      <section className="ui-card-block gamepacks-card" aria-label="Catalog">
        <h3>Catalog</h3>
        <form className="gamepacks-settings" onSubmit={handleSave}>
          <div className="ui-field">
            <label className="ui-field__label" htmlFor="gp-location">Catalog location</label>
            <input
              id="gp-location"
              className="ui-field__input"
              type="text"
              value={location}
              onChange={(e) => setLocation(e.target.value)}
              placeholder="https://example.com/catalog/ or C:\catalog"
            />
            <div className="ui-field__help">A web address or a folder. The token and &quot;Allow http&quot; apply to web addresses only.</div>
          </div>
          <div className="ui-field">
            <label className="ui-field__label" htmlFor="gp-token">Token</label>
            <input
              id="gp-token"
              className="ui-field__input"
              type="password"
              value={token}
              autoComplete="off"
              placeholder={settings?.tokenSet ? 'A token is set. Type to replace it.' : ''}
              onChange={(e) => setToken(e.target.value)}
            />
          </div>
          <div className="ui-field">
            <Toggle checked={allowInsecure} onChange={setAllowInsecure} label="Allow http addresses" describedBy="gp-http-help" />
            <div id="gp-http-help" className="ui-field__help">Not secure.</div>
          </div>
          {settingsNotice && (
            <p role={settingsNotice.kind === 'error' ? 'alert' : 'status'} className={settingsNotice.kind === 'error' ? 'error' : undefined}>
              {settingsNotice.text}
            </p>
          )}
          <div className="gamepacks-actions">
            {settings?.tokenSet && (
              <Button variant="danger-outline" onClick={handleClearToken}>Clear token</Button>
            )}
            <Button variant="primary" type="submit">Save catalog</Button>
          </div>
        </form>
      </section>

      <InfoDialog open={changesOf !== null} title={changesOf ? `Changes of ${changesOf.name}` : ''} onClose={() => setChangesOf(null)}>
        {changesOf?.versions.map((v) => (
          <section key={v.version} className="gamepacks-changes">
            <h4>{v.version}</h4>
            <p>{v.changelog || 'No change text.'}</p>
          </section>
        ))}
      </InfoDialog>
    </div>
  );
};
