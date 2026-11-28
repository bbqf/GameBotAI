import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ImageDetailPage } from '../ImageDetailPage';
import { ApiError } from '../../../lib/api';
import { deleteImage, detectImage, getImageBlob, getImageMetadata, overwriteImage, uploadImage } from '../../../services/images';

jest.mock('../../../services/images');

const deleteImageMock = deleteImage as jest.MockedFunction<typeof deleteImage>;
const detectImageMock = detectImage as jest.MockedFunction<typeof detectImage>;
const getImageBlobMock = getImageBlob as jest.MockedFunction<typeof getImageBlob>;
const getImageMetadataMock = getImageMetadata as jest.MockedFunction<typeof getImageMetadata>;
const overwriteImageMock = overwriteImage as jest.MockedFunction<typeof overwriteImage>;
const uploadImageMock = uploadImage as jest.MockedFunction<typeof uploadImage>;

const pickFile = () => {
  const file = new File(['png'], 'n.png', { type: 'image/png' });
  fireEvent.change(screen.getByLabelText(/Upload \(PNG/), { target: { files: [file] } });
  return file;
};

describe('ImageDetailPage', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    (URL as any).createObjectURL = jest.fn(() => 'blob:mock');
    (URL as any).revokeObjectURL = jest.fn();
    getImageMetadataMock.mockResolvedValue({ id: 'gold', contentType: 'image/png', sizeBytes: 42, filename: 'gold.png', updatedAtUtc: '' });
    getImageBlobMock.mockResolvedValue(new Blob(['x'], { type: 'image/png' }));
  });

  it('shows the id as the title and the details rows', async () => {
    render(<ImageDetailPage imageId="gold" onBack={jest.fn()} />);
    expect(await screen.findByText('42 bytes')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'gold' })).toBeInTheDocument();
    expect(screen.getByTestId('selected-image-id')).toHaveTextContent('gold');
    expect(screen.getByText('image/png')).toBeInTheDocument();
    expect(screen.getByText('gold.png')).toBeInTheDocument();
    expect(screen.getByAltText('Preview of gold')).toBeInTheDocument();
    // The empty "Updated" value shows a dash.
    expect(screen.getByText('Updated').nextElementSibling).toHaveTextContent('—');
  });

  it('calls onBack from the back arrow', async () => {
    const onBack = jest.fn();
    render(<ImageDetailPage imageId="gold" onBack={onBack} />);
    await screen.findByText('42 bytes');
    fireEvent.click(screen.getByRole('button', { name: 'Back' }));
    expect(onBack).toHaveBeenCalled();
  });

  it('shows the not-found text', async () => {
    getImageMetadataMock.mockRejectedValue(new ApiError(404, 'missing'));
    render(<ImageDetailPage imageId="gold" />);
    expect(await screen.findByText(/Image not found/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Run detect' })).toBeDisabled();
  });

  it('uploads a new file and shows the message', async () => {
    uploadImageMock.mockResolvedValue(undefined as any);
    const onUploaded = jest.fn();
    render(<ImageDetailPage imageId="gold" onUploaded={onUploaded} />);
    await screen.findByText('42 bytes');
    const file = pickFile();
    fireEvent.click(screen.getByRole('button', { name: 'Upload new' }));
    await waitFor(() => expect(uploadImageMock).toHaveBeenCalledWith('gold', file));
    expect(await screen.findByText('Image uploaded.')).toBeInTheDocument();
    expect(onUploaded).toHaveBeenCalledWith('gold');
  });

  it('overwrites with a file and shows the message', async () => {
    overwriteImageMock.mockResolvedValue(undefined as any);
    render(<ImageDetailPage imageId="gold" />);
    await screen.findByText('42 bytes');
    const file = pickFile();
    fireEvent.click(screen.getByRole('button', { name: 'Overwrite' }));
    await waitFor(() => expect(overwriteImageMock).toHaveBeenCalledWith('gold', file));
    expect(await screen.findByText('Image overwritten.')).toBeInTheDocument();
  });

  it('runs detect and shows the results', async () => {
    detectImageMock.mockResolvedValue({ limitsHit: false, matches: [{ templateId: 'gold', score: 0.9, x: 0.1, y: 0.2, width: 0.3, height: 0.4, overlap: 0 }] });
    render(<ImageDetailPage imageId="gold" />);
    await screen.findByText('42 bytes');
    fireEvent.click(screen.getByRole('button', { name: 'Run detect' }));
    expect(await screen.findByRole('table', { name: 'Detection results' })).toBeInTheDocument();
    expect(detectImageMock).toHaveBeenCalledWith('gold', { threshold: 0.86, maxResults: 1, overlap: 0.1 });
    expect(screen.getByText('Detection completed.')).toBeInTheDocument();
  });

  it('shows the detect error', async () => {
    detectImageMock.mockRejectedValue(new Error('Detect failed badly'));
    render(<ImageDetailPage imageId="gold" />);
    await screen.findByText('42 bytes');
    fireEvent.click(screen.getByRole('button', { name: 'Run detect' }));
    expect(await screen.findByText('Detect failed badly')).toBeInTheDocument();
  });

  it('Delete asks with the shared dialog and does not call window.confirm', async () => {
    const confirmSpy = jest.spyOn(window, 'confirm');
    deleteImageMock.mockResolvedValue(undefined);
    const onDeleted = jest.fn();
    render(<ImageDetailPage imageId="gold" onDeleted={onDeleted} />);
    await screen.findByText('42 bytes');
    fireEvent.click(screen.getByRole('button', { name: 'Delete' }));
    const dialog = screen.getByRole('dialog', { name: 'Delete image gold?' });
    expect(deleteImageMock).not.toHaveBeenCalled();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete' }));
    await waitFor(() => expect(deleteImageMock).toHaveBeenCalledWith('gold'));
    await waitFor(() => expect(onDeleted).toHaveBeenCalled());
    expect(confirmSpy).not.toHaveBeenCalled();
    confirmSpy.mockRestore();
  });

  it('Cancel in the delete dialog does not delete', async () => {
    render(<ImageDetailPage imageId="gold" />);
    await screen.findByText('42 bytes');
    fireEvent.click(screen.getByRole('button', { name: 'Delete' }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(deleteImageMock).not.toHaveBeenCalled();
  });

  it('shows a delete error', async () => {
    deleteImageMock.mockRejectedValue(new Error('Delete failed'));
    render(<ImageDetailPage imageId="gold" />);
    await screen.findByText('42 bytes');
    fireEvent.click(screen.getByRole('button', { name: 'Delete' }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Delete' }));
    expect(await screen.findByText('Delete failed')).toBeInTheDocument();
  });
});
