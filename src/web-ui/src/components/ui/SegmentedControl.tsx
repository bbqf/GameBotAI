import React, { useRef } from 'react';

export type SegmentedOption<T extends string> = {
  value: T;
  label: string;
  /** The accessible name of the option, when it differs from the visible text. */
  ariaLabel?: string;
};

export type SegmentedControlProps<T extends string> = {
  ariaLabel: string;
  options: SegmentedOption<T>[];
  /** The selected value. An empty text means that no option is selected. */
  value: T | '';
  onChange: (value: T) => void;
  disabled?: boolean;
  /** The data-testid of the radiogroup. */
  testId?: string;
};

/**
 * A group of equal-width options. Only one option is selected. The arrow keys move the selection.
 * A value that no option has means that no option is selected.
 */
export function SegmentedControl<T extends string>({
  ariaLabel,
  options,
  value,
  onChange,
  disabled,
  testId,
}: SegmentedControlProps<T>): React.ReactElement {
  const hasSelection = options.some((option) => option.value === value);
  const refs = useRef<Array<HTMLButtonElement | null>>([]);

  const move = (index: number, step: number) => {
    const next = (index + step + options.length) % options.length;
    refs.current[next]?.focus();
    onChange(options[next].value);
  };

  const onKeyDown = (event: React.KeyboardEvent, index: number) => {
    if (event.key === 'ArrowRight' || event.key === 'ArrowDown') {
      event.preventDefault();
      move(index, 1);
    } else if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') {
      event.preventDefault();
      move(index, -1);
    }
  };

  return (
    <div role="radiogroup" aria-label={ariaLabel} className="ui-segmented" data-testid={testId}>
      {options.map((option, index) => {
        const selected = option.value === value;
        return (
          <button
            key={option.value}
            ref={(el) => { refs.current[index] = el; }}
            type="button"
            role="radio"
            aria-checked={selected}
            aria-label={option.ariaLabel}
            tabIndex={selected || (!hasSelection && index === 0) ? 0 : -1}
            disabled={disabled}
            className="ui-segmented__option"
            onClick={() => onChange(option.value)}
            onKeyDown={(event) => onKeyDown(event, index)}
          >
            {option.label}
          </button>
        );
      })}
    </div>
  );
}
