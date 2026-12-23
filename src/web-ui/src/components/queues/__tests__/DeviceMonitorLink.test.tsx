import React from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import { DeviceMonitorLink } from '../DeviceMonitorLink';

const renderLink = () => {
  const onOpen = jest.fn();
  render(<DeviceMonitorLink value="emulator-5554" sessionId="s 1" queueId="q1" onOpen={onOpen} />);
  return { onOpen, link: screen.getByRole('link', { name: 'emulator-5554, open the monitor of this emulator' }) };
};

describe('DeviceMonitorLink (feature 239)', () => {
  it('has the address of the monitor of the session and the queue', () => {
    expect(renderLink().link).toHaveAttribute('href', '?area=monitoring&session=s+1&fromQueue=q1');
  });

  it('stays in the page on a normal click', () => {
    const { onOpen, link } = renderLink();

    const notPrevented = fireEvent.click(link);

    expect(onOpen).toHaveBeenCalledWith('s 1');
    expect(notPrevented).toBe(false);
  });

  it.each([{ ctrlKey: true }, { metaKey: true }, { shiftKey: true }, { button: 1 }])('leaves %j to the browser', (init) => {
    const { onOpen, link } = renderLink();

    fireEvent.click(link, init);

    expect(onOpen).not.toHaveBeenCalled();
  });
});
