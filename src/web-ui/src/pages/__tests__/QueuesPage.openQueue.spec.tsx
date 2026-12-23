import React from 'react';
import { render, screen } from '@testing-library/react';
import { QueuesPage } from '../QueuesPage';
import * as queuesApi from '../../services/queues';
import * as sequencesApi from '../../services/sequences';

jest.mock('../../services/queues');
jest.mock('../../services/sequences');
jest.mock('../../services/games');

/** Feature 239: the back arrow of the Monitor page opens the Queues page with a queue. */
describe('QueuesPage openQueueId', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    (queuesApi.listQueues as jest.Mock).mockResolvedValue([]);
    (sequencesApi.listSequences as jest.Mock).mockResolvedValue([]);
  });

  it('shows the list with an error when the queue does not exist', async () => {
    (queuesApi.getQueue as jest.Mock).mockRejectedValue(new Error('Queue not found'));

    render(<QueuesPage openQueueId="gone" />);

    expect(await screen.findByText('Queue not found')).toHaveAttribute('role', 'alert');
    expect(queuesApi.getQueue).toHaveBeenCalledTimes(1);
  });
});
