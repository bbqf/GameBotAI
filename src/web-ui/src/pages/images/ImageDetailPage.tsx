import React, { useEffect, useMemo, useState } from 'react';
import { ApiError } from '../../lib/api';
import { Button, ConfirmDialog, PageHeader } from '../../components/ui';
import { deleteImage, detectImage, getImageBlob, getImageMetadata, overwriteImage, uploadImage, ImageMetadata, DetectMatch, DetectResponse } from '../../services/images';

const MAX_SIZE_LABEL = '10 MB';
const DEFAULT_THRESHOLD = 0.86;
const DEFAULT_OVERLAP = 0.1;
const DEFAULT_MAX_RESULTS = 1;

export type ImageDetailProps = {
  imageId: string;
  onDeleted?: () => void;
  onUploaded?: (id: string) => void;
  onBack?: () => void;
  /** A message to show when the page opens, for example after an upload. */
  initialMessage?: string;
};

export const ImageDetailPage: React.FC<ImageDetailProps> = ({ imageId, onDeleted, onUploaded, onBack, initialMessage }) => {
  const [meta, setMeta] = useState<ImageMetadata | null>(null);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [uploading, setUploading] = useState(false);
  const [file, setFile] = useState<File | null>(null);
  const [message, setMessage] = useState<string | null>(initialMessage ?? null);
  const [notFound, setNotFound] = useState(false);
  const [detectThreshold, setDetectThreshold] = useState(DEFAULT_THRESHOLD);
  const [detectOverlap, setDetectOverlap] = useState(DEFAULT_OVERLAP);
  const [detectMaxResults, setDetectMaxResults] = useState(DEFAULT_MAX_RESULTS);
  const [detecting, setDetecting] = useState(false);
  const [detectError, setDetectError] = useState<string | null>(null);
  const [detectResult, setDetectResult] = useState<DetectResponse | null>(null);
  const [confirmDeleteOpen, setConfirmDeleteOpen] = useState(false);
  const [deleting, setDeleting] = useState(false);

  const id = useMemo(() => imageId.trim(), [imageId]);

  const load = async (keepMessage = false) => {
    if (!id) return;
    setLoading(true);
    setError(null);
    setNotFound(false);
    if (!keepMessage) setMessage(null);
    try {
      const m = await getImageMetadata(id);
      setMeta(m);
      const blob = await getImageBlob(id);
      const url = URL.createObjectURL(blob);
      setPreviewUrl((prev) => {
        if (prev) URL.revokeObjectURL(prev);
        return url;
      });
    } catch (e: any) {
      if (e instanceof ApiError && e.status === 404) {
        setNotFound(true);
        setMeta(null);
        setPreviewUrl(null);
      } else {
        setError(e?.message ?? 'Failed to load image');
      }
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    void load(true);
    return () => {
      if (previewUrl) URL.revokeObjectURL(previewUrl);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id]);

  useEffect(() => {
    setDetectResult(null);
    setDetectError(null);
  }, [id]);

  const handleFileChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const f = e.target.files?.[0];
    setFile(f ?? null);
    setMessage(null);
  };

  const handleUpload = async (mode: 'create' | 'overwrite') => {
    if (!file) {
      setError('Choose a file to upload');
      return;
    }
    setUploading(true);
    setError(null);
    setMessage(null);
    try {
      if (mode === 'create') {
        await uploadImage(id, file);
        setMessage('Image uploaded.');
      } else {
        await overwriteImage(id, file);
        setMessage('Image overwritten.');
      }
      onUploaded?.(id);
      await load(true);
    } catch (e: any) {
      if (e instanceof ApiError) {
        setError(e.message || 'Upload failed');
      } else {
        setError(e?.message ?? 'Upload failed');
      }
    } finally {
      setUploading(false);
    }
  };

  const handleDelete = async () => {
    setError(null);
    setMessage(null);
    setDeleting(true);
    try {
      await deleteImage(id);
      setConfirmDeleteOpen(false);
      setMessage('Image deleted.');
      setMeta(null);
      setPreviewUrl(null);
      onDeleted?.();
    } catch (e: any) {
      setConfirmDeleteOpen(false);
      setError(e?.message ?? 'Failed to delete image');
    } finally {
      setDeleting(false);
    }
  };

  const handleDetect = async () => {
    setDetecting(true);
    setDetectError(null);
    setMessage(null);
    try {
      const resp = await detectImage(id, { threshold: detectThreshold, maxResults: detectMaxResults, overlap: detectOverlap });
      setDetectResult(resp);
      if (resp.limitsHit) {
        setMessage('Detection reached max results; more matches may exist.');
      } else {
        setMessage('Detection completed.');
      }
    } catch (e: any) {
      const msg = e instanceof ApiError ? e.message : e?.message ?? 'Detection failed';
      setDetectError(msg);
      setDetectResult(null);
    } finally {
      setDetecting(false);
    }
  };

  if (!id) return null;

  return (
    <section className="image-detail" aria-label="Image detail section">
      <PageHeader
        onBack={onBack}
        title={id}
        actions={(
          <Button variant="danger-outline" icon="delete" onClick={() => setConfirmDeleteOpen(true)} disabled={uploading}>Delete</Button>
        )}
      />
      <div className="ui-message-area">
        {loading && <div role="status">Loading…</div>}
        {notFound && <div role="alert">Image not found. Select another ID or upload to create it.</div>}
        {error && <div className="form-error" role="alert">{error}</div>}
        {message && <div className="form-hint" role="status">{message}</div>}
      </div>

      <div className="ui-detail-grid">
        <div className="ui-detail-grid__main">
          <section className="ui-card-block" aria-label="Preview">
            <h3>Preview</h3>
            {previewUrl
              ? <img className="image-detail__preview" src={previewUrl} alt={`Preview of ${id}`} />
              : <span className="ui-muted">No preview.</span>}
          </section>
          <section className="ui-card-block" aria-label="Details">
            <h3>Details</h3>
            <dl className="ui-kv">
              <div className="ui-kv__row"><dt className="ui-kv__label">ID</dt><dd className="ui-kv__value" data-testid="selected-image-id">{id}</dd></div>
              <div className="ui-kv__row"><dt className="ui-kv__label">Content type</dt><dd className="ui-kv__value">{meta?.contentType || '—'}</dd></div>
              <div className="ui-kv__row"><dt className="ui-kv__label">Size</dt><dd className="ui-kv__value">{meta ? `${meta.sizeBytes} bytes` : '—'}</dd></div>
              <div className="ui-kv__row"><dt className="ui-kv__label">File name</dt><dd className="ui-kv__value">{meta?.filename || '—'}</dd></div>
              <div className="ui-kv__row"><dt className="ui-kv__label">Updated</dt><dd className="ui-kv__value">{meta?.updatedAtUtc || '—'}</dd></div>
            </dl>
          </section>
        </div>

        <div className="ui-detail-side">
          <section className="ui-card-block" aria-label="Replace image">
            <h3>Replace image</h3>
            <div className="field">
              <label htmlFor="image-file">Upload (PNG/JPEG, ≤ {MAX_SIZE_LABEL})</label>
              <input id="image-file" type="file" accept="image/png,image/jpeg" onChange={handleFileChange} />
            </div>
            <div className="ui-capture-actions">
              <Button disabled={uploading || !file} onClick={() => void handleUpload('create')}>Upload new</Button>
              <Button disabled={uploading || !file} onClick={() => void handleUpload('overwrite')}>Overwrite</Button>
            </div>
          </section>

          <section className="ui-card-block image-detect" aria-label="Detect">
            <h3>Detect</h3>
            <p className="form-hint">Run detection against the current screen using this image.</p>
            <div className="field">
              <label htmlFor="detect-max-results">Max results</label>
              <input
                id="detect-max-results"
                type="number"
                min={1}
                max={100}
                value={detectMaxResults}
                onChange={(e) => setDetectMaxResults(Math.max(1, Math.min(100, Number(e.target.value) || DEFAULT_MAX_RESULTS)))}
              />
            </div>
            <div className="field">
              <label htmlFor="detect-threshold">Threshold</label>
              <input
                id="detect-threshold"
                type="number"
                step="0.01"
                min={0}
                max={1}
                value={detectThreshold}
                onChange={(e) => setDetectThreshold(Math.min(1, Math.max(0, Number(e.target.value) || DEFAULT_THRESHOLD)))}
              />
            </div>
            <div className="field">
              <label htmlFor="detect-overlap">Overlap</label>
              <input
                id="detect-overlap"
                type="number"
                step="0.01"
                min={0}
                max={1}
                value={detectOverlap}
                onChange={(e) => setDetectOverlap(Math.min(1, Math.max(0, Number(e.target.value) || DEFAULT_OVERLAP)))}
              />
            </div>
            <Button variant="primary" disabled={detecting || loading || notFound} onClick={() => void handleDetect()}>Run detect</Button>
            {detectError && <div className="form-error" role="alert">{detectError}</div>}
            {detectResult && (
              <div className="detect-results">
                {detectResult.limitsHit && <div className="form-hint">Max results reached; more matches may exist.</div>}
                {detectResult.matches.length === 0 && <div>No matches found.</div>}
                {detectResult.matches.length > 0 && (
                  <table aria-label="Detection results">
                    <thead>
                      <tr>
                        <th>Template ID</th>
                        <th>Score</th>
                        <th>X</th>
                        <th>Y</th>
                        <th>Width</th>
                        <th>Height</th>
                        <th>Overlap</th>
                      </tr>
                    </thead>
                    <tbody>
                      {detectResult.matches.map((m: DetectMatch, idx: number) => (
                        <tr key={`${m.templateId}-${idx}`}>
                          <td>{m.templateId}</td>
                          <td>{m.score.toFixed(2)}</td>
                          <td>{m.x.toFixed(2)}</td>
                          <td>{m.y.toFixed(2)}</td>
                          <td>{m.width.toFixed(2)}</td>
                          <td>{m.height.toFixed(2)}</td>
                          <td>{m.overlap.toFixed(2)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
              </div>
            )}
          </section>
        </div>
      </div>

      <ConfirmDialog
        open={confirmDeleteOpen}
        title={`Delete image ${id}?`}
        message="You cannot undo this."
        confirmText="Delete"
        danger
        busy={deleting}
        onConfirm={() => void handleDelete()}
        onCancel={() => setConfirmDeleteOpen(false)}
      />
    </section>
  );
};
