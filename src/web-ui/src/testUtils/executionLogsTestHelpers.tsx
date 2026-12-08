import React from 'react';
import { fireEvent, render, RenderResult, screen } from '@testing-library/react';
import { ExecutionLogsPage } from '../pages/ExecutionLogs';
import { getExecutionLogSettings, listStandardLogs } from '../services/executionLogsApi';

/**
 * Feature 228: the page opens on the "Standard" tab. The tests of the verbose grid open the "Verbose" tab first.
 * The standard log and the setting get default mocks, because the page reads them at the start.
 */
export const mockStandardApi = (verboseEnabled = true) => {
  (listStandardLogs as jest.Mock).mockResolvedValue({ items: [], nextCursor: null });
  (getExecutionLogSettings as jest.Mock).mockResolvedValue({ verboseEnabled, updatedAtUtc: null });
};

export const renderVerbose = (): RenderResult => {
  mockStandardApi();
  const result = render(<ExecutionLogsPage />);
  fireEvent.click(screen.getByRole('tab', { name: 'Verbose' }));
  return result;
};
