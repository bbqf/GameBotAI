import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ImagesListPage } from '../ImagesListPage';
import { deleteImage, getImageBlob, getImageMetadata, listImages, uploadImage } from '../../../services/images';

jest.mock('../../../services/images');
jest.mock('../../../components/images/EmulatorCaptureCropper', () => ({ EmulatorCaptureCropper: () => <div>Capture panel</div> }));

const listImagesMock = listImages as jest.MockedFunction<typeof listImages>;
const deleteImageMock = deleteImage as jest.MockedFunction<typeof deleteImage>;
const uploadImageMock = uploadImage as jest.MockedFunction<typeof uploadImage>;
const getImageBlobMock = getImageBlob as jest.MockedFunction<typeof getImageBlob>;
const getImageMetadataMock = getImageMetadata as jest.MockedFunction<typeof getImageMetadata>;

const rowIds = () => within(screen.getByRole('table', { name: 'Images table' })).getAllByTestId(/^image-row-/).map((r) => r.getAttribute('data-testid'));

describe('ImagesListPage', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    (URL as any).createObjectURL = jest.fn(() => 'blob:mock');
    (URL as any).revokeObjectURL = jest.fn();
    listImagesMock.mockResolvedValue(['zeta', 'Alpha', 'gold-coin', 'beta']);
    getImageBlobMock.mockResolvedValue(new Blob(['x'], { type: 'image/png' }));
    getImageMetadataMock.mockResolvedValue({ id: 'Alpha', contentType: 'image/png', sizeBytes: 12, filename: 'a.png', updatedAtUtc: '' });
  });

  it('shows the header actions and the sorted ids with no case difference', async () => {
    render(<ImagesListPage />);
    expect(await screen.findByTestId('image-row-Alpha')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Images' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Refresh' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Upload image' })).toBeInTheDocument();
    expect(rowIds()).toEqual(['image-row-Alpha', 'image-row-beta', 'image-row-gold-coin', 'image-row-zeta']);
  });

  it('filters by id with no case difference', async () => {
    render(<ImagesListPage />);
    await screen.findByTestId('image-row-Alpha');
    fireEvent.change(screen.getByLabelText('Filter by ID'), { target: { value: 'GOLD' } });
    expect(rowIds()).toEqual(['image-row-gold-coin']);
  });

  it('shows "No images." when the filter has no match', async () => {
    render(<ImagesListPage />);
    await screen.findByTestId('image-row-Alpha');
    fireEvent.change(screen.getByLabelText('Filter by ID'), { target: { value: 'nothing' } });
    expect(screen.getByText('No images.')).toBeInTheDocument();
  });

  it('shows a thumbnail or placeholder in each row', async () => {
    render(<ImagesListPage />);
    await screen.findByTestId('image-row-Alpha');
    const table = screen.getByRole('table', { name: 'Images table' });
    expect(table.querySelectorAll('.ui-thumb')).toHaveLength(4);
    await waitFor(() => expect(table.querySelectorAll('img.ui-thumb')).toHaveLength(4));
  });

  it('shows the error with Try again', async () => {
    listImagesMock.mockRejectedValueOnce(new Error('Server down'));
    render(<ImagesListPage />);
    expect(await screen.findByText('Server down')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByTestId('image-row-Alpha')).toBeInTheDocument();
  });

  it('opens the detail with a row click', async () => {
    render(<ImagesListPage />);
    fireEvent.click(await screen.findByTestId('image-row-Alpha'));
    expect(await screen.findByRole('heading', { name: 'Alpha' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Back' }));
    expect(await screen.findByRole('heading', { name: 'Images' })).toBeInTheDocument();
  });

  it('opens the detail with the Open button', async () => {
    render(<ImagesListPage />);
    await screen.findByTestId('image-row-beta');
    fireEvent.click(screen.getByRole('button', { name: 'Open beta' }));
    expect(await screen.findByRole('heading', { name: 'beta' })).toBeInTheDocument();
  });

  it('asks, deletes, reloads, and shows the message from the row menu', async () => {
    deleteImageMock.mockResolvedValue(undefined);
    render(<ImagesListPage />);
    await screen.findByTestId('image-row-beta');
    fireEvent.click(screen.getByRole('button', { name: 'More actions for beta' }));
    fireEvent.click(await screen.findByRole('menuitem', { name: /Delete/ }));
    const dialog = screen.getByRole('dialog', { name: 'Delete image beta?' });
    expect(dialog).toHaveTextContent('You cannot undo this.');
    listImagesMock.mockResolvedValue(['zeta', 'Alpha', 'gold-coin']);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));
    await waitFor(() => expect(deleteImageMock).toHaveBeenCalledWith('beta'));
    expect(await screen.findByText('Image deleted.')).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByTestId('image-row-beta')).not.toBeInTheDocument());
  });

  it('shows a delete error in the message area', async () => {
    deleteImageMock.mockRejectedValue(new Error('Cannot delete'));
    render(<ImagesListPage />);
    await screen.findByTestId('image-row-beta');
    fireEvent.click(screen.getByRole('button', { name: 'More actions for beta' }));
    fireEvent.click(await screen.findByRole('menuitem', { name: /Delete/ }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Delete' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Cannot delete');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('opens the New image page and Cancel returns to the list', async () => {
    render(<ImagesListPage />);
    await screen.findByTestId('image-row-Alpha');
    fireEvent.click(screen.getByRole('button', { name: 'Upload image' }));
    expect(screen.getByRole('heading', { name: 'New image' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Upload a file' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Capture from emulator' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.getByRole('heading', { name: 'Images' })).toBeInTheDocument();
  });

  it('the back arrow of the New image page returns to the list', async () => {
    render(<ImagesListPage />);
    await screen.findByTestId('image-row-Alpha');
    fireEvent.click(screen.getByRole('button', { name: 'Upload image' }));
    fireEvent.click(screen.getByRole('button', { name: 'Back' }));
    expect(screen.getByRole('heading', { name: 'Images' })).toBeInTheDocument();
  });

  it('upload with no id shows the id error and makes no call', async () => {
    render(<ImagesListPage />);
    await screen.findByTestId('image-row-Alpha');
    fireEvent.click(screen.getByRole('button', { name: 'Upload image' }));
    fireEvent.click(screen.getByRole('button', { name: 'Upload' }));
    expect(screen.getByText('Enter an image ID.')).toBeInTheDocument();
    expect(screen.getByLabelText(/Image ID/)).toHaveAttribute('aria-invalid', 'true');
    expect(uploadImageMock).not.toHaveBeenCalled();
  });

  it('upload with no file shows the file error and makes no call', async () => {
    render(<ImagesListPage />);
    await screen.findByTestId('image-row-Alpha');
    fireEvent.click(screen.getByRole('button', { name: 'Upload image' }));
    fireEvent.change(screen.getByLabelText(/Image ID/), { target: { value: 'new-one' } });
    fireEvent.click(screen.getByRole('button', { name: 'Upload' }));
    expect(screen.getByText('Select a file.')).toBeInTheDocument();
    expect(uploadImageMock).not.toHaveBeenCalled();
  });

  it('a successful upload opens the detail with the message', async () => {
    uploadImageMock.mockResolvedValue(undefined as any);
    getImageMetadataMock.mockResolvedValue({ id: 'new-one', contentType: 'image/png', sizeBytes: 3 });
    render(<ImagesListPage />);
    await screen.findByTestId('image-row-Alpha');
    fireEvent.click(screen.getByRole('button', { name: 'Upload image' }));
    fireEvent.change(screen.getByLabelText(/Image ID/), { target: { value: ' new-one ' } });
    const file = new File(['png'], 'n.png', { type: 'image/png' });
    fireEvent.change(screen.getByLabelText(/File \(PNG/), { target: { files: [file] } });
    fireEvent.click(screen.getByRole('button', { name: 'Upload' }));
    await waitFor(() => expect(uploadImageMock).toHaveBeenCalledWith('new-one', file));
    expect(await screen.findByRole('heading', { name: 'new-one' })).toBeInTheDocument();
    expect(await screen.findByText('Image uploaded.')).toBeInTheDocument();
  });
});
