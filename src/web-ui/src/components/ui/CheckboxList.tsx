import React, { useEffect, useRef } from 'react';

export type CheckboxItem = { id: string; label: string };

export type CheckboxListProps = {
  ariaLabel: string;
  title: string;
  items: CheckboxItem[];
  selected: Set<string>;
  onChange: (next: Set<string>) => void;
  disabled?: boolean;
  testId?: string;
};

/** A titled list of checkboxes. The first row, "Select all", selects or clears all items (rule F8). */
export const CheckboxList: React.FC<CheckboxListProps> = ({ ariaLabel, title, items, selected, onChange, disabled, testId }) => {
  const allRef = useRef<HTMLInputElement>(null);
  const count = items.filter((item) => selected.has(item.id)).length;
  const all = items.length > 0 && count === items.length;
  const some = count > 0 && !all;

  useEffect(() => {
    if (allRef.current) allRef.current.indeterminate = some;
  }, [some]);

  const toggleAll = () => {
    onChange(all ? new Set() : new Set(items.map((item) => item.id)));
  };

  const toggleItem = (id: string) => {
    const next = new Set(selected);
    if (next.has(id)) next.delete(id);
    else next.add(id);
    onChange(next);
  };

  return (
    <fieldset className="ui-checklist" aria-label={ariaLabel} data-testid={testId}>
      <legend className="ui-checklist__title">{title}</legend>
      <label className="ui-checklist__row ui-checklist__row--all">
        <input
          ref={allRef}
          type="checkbox"
          aria-label={`Select all ${title}`}
          checked={all}
          disabled={disabled}
          onChange={toggleAll}
        />
        <span className="ui-checklist__text">Select all</span>
        <span className="ui-checklist__count">{count} of {items.length}</span>
      </label>
      {items.map((item) => (
        <label key={item.id} className="ui-checklist__row">
          <input
            type="checkbox"
            checked={selected.has(item.id)}
            disabled={disabled}
            onChange={() => toggleItem(item.id)}
          />
          <span className="ui-checklist__text" title={item.label}>{item.label}</span>
        </label>
      ))}
    </fieldset>
  );
};
