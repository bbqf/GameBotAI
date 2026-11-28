import React, { useState } from 'react';
import { uploadImage } from '../../services/images';
import { EmulatorCaptureCropper } from '../../components/images/EmulatorCaptureCropper';
import { FormSection } from '../../components/unified/FormLayout';
import { FormError } from '../../components/Form';
import { Button, FooterBar, PageHeader } from '../../components/ui';

type NewImagePageProps = {
  onCancel: () => void;
  onUploaded: (id: string) => void;
};

export const NewImagePage: React.FC<NewImagePageProps> = ({ onCancel, onUploaded }) => {
  const [id, setId] = useState('');
  const [file, setFile] = useState<File | null>(null);
  const [errors, setErrors] = useState<{ id?: string; file?: string; form?: string }>({});
  const [submitting, setSubmitting] = useState(false);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    const next: { id?: string; file?: string } = {};
    if (!id.trim()) next.id = 'Enter an image ID.';
    if (!file) next.file = 'Select a file.';
    if (next.id || next.file) {
      setErrors(next);
      return;
    }
    setSubmitting(true);
    setErrors({});
    try {
      await uploadImage(id.trim(), file as File);
      onUploaded(id.trim());
    } catch (err: any) {
      setErrors({ form: err?.message || 'Upload failed' });
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <>
      <PageHeader onBack={onCancel} title="New image" />
      <div className="ui-form">
        <form aria-label="Upload image form" onSubmit={(e) => void submit(e)} noValidate>
          <FormSection title="Upload a file" id="new-image-upload">
            <div className="field">
              <label htmlFor="create-image-id">Image ID *</label>
              <input
                id="create-image-id"
                value={id}
                onChange={(e) => { setId(e.target.value); setErrors({}); }}
                placeholder="enter image id"
                aria-invalid={Boolean(errors.id)}
                aria-describedby={errors.id ? 'create-image-id-error' : undefined}
                disabled={submitting}
              />
              {errors.id && <div id="create-image-id-error" className="field-error" role="alert">{errors.id}</div>}
            </div>
            <div className="field">
              <label htmlFor="create-image-file">File (PNG/JPEG, max. 10 MB) *</label>
              <input
                id="create-image-file"
                type="file"
                accept="image/png,image/jpeg"
                onChange={(e) => { setFile(e.target.files?.[0] ?? null); setErrors({}); }}
                aria-invalid={Boolean(errors.file)}
                aria-describedby={errors.file ? 'create-image-file-error' : undefined}
                disabled={submitting}
              />
              {errors.file && <div id="create-image-file-error" className="field-error" role="alert">{errors.file}</div>}
            </div>
          </FormSection>
          <FormSection title="Capture from emulator" id="new-image-capture">
            <EmulatorCaptureCropper />
          </FormSection>
          <FormError message={errors.form} />
          <FooterBar
            right={(
              <>
                <Button variant="secondary" onClick={onCancel} disabled={submitting}>Cancel</Button>
                <Button variant="primary" type="submit" icon="upload" disabled={submitting}>Upload</Button>
              </>
            )}
          />
        </form>
      </div>
    </>
  );
};
