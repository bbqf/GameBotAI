import React, { useEffect, useState } from 'react';
import {
  getExecutionLogSettings,
  setExecutionLogSettings,
  type StandardLogKind
} from '../services/executionLogsApi';
import { PageHeader } from '../components/ui/PageHeader';
import { Button } from '../components/ui/Button';
import { SubTabs } from '../components/ui/SubTabs';
import { useLayoutMode } from '../hooks/useLayoutMode';
import { StandardLogView } from './StandardLogView';
import { VerboseLogFocus, VerboseLogGrid } from './VerboseLogGrid';
import type { TimestampMode } from './logTime';
import './SettingsPages.css';

const STEP_THROUGH_ORIGIN = 'step-through';

type LogLevelTab = 'standard' | 'verbose';

const LEVEL_TABS: { id: LogLevelTab; label: string }[] = [
  { id: 'standard', label: 'Standard' },
  { id: 'verbose', label: 'Verbose' }
];

export const VERBOSE_HINT = 'Record all details of new runs. This uses more disk space.';

export const ExecutionLogsPage: React.FC = () => {
  const layout = useLayoutMode();
  const [tab, setTab] = useState<LogLevelTab>('standard');
  const [focus, setFocus] = useState<VerboseLogFocus | undefined>(undefined);
  const [refreshToken, setRefreshToken] = useState(0);

  // One filter state for the two tabs.
  const [filterTimestamp, setFilterTimestamp] = useState('');
  const [filterObjectName, setFilterObjectName] = useState('');
  const [filterStatus, setFilterStatus] = useState('');
  const [filterOrigin, setFilterOrigin] = useState('');
  const [filterKind, setFilterKind] = useState<StandardLogKind>('sequence');
  const [timestampMode, setTimestampMode] = useState<TimestampMode>('exact');

  // The verbose log setting. Null while the page reads it.
  const [verboseEnabled, setVerboseEnabled] = useState<boolean | null>(null);
  const [savingSetting, setSavingSetting] = useState(false);
  const [settingError, setSettingError] = useState<string | undefined>(undefined);

  useEffect(() => {
    let cancelled = false;
    getExecutionLogSettings()
      .then((settings) => {
        if (!cancelled) setVerboseEnabled(settings.verboseEnabled);
      })
      .catch((err: any) => {
        if (!cancelled) setSettingError(err?.message ?? 'Failed to read the verbose log setting');
      });
    return () => {
      cancelled = true;
    };
  }, []);

  const changeVerbose = async (next: boolean) => {
    const previous = verboseEnabled;
    setSavingSetting(true);
    setSettingError(undefined);
    setVerboseEnabled(next);
    try {
      const saved = await setExecutionLogSettings(next);
      setVerboseEnabled(saved.verboseEnabled);
    } catch (err: any) {
      setVerboseEnabled(previous);
      setSettingError(err?.message ?? 'Failed to save the verbose log setting');
    } finally {
      setSavingSetting(false);
    }
  };

  const openDetails = (rootId: string, executionId: string) => {
    setFocus({ rootId, executionId });
    setTab('verbose');
  };

  const selectTab = (next: LogLevelTab) => {
    setTab(next);
    // A click on a tab by hand ends the focus of an earlier "Details" link.
    if (next === 'standard') setFocus(undefined);
  };

  const verboseControl = (
    <label className="execution-logs-verbose-toggle">
      <input
        type="checkbox"
        checked={verboseEnabled === true}
        disabled={verboseEnabled === null || savingSetting}
        onChange={(event) => void changeVerbose(event.target.checked)}
      />
      <span>Verbose log</span>
    </label>
  );

  const filterBar = (
    <div className="ui-filter-bar execution-logs-filter-bar">
      <input type="search" value={filterObjectName} onChange={(e) => setFilterObjectName(e.target.value)} placeholder="Filter by name" aria-label="Filter by name" />
      <select value={filterStatus} onChange={(e) => setFilterStatus(e.target.value)} aria-label="Status">
        <option value="">All</option>
        <option value="running">Running</option>
        <option value="success">Done</option>
        <option value="failure">Failed</option>
        <option value="goalReached">Goal reached</option>
      </select>
      {(layout === 'phone' || tab === 'standard') && (
        <select value={filterKind} onChange={(e) => setFilterKind(e.target.value as StandardLogKind)} aria-label="Kind">
          <option value="sequence">Sequence runs</option>
          <option value="install">Install</option>
          <option value="emulator">Emulator</option>
        </select>
      )}
      <select value={filterOrigin} onChange={(e) => setFilterOrigin(e.target.value)} aria-label="Origin">
        <option value="">All runs</option>
        <option value={STEP_THROUGH_ORIGIN}>Step-through only</option>
      </select>
      <input type="text" value={filterTimestamp} onChange={(e) => setFilterTimestamp(e.target.value)} placeholder="Filter by time" aria-label="Filter by time" />
      <select className="execution-logs-filter-bar__end" value={timestampMode} onChange={(e) => setTimestampMode(e.target.value as TimestampMode)} aria-label="Time">
        <option value="exact">Exact local time</option>
        <option value="relative">Relative time</option>
      </select>
    </div>
  );

  const filters = { filterTimestamp, filterObjectName, filterStatus, filterOrigin, timestampMode };
  const phone = layout === 'phone';

  return (
    <div className={`execution-logs-view${phone ? ' execution-logs-view--phone' : ''}`}>
      <PageHeader
        title="Execution logs"
        actions={(
          <>
            {verboseControl}
            <Button variant="secondary" icon="reload" onClick={() => setRefreshToken((n) => n + 1)}>Refresh</Button>
          </>
        )}
      />
      <div className="form-hint execution-logs-verbose-hint">{VERBOSE_HINT}</div>
      {settingError && <div className="form-error" role="alert">{settingError}</div>}

      {!phone && <SubTabs ariaLabel="Execution log level" tabs={LEVEL_TABS} active={tab} onSelect={selectTab} />}

      <div className="execution-logs-list-wrap">
        {filterBar}
        {phone || tab === 'standard'
          ? (
            <StandardLogView
              {...filters}
              filterKind={filterKind}
              layout={phone ? 'phone' : 'desktop'}
              onOpenDetails={phone ? undefined : openDetails}
              refreshToken={refreshToken}
            />
          )
          : (
            <VerboseLogGrid
              {...filters}
              verboseEnabled={verboseEnabled !== false}
              focus={focus}
              refreshToken={refreshToken}
            />
          )}
      </div>
    </div>
  );
};
