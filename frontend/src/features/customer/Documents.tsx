import { useQuery } from '@tanstack/react-query';
import { Download } from 'lucide-react';
import { api } from '../../api/client';
import type { DocumentType, KycDocument } from '../../api/types';
import { useToast } from '../../components/Toast';
import { UploadButton } from '../../components/UploadButton';
import { Button, DocumentBadge, ErrorState, Loading, PageHeader } from '../../components/ui';
import { documentHint, documentLabel, fileSize, formatDate } from '../../lib/format';
import { saveFile } from '../../lib/files';

const types: DocumentType[] = ['IdentityProof', 'AddressProof', 'IncomeProof', 'Photograph'];

export function Documents() {
  const toast = useToast();
  const list = useQuery({ queryKey: ['documents'], queryFn: ({ signal }) => api.get<KycDocument[]>('/documents', signal) });
  return (
    <>
      <PageHeader title="Documents" lead="Upload each document once. We use it for every application. PDF, PNG or JPEG, up to 5 MB." />
      {list.isPending && <Loading rows={4} />}
      {list.isError && <ErrorState error={list.error} onRetry={() => list.refetch()} />}
      {list.data && (
        <section className="sheet">
          {types.map((type) => {
            const d = list.data.find((x) => x.type === type);
            return (
              <div className="doc" key={type}>
                <div>
                  <strong>{documentLabel[type]}</strong>
                  <div className="small muted">{d ? `${d.fileName}, ${fileSize(d.sizeBytes)}, uploaded ${formatDate(d.uploadedAt)}` : documentHint[type]}</div>
                  {d?.rejectionReason && <div className="small" style={{ color: 'var(--bad)' }}>{d.rejectionReason}</div>}
                </div>
                <div className="doc-actions">
                  <DocumentBadge status={d?.status ?? null} />
                  {d && <Button small variant="quiet" aria-label={`Download ${documentLabel[type].toLowerCase()}`} onClick={() => saveFile(`/documents/${d.id}/content`, d.fileName).catch(toast.error)}><Download size={15} aria-hidden="true" />Download</Button>}
                  <UploadButton type={type} replace={!!d && d.status !== 'Rejected'} />
                </div>
              </div>
            );
          })}
        </section>
      )}
    </>
  );
}
