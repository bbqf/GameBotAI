import React from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { ConfigParameterRow } from '../ConfigParameterRow';
import type { ConfigurationParameter } from '../../services/config';

const param = (over: Partial<ConfigurationParameter>): ConfigurationParameter => ({
  name: 'GAMEBOT_PORT',
  source: 'NetworkFile',
  value: '9090',
  isSecret: false,
  ...over,
});

describe('ConfigParameterRow network rows', () => {
  it.each([['NetworkFile', 'Network file'], ['Configuration', 'Configuration'], ['Environment', 'Environment']] as const)(
    'shows %s as read-only with a lock',
    (source, text) => {
      render(<ConfigParameterRow param={param({ source })} onEdit={jest.fn()} />);

      expect(screen.getByText('9090')).toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Edit GAMEBOT_PORT' })).not.toBeInTheDocument();
      expect(screen.getByRole('img', { name: 'Read-only' })).toBeInTheDocument();
      expect(screen.getByText(text)).toBeInTheDocument();
    }
  );

  it('keeps the host and port rows read-only when the source is Default', () => {
    render(<ConfigParameterRow param={param({ name: 'GAMEBOT_BIND_HOST', source: 'Default', value: '127.0.0.1' })} onEdit={jest.fn()} />);

    expect(screen.queryByRole('button', { name: 'Edit GAMEBOT_BIND_HOST' })).not.toBeInTheDocument();
    expect(screen.getByRole('img', { name: 'Read-only' })).toBeInTheDocument();
    expect(screen.getByText('127.0.0.1')).toBeInTheDocument();
  });

  it('still lets the user edit another row with the Default source', () => {
    const onEdit = jest.fn();
    const row = param({ name: 'GAMEBOT_ADB_RETRIES', source: 'Default', value: 2 });
    render(<ConfigParameterRow param={row} onEdit={onEdit} />);

    fireEvent.click(screen.getByRole('button', { name: 'Edit GAMEBOT_ADB_RETRIES' }));
    expect(onEdit).toHaveBeenCalledWith(row);
  });

  it('masks a secret value', () => {
    render(<ConfigParameterRow param={param({ name: 'GAMEBOT_TOKEN', source: 'File', value: 'abc', isSecret: true })} onEdit={jest.fn()} />);

    expect(screen.getByText('••••')).toBeInTheDocument();
    expect(screen.queryByText('abc')).not.toBeInTheDocument();
  });
});
