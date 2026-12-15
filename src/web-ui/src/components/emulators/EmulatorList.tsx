import React from 'react';
import { useLayoutMode } from '../../hooks/useLayoutMode';
import { IconButton } from '../ui/IconButton';
import { StatusChip } from '../ui/StatusChip';
import type { EmulatorRow } from '../../services/emulatorsApi';
import { differenceText, hasDifferences, isJobOnlyRow, isRowBusyWithJob, jobKindText, queueNames, settingsSummary, stateChip } from './emulatorText';

export type EmulatorListProps = {
  rows: EmulatorRow[];
  selectedKey: string | null;
  actionsOff: boolean;
  onStart: (row: EmulatorRow) => void;
  onStop: (row: EmulatorRow) => void;
  onSettings: (row: EmulatorRow) => void;
  onDelete: (row: EmulatorRow) => void;
  onRetry: (row: EmulatorRow) => void;
  onDismiss: (row: EmulatorRow) => void;
};

/** Feature 234: the list of the emulator instances. Each row is a card with the state, the settings, and the actions. */
export const EmulatorList: React.FC<EmulatorListProps> = ({ rows, selectedKey, actionsOff, onStart, onStop, onSettings, onDelete, onRetry, onDismiss }) => {
  const size = useLayoutMode() === 'phone' ? 'touch' : 'default';
  return (
  <ul className="emulators__list" aria-label="Emulators">
    {rows.map((row) => {
      const chip = stateChip(row.state);
      const jobOnly = isJobOnlyRow(row);
      const busyWithJob = isRowBusyWithJob(row);
      const off = actionsOff || busyWithJob;
      const rowId = row.key ?? `job:${row.lastJob?.id ?? row.name}`;
      return (
        <li key={rowId} className={`emulators__item${selectedKey === row.key ? ' emulators__item--selected' : ''}`} data-testid={`emulator-${rowId}`}>
          <div className="emulators__item-head">
            <span className="emulators__name">{row.name}</span>
            <StatusChip state={chip.state} text={chip.text} />
            {row.busyBy && <span className="emulators__busy">In use: {row.busyBy}</span>}
          </div>
          {!jobOnly && (
            <>
              <div className="emulators__meta">{settingsSummary(row)}</div>
              <div className={`emulators__match${hasDifferences(row) ? ' emulators__match--off' : ''}`}>{differenceText(row)}</div>
              {row.queues.length > 0 && <div className="emulators__meta">Queues: {queueNames(row)}</div>}
            </>
          )}
          {row.lastJob && row.state !== 'running' && row.state !== 'stopped' && (
            <div className="emulators__job" role="status">
              {jobKindText(row.lastJob)}: {row.lastJob.state}
              {row.lastJob.errorText ? `. ${row.lastJob.errorText}` : ''}
            </div>
          )}
          <div className="emulators__actions">
            {jobOnly ? (
              <>
                <IconButton size={size} icon="reload" label={`Retry ${row.name}`} onClick={() => onRetry(row)} />
                <IconButton size={size} icon="close" label={`Dismiss ${row.name}`} onClick={() => onDismiss(row)} />
              </>
            ) : (
              <>
                {row.state === 'running' ? (
                  <IconButton size={size} icon="stop" label={`Stop ${row.name}`} disabled={off} onClick={() => onStop(row)} />
                ) : (
                  <IconButton size={size} icon="play" label={`Start ${row.name}`} disabled={off} onClick={() => onStart(row)} />
                )}
                <IconButton size={size} icon="settings" label={`Settings of ${row.name}`} disabled={off} onClick={() => onSettings(row)} />
                <IconButton size={size} tone="danger" icon="delete" label={`Delete ${row.name}`} disabled={off} onClick={() => onDelete(row)} />
              </>
            )}
          </div>
        </li>
      );
    })}
  </ul>
  );
};
