import React, { useCallback, useMemo, useState } from 'react';
import { ConfigParameterRow, displayValue } from './ConfigParameterRow';
import { ConfigEditPanel } from './ConfigEditPanel';
import type { ConfigurationParameter } from '../services/config';
import { useLayoutMode } from '../hooks/useLayoutMode';

export type ConfigParameterListProps = {
  parameters: ConfigurationParameter[];
  /** Sends one update (feature 212: one key at a time). When it is missing, the rows are read-only. */
  onApply?: (updates: Record<string, string | null>) => Promise<void>;
  onReorder?: (orderedKeys: string[]) => Promise<void>;
  /** Raised when the edit panel opens or closes. The phone page hides the other cards while it is open. */
  onEditingChange?: (editing: boolean) => void;
};

export const ConfigParameterList: React.FC<ConfigParameterListProps> = ({
  parameters, onApply, onReorder, onEditingChange
}) => {
  const phone = useLayoutMode() === 'phone';
  const [filter, setFilter] = useState('');
  const [editingName, setEditingName] = useState<string | null>(null);
  const [dragIdx, setDragIdx] = useState<number | null>(null);

  // The row to edit comes from the current parameters, so the panel shows the value after an update.
  const editing = useMemo(
    () => (editingName ? parameters.find((p) => p.name === editingName) ?? null : null),
    [editingName, parameters]
  );

  const openEdit = useCallback((param: ConfigurationParameter) => {
    setEditingName(param.name);
    onEditingChange?.(true);
  }, [onEditingChange]);

  const closeEdit = useCallback(() => {
    setEditingName(null);
    onEditingChange?.(false);
  }, [onEditingChange]);

  const filterLower = filter.toLowerCase();
  const filtered = useMemo(() => {
    if (!filterLower) return parameters;
    return parameters.filter(p =>
      p.name.toLowerCase().includes(filterLower) ||
      displayValue(p).toLowerCase().includes(filterLower)
    );
  }, [parameters, filterLower]);

  // Drag-and-drop handlers
  const handleDragStart = useCallback((idx: number) => (e: React.DragEvent<HTMLDivElement>) => {
    setDragIdx(idx);
    e.dataTransfer.effectAllowed = 'move';
    e.dataTransfer.setData('text/plain', String(idx));
  }, []);

  const handleDragOver = useCallback((e: React.DragEvent<HTMLDivElement>) => {
    e.preventDefault();
    e.dataTransfer.dropEffect = 'move';
  }, []);

  const handleDrop = useCallback((targetIdx: number) => async (e: React.DragEvent<HTMLDivElement>) => {
    e.preventDefault();
    const sourceIdx = dragIdx;
    setDragIdx(null);
    if (sourceIdx === null || sourceIdx === targetIdx || !onReorder) return;

    // Map filtered indices back to full parameter list
    const fullKeys = parameters.map(p => p.name);
    const sourceKey = filtered[sourceIdx]?.name;
    const targetKey = filtered[targetIdx]?.name;
    if (!sourceKey || !targetKey) return;

    const sourceFullIdx = fullKeys.indexOf(sourceKey);
    const targetFullIdx = fullKeys.indexOf(targetKey);
    if (sourceFullIdx === -1 || targetFullIdx === -1) return;

    const newKeys = [...fullKeys];
    newKeys.splice(sourceFullIdx, 1);
    newKeys.splice(targetFullIdx, 0, sourceKey);

    await onReorder(newKeys);
  }, [dragIdx, filtered, parameters, onReorder]);

  const handleDragEnd = useCallback(() => {
    setDragIdx(null);
  }, []);

  return (
    <div className={`config-param-list${phone && editing ? ' config-param-list--editing' : ''}`}>
      <div className="ui-filter-bar config-param-toolbar config-hide-when-editing">
        <input
          className="config-param-filter"
          type="search"
          placeholder="Filter parameters"
          value={filter}
          onChange={(e) => setFilter(e.target.value)}
          aria-label="Filter parameters"
        />
      </div>
      {filtered.length === 0 ? (
        <p className="config-empty-state config-hide-when-editing">No matching parameters</p>
      ) : (
        <div className="config-param-rows config-hide-when-editing" role="list" aria-label="Parameters">
          {filtered.map((p, idx) => (
            <ConfigParameterRow
              key={p.name}
              param={p}
              onEdit={onApply ? openEdit : undefined}
              draggable={!!onReorder}
              onDragStart={onReorder ? handleDragStart(idx) : undefined}
              onDragOver={onReorder ? handleDragOver : undefined}
              onDrop={onReorder ? handleDrop(idx) : undefined}
              onDragEnd={onReorder ? handleDragEnd : undefined}
            />
          ))}
        </div>
      )}
      {onApply && <ConfigEditPanel param={editing} onApply={onApply} onClose={closeEdit} />}
    </div>
  );
};
