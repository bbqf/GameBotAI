import React, { useCallback, useEffect, useState } from 'react';
import { ConfigParameterList } from './ConfigParameterList';
import { getConfigFileParams, updateConfigFileParams } from '../services/config';
import type { ConfigurationParameter } from '../services/config';
import { ApiError } from '../lib/api';
import { Button } from './ui/Button';

export type ConfigFileSectionProps = {
  fileName: string;
  /** Raised after the file loads, with the number of its parameters. */
  onLoaded?: (count: number) => void;
  onEditingChange?: (editing: boolean) => void;
};

export const ConfigFileSection: React.FC<ConfigFileSectionProps> = ({ fileName, onLoaded, onEditingChange }) => {
  const [params, setParams] = useState<ConfigurationParameter[]>([]);
  const [loading, setLoading] = useState(true);
  const [fetchError, setFetchError] = useState<string | null>(null);

  const fetchFile = useCallback(async () => {
    setLoading(true);
    setFetchError(null);
    try {
      const result = await getConfigFileParams(fileName);
      const list = Object.values(result.parameters);
      setParams(list);
      onLoaded?.(list.length);
    } catch (err) {
      setFetchError(err instanceof ApiError ? err.message : 'Failed to load config file');
    } finally {
      setLoading(false);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [fileName]);

  useEffect(() => { fetchFile(); }, [fetchFile]);

  const handleApply = useCallback(async (updates: Record<string, string | null>) => {
    try {
      const result = await updateConfigFileParams(fileName, updates);
      setParams(Object.values(result.parameters));
    } catch (err) {
      throw err instanceof ApiError ? err : new Error('Failed to apply changes');
    }
  }, [fileName]);

  if (loading) return <p>Loading…</p>;
  if (fetchError) return (
    <div className="config-fetch-error">
      <p className="form-error" role="alert">{fetchError}</p>
      <Button variant="secondary" onClick={fetchFile}>Retry</Button>
    </div>
  );

  if (params.length === 0) return <p className="config-empty-state">File not yet created. Configure via the API to generate it.</p>;

  return (
    <ConfigParameterList
      parameters={params}
      onApply={handleApply}
      onEditingChange={onEditingChange}
    />
  );
};
