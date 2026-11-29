import React from 'react';
import type { ConfigurationParameter } from '../services/config';
import { Icon } from './ui/Icon';
import { IconButton } from './ui/IconButton';
import { useLayoutMode } from '../hooks/useLayoutMode';

export type ConfigParameterRowProps = {
  param: ConfigurationParameter;
  /** Opens the edit panel. A row that the page cannot change shows a lock instead. */
  onEdit?: (param: ConfigurationParameter) => void;
  draggable?: boolean;
  onDragStart?: (e: React.DragEvent<HTMLDivElement>) => void;
  onDragOver?: (e: React.DragEvent<HTMLDivElement>) => void;
  onDragEnd?: (e: React.DragEvent<HTMLDivElement>) => void;
  onDrop?: (e: React.DragEvent<HTMLDivElement>) => void;
};

// The host and port come from the installer (network.json) or from an override. The page cannot change them.
const networkParameterNames = ['GAMEBOT_BIND_HOST', 'GAMEBOT_PORT'];
const readOnlySources = ['Environment', 'Configuration', 'NetworkFile'];

export const isReadOnlyParameter = (param: ConfigurationParameter): boolean =>
  readOnlySources.includes(param.source) || networkParameterNames.includes(param.name);

export const SECRET_MASK = '••••';

export const sourceText = (source: string): string => (source === 'NetworkFile' ? 'Network file' : source);

const sourceChipClass = (source: string): string => {
  switch (source) {
    case 'Environment':
    case 'Configuration': return 'ui-chip--paused';
    case 'File':
    case 'NetworkFile': return 'ui-chip--done';
    default: return '';
  }
};

/** The source of a parameter as a chip: a dot and one word. */
export const SourceChip: React.FC<{ source: string }> = ({ source }) => (
  <span className={`ui-chip config-source-chip ${sourceChipClass(source)}`.trim()}>
    <span className="ui-chip__dot" aria-hidden="true" />
    <span className="ui-chip__text">{sourceText(source)}</span>
  </span>
);

export const displayValue = (param: ConfigurationParameter): string =>
  param.isSecret ? SECRET_MASK : String(param.value ?? '');

/** One parameter: desktop 56 px row (handle, name, value, source, action), phone 64 px row (name, then chip and value). */
export const ConfigParameterRow: React.FC<ConfigParameterRowProps> = ({
  param, onEdit, draggable, onDragStart, onDragOver, onDragEnd, onDrop
}) => {
  const phone = useLayoutMode() === 'phone';
  const readOnly = isReadOnlyParameter(param);
  const value = displayValue(param);

  const action = readOnly || !onEdit ? (
    <span className="config-param-lock" role="img" aria-label="Read-only" title="Read-only">
      <Icon name="lock" />
    </span>
  ) : (
    <IconButton icon="edit" label={`Edit ${param.name}`} size={phone ? 'touch' : 'default'} onClick={() => onEdit(param)} />
  );

  return (
    <div
      className={`config-param-row${readOnly ? ' config-param-readonly' : ''}${phone ? ' config-param-row--phone' : ''}`}
      role="listitem"
      draggable={draggable}
      onDragStart={onDragStart}
      onDragOver={onDragOver}
      onDragEnd={onDragEnd}
      onDrop={onDrop}
    >
      {draggable && !phone && (
        <span className="drag-handle" aria-label="Drag to reorder" title="Drag to reorder"><Icon name="drag" /></span>
      )}
      {phone ? (
        <span className="config-param-text">
          <span className="config-param-name">{param.name}</span>
          <span className="config-param-detail">
            <SourceChip source={param.source} />
            <span className="config-param-value ui-mono">{value}</span>
          </span>
        </span>
      ) : (
        <>
          <span className="config-param-name" title={param.name}>{param.name}</span>
          <span className="config-param-value ui-mono" title={param.isSecret ? undefined : value}>{value}</span>
          <SourceChip source={param.source} />
        </>
      )}
      <span className="config-param-action">{action}</span>
    </div>
  );
};
