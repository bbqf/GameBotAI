import React from 'react';
import './SideNav.css';

export type SideNavGroup<T extends string> = {
  id: string;
  title: string;
  items: { id: T; label: string }[];
};

export type SideNavProps<T extends string> = {
  /** The name of the navigation, for example "Settings Navigation". */
  ariaLabel: string;
  groups: SideNavGroup<T>[];
  active: T;
  /** Called on each click, also on the active item (the parent can reset the page). */
  onSelect: (id: T) => void;
};

/** Feature 234: the vertical navigation of the Settings pages. It shows the pages in groups with a heading. */
export function SideNav<T extends string>({ ariaLabel, groups, active, onSelect }: SideNavProps<T>): React.ReactElement {
  const refs = React.useRef<Record<string, HTMLButtonElement | null>>({});
  const flat = groups.flatMap((g) => g.items);

  const move = (index: number) => {
    const count = flat.length;
    refs.current[flat[((index % count) + count) % count].id]?.focus();
  };

  const onKeyDown = (event: React.KeyboardEvent<HTMLButtonElement>, index: number) => {
    if (event.key === 'ArrowDown') move(index + 1);
    else if (event.key === 'ArrowUp') move(index - 1);
    else if (event.key === 'Home') move(0);
    else if (event.key === 'End') move(flat.length - 1);
    else return;
    event.preventDefault();
  };

  return (
    <nav aria-label={ariaLabel} className="ui-sidenav">
      <div role="tablist" aria-orientation="vertical" className="ui-sidenav__list">
        {groups.map((group) => (
          <React.Fragment key={group.id}>
            <p className="ui-sidenav__group" role="presentation">{group.title}</p>
            {group.items.map((item) => {
              const index = flat.findIndex((f) => f.id === item.id);
              const isActive = item.id === active;
              return (
                <button
                  key={item.id}
                  ref={(el) => { refs.current[item.id] = el; }}
                  type="button"
                  role="tab"
                  aria-selected={isActive}
                  tabIndex={isActive ? 0 : -1}
                  className="ui-sidenav__item"
                  onClick={() => onSelect(item.id)}
                  onKeyDown={(event) => onKeyDown(event, index)}
                >
                  {item.label}
                </button>
              );
            })}
          </React.Fragment>
        ))}
      </div>
    </nav>
  );
}
