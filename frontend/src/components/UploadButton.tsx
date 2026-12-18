import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Upload } from 'lucide-react';
import { useRef } from 'react';
import { api, ApiError } from '../api/client';
import type { DocumentType, KycDocument } from '../api/types';
import { documentLabel } from '../lib/format';
import { useToast } from './Toast';
import { Button } from './ui';

const MAX_BYTES = 5 * 1024 * 1024;

export function UploadButton({ type, replace }: { type: DocumentType; replace?: boolean }) {
  const input = useRef<HTMLInputElement>(null);
  const toast = useToast();
  const queryClient = useQueryClient();
  const upload = useMutation({
    mutationFn: (file: File) => {
      const form = new FormData();
      form.append('type', type);
      form.append('file', file);
      return api.upload<KycDocument>('/documents', form);
    },
    onSuccess: () => {
      toast.success(`${documentLabel[type]} uploaded`);
      queryClient.invalidateQueries({ queryKey: ['documents'] });
      queryClient.invalidateQueries({ queryKey: ['applications'] });
    },
    onError: toast.error,
  });

  return (
    <>
      <input ref={input} type="file" hidden accept=".pdf,.png,.jpg,.jpeg" data-testid={`file-${type}`}
        onChange={(e) => {
          const file = e.target.files?.[0];
          e.target.value = ''; // choosing the same file again must fire the event again
          if (!file) return;
          // A quick check for a fast answer. The server checks size and real content again.
          if (file.size > MAX_BYTES) toast.error(new ApiError(0, 'too_large', 'The file must be 5 MB or smaller.'));
          else upload.mutate(file);
        }} />
      <Button small variant={replace ? 'quiet' : 'secondary'} busy={upload.isPending} onClick={() => input.current?.click()}
        aria-label={`${replace ? 'Replace' : 'Upload'} ${documentLabel[type].toLowerCase()}`}>
        <Upload size={15} aria-hidden="true" />{replace ? 'Replace' : 'Upload'}
      </Button>
    </>
  );
}
