import React, { useCallback, useEffect, useState } from 'react';
import { TokenGate } from '../components/TokenGate';
import { ConfigParameterList } from '../components/ConfigParameterList';
import { ConfigFileSection } from '../components/ConfigFileSection';
import { getConfigSnapshot, updateParameters, reorderParameters } from '../services/config';
import type { ConfigurationParameter } from '../services/config';
import { ApiError } from '../lib/api';
import { useLayoutMode } from '../hooks/useLayoutMode';
import { useAuthStatus } from '../lib/authStatus';
import { SignInDevicesSection } from '../components/auth/SignInDevicesSection';
import { PageHeader } from '../components/ui/PageHeader';
import { Button } from '../components/ui/Button';
import { Icon } from '../components/ui/Icon';
import './SettingsPages.css';

export const CONFIGURATION_AREA_PATH = '/configuration';

type ConfigurationPageProps = {
  token: string;
  onTokenChange: (t: string) => void;
  onRememberChange: (remember: boolean) => void;
  onBaseUrlChange: (url: string) => void;
};

const POLICY_FILES = [
  { fileName: 'execution-log-policy.json', title: 'Execution log policy' },
  { fileName: 'logging-policy.json', title: 'Logging policy' },
] as const;

export const ConfigurationPage: React.FC<ConfigurationPageProps> = ({ token, onTokenChange, onRememberChange, onBaseUrlChange }) => {
  const phone = useLayoutMode() === 'phone';
  // The card of the sign-in devices shows only when the sign-in function is on (feature 187).
  const signInEnabled = useAuthStatus().status?.signInEnabled === true;
  const [params, setParams] = useState<ConfigurationParameter[]>([]);
  const [loading, setLoading] = useState(true);
  const [fetchError, setFetchError] = useState<string | null>(null);
  const [openFile, setOpenFile] = useState<string | null>(null);
  const [fileCounts, setFileCounts] = useState<Record<string, number>>({});
  // True while an edit panel is open. On a phone the panel is a full page, so the other cards hide.
  const [editing, setEditing] = useState(false);

  const fetchConfig = useCallback(async () => {
    setLoading(true);
    setFetchError(null);
    try {
      const snap = await getConfigSnapshot();
      setParams(Object.values(snap.parameters));
    } catch (err) {
      setFetchError(err instanceof ApiError ? err.message : 'Failed to load configuration');
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => { fetchConfig(); }, [fetchConfig]);

  const handleApply = useCallback(async (updates: Record<string, string | null>) => {
    try {
      const snap = await updateParameters(updates);
      setParams(Object.values(snap.parameters));
    } catch (err) {
      throw err instanceof ApiError ? err : new Error('Failed to apply changes');
    }
  }, []);

  const handleReorder = useCallback(async (orderedKeys: string[]) => {
    // Optimistic: reorder locally immediately
    const prevParams = params;
    const keyMap = new Map(params.map(p => [p.name, p]));
    const reordered = orderedKeys.map(k => keyMap.get(k)).filter(Boolean) as ConfigurationParameter[];
    // Append any missing
    for (const p of params) {
      if (!orderedKeys.includes(p.name)) reordered.push(p);
    }
    setParams(reordered);

    try {
      const snap = await reorderParameters(orderedKeys);
      setParams(Object.values(snap.parameters));
    } catch {
      setParams(prevParams); // Rollback
    }
  }, [params]);

  const policyDetail = (fileName: string): string => {
    const count = fileCounts[fileName];
    if (count === undefined) return fileName;
    return `${fileName} · ${count} ${count === 1 ? 'parameter' : 'parameters'}`;
  };

  return (
    <div className={`configuration-view${editing ? ' configuration-view--editing' : ''}`}>
      {!phone && <PageHeader title="Configuration" />}

      <section className="ui-card-block config-card" aria-label="Connection">
        <h3 className="config-hide-when-editing">Connection</h3>
        <TokenGate
          token={token}
          onTokenChange={onTokenChange}
          onRememberChange={onRememberChange}
          onBaseUrlChange={onBaseUrlChange}
        />
      </section>

      {signInEnabled && (
        <section className="ui-card-block config-card" aria-label="Sign-in devices">
          <h3 className="config-hide-when-editing">Sign-in devices</h3>
          <SignInDevicesSection />
        </section>
      )}

      <section className="ui-card-block config-card" aria-label="Parameters">
        <h3 className="config-hide-when-editing">Parameters</h3>
        <p className="form-hint config-hide-when-editing">Drag a row to change the order.</p>
        {loading && <p>Loading configuration…</p>}
        {fetchError && (
          <div className="config-fetch-error">
            <p className="form-error" role="alert">{fetchError}</p>
            <Button variant="secondary" onClick={fetchConfig}>Retry</Button>
          </div>
        )}
        {!loading && !fetchError && (
          <ConfigParameterList
            parameters={params}
            onApply={handleApply}
            onReorder={handleReorder}
            onEditingChange={setEditing}
          />
        )}
      </section>

      <section className="ui-card-block config-card" aria-label="Policy files">
        <h3 className="config-hide-when-editing">Policy files</h3>
        <div className="config-policy-files">
          {POLICY_FILES.map(({ fileName, title }) => {
            const open = openFile === fileName;
            return (
              <div key={fileName} className="config-policy">
                <button
                  type="button"
                  className="config-policy-row config-hide-when-editing"
                  aria-expanded={open}
                  onClick={() => setOpenFile(open ? null : fileName)}
                >
                  <span className="config-policy-row__text">
                    <span className="config-policy-row__title">{title}</span>
                    <span className="ui-muted config-policy-row__detail">{policyDetail(fileName)}</span>
                  </span>
                  <span className={`config-policy-row__chevron${open ? ' is-open' : ''}`} aria-hidden="true"><Icon name="open" /></span>
                </button>
                {open && (
                  <div className="config-policy__list">
                    <ConfigFileSection
                      fileName={fileName}
                      onLoaded={(count) => setFileCounts((prev) => ({ ...prev, [fileName]: count }))}
                      onEditingChange={setEditing}
                    />
                  </div>
                )}
              </div>
            );
          })}
        </div>
      </section>
    </div>
  );
};
