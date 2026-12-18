import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { AlertTriangle, CheckCircle2, Eye } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useParams } from 'react-router-dom';
import { api, ApiError } from '../../api/client';
import type { KycDocument, ReviewDetail } from '../../api/types';
import { useUser } from '../../auth/AuthContext';
import { Certificate, Timeline } from '../../components/Application';
import { useToast } from '../../components/Toast';
import { ApplicationBadge, Button, DocumentBadge, ErrorState, Field, FormError, Loading, Modal, PageHeader } from '../../components/ui';
import { documentLabel, formatDate, humanize, money } from '../../lib/format';
import { saveFile } from '../../lib/files';

type Dialog = { kind: 'approve' | 'reject' | 'request-info' } | { kind: 'view' | 'reject-document'; document: KycDocument };

export default function ReviewPage() {
  const { id } = useParams();
  const user = useUser();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [dialog, setDialog] = useState<Dialog | null>(null);
  const key = ['review', 'detail', id];
  const query = useQuery({ queryKey: key, queryFn: ({ signal }) => api.get<ReviewDetail>(`/review/applications/${id}`, signal) });

  const refresh = () => queryClient.invalidateQueries({ queryKey: ['review'] });
  const saved = (message: string) => (updated: ReviewDetail) => {
    queryClient.setQueryData(key, updated);
    refresh();
    setDialog(null);
    toast.success(message);
  };
  const assign = useMutation({ mutationFn: () => api.post<ReviewDetail>(`/review/applications/${id}/assign`), onSuccess: saved('Assigned to you'), onError: toast.error });
  const verify = useMutation({
    mutationFn: (documentId: string) => api.post(`/review/documents/${documentId}/verify`),
    onSuccess: () => toast.success('Document verified'), onError: toast.error, onSettled: refresh,
  });

  if (query.isPending) return <Loading />;
  if (query.isError) return <ErrorState error={query.error} onRetry={() => query.refetch()} />;
  const { application: a, customer: c, customerEmail, assignedOfficerId, assignedOfficerName, eligibilityProblems } = query.data;
  const inReview = a.status === 'UnderReview';
  const mine = inReview && assignedOfficerId === user.id;
  const allVerified = a.requiredDocuments.every((d) => d.document?.status === 'Verified');
  const decided = ['Approved', 'Rejected', 'Withdrawn'].includes(a.status);

  return (
    <>
      <PageHeader title={a.productName}
        lead={<span className="row"><ApplicationBadge status={a.status} />{assignedOfficerName && <span>Officer: {assignedOfficerName}</span>}</span>}
        actions={
          <>
            {(a.status === 'Submitted' || (inReview && !mine)) && <Button busy={assign.isPending} onClick={() => assign.mutate()}>{inReview ? 'Take over review' : 'Start review'}</Button>}
            {mine && <Button variant="secondary" onClick={() => setDialog({ kind: 'request-info' })}>Ask customer</Button>}
            {mine && <Button variant="danger" onClick={() => setDialog({ kind: 'reject' })}>Reject</Button>}
            {mine && <Button disabled={!allVerified} onClick={() => setDialog({ kind: 'approve' })}>Approve</Button>}
          </>
        } />
      <div className="split">
        <div className="stack">
          <Certificate application={a} />
          {!decided && (eligibilityProblems.length > 0
            ? <div className="notice notice-warn"><AlertTriangle size={18} aria-hidden="true" /><div><strong>Eligibility</strong>{eligibilityProblems.map((p) => <p key={p}>{p}</p>)}</div></div>
            : <p className="notice notice-good"><CheckCircle2 size={18} aria-hidden="true" />Age and income meet the product conditions.</p>)}
          <section className="sheet">
            <h2>Required documents</h2>
            {a.requiredDocuments.map(({ type, document: d }) => (
              <div className="doc" key={type}>
                <div>
                  <strong>{documentLabel[type]}</strong>
                  <div className="small muted">{d ? `${d.fileName}, uploaded ${formatDate(d.uploadedAt)}` : 'Not uploaded'}</div>
                  {d?.rejectionReason && <div className="small" style={{ color: 'var(--bad)' }}>{d.rejectionReason}</div>}
                </div>
                <div className="doc-actions">
                  <DocumentBadge status={d?.status ?? null} />
                  {d && <Button small variant="quiet" aria-label={`View ${documentLabel[type].toLowerCase()}`} onClick={() => setDialog({ kind: 'view', document: d })}><Eye size={15} aria-hidden="true" />View</Button>}
                  {d?.status === 'Pending' && !decided && (
                    <>
                      <Button small variant="secondary" aria-label={`Verify ${documentLabel[type].toLowerCase()}`} busy={verify.isPending && verify.variables === d.id} onClick={() => verify.mutate(d.id)}>Verify</Button>
                      <Button small variant="quiet" aria-label={`Reject ${documentLabel[type].toLowerCase()}`} onClick={() => setDialog({ kind: 'reject-document', document: d })}>Reject</Button>
                    </>
                  )}
                </div>
              </div>
            ))}
            {mine && !allVerified && <p className="small muted" style={{ marginTop: 16 }}>Approval is possible once every document is verified.</p>}
          </section>
          <section className="sheet">
            <h2>Customer</h2>
            <dl className="facts">
              <div><dt>Name</dt><dd>{c.fullName}</dd></div>
              <div><dt>Date of birth</dt><dd>{formatDate(c.dateOfBirth)}</dd></div>
              <div><dt>PAN</dt><dd className="mono">{c.maskedTaxId}</dd></div>
              <div><dt>Mobile</dt><dd className="mono">{c.phoneNumber}</dd></div>
              <div><dt>Email</dt><dd>{customerEmail}</dd></div>
              <div><dt>Employment</dt><dd>{humanize(c.employmentType)}</dd></div>
              <div><dt>Annual income</dt><dd>{money(c.annualIncome)}</dd></div>
              <div><dt>Risk appetite</dt><dd>{c.riskAppetite}</dd></div>
              <div><dt>Address</dt><dd>{c.addressLine}, {c.city}, {c.state} {c.postalCode}</dd></div>
            </dl>
          </section>
        </div>
        <aside className="sheet"><h2>History</h2><Timeline entries={a.timeline} /></aside>
      </div>
      {dialog?.kind === 'view' && <DocumentViewer document={dialog.document} onClose={() => setDialog(null)} />}
      {dialog?.kind === 'reject-document' && (
        <ReasonDialog title={`Reject ${documentLabel[dialog.document.type].toLowerCase()}`} label="What is wrong with it? The customer will see this." action="Reject document" danger
          submit={(reason) => api.post(`/review/documents/${dialog.document.id}/reject`, { reason })}
          onDone={() => { refresh(); setDialog(null); toast.success('Document rejected'); }} onClose={() => setDialog(null)} />
      )}
      {dialog?.kind === 'reject' && (
        <ReasonDialog title="Reject application" label="Reason. The customer will see this." action="Reject application" danger
          submit={(reason) => api.post<ReviewDetail>(`/review/applications/${id}/reject`, { rowVersion: a.rowVersion, reason })}
          onDone={(r) => saved('Application rejected')(r as ReviewDetail)} onClose={() => setDialog(null)} onStale={refresh} />
      )}
      {dialog?.kind === 'request-info' && (
        <ReasonDialog title="Ask the customer" label="What do you need? The customer will see this." action="Send request"
          submit={(reason) => api.post<ReviewDetail>(`/review/applications/${id}/request-info`, { rowVersion: a.rowVersion, reason })}
          onDone={(r) => saved('Request sent')(r as ReviewDetail)} onClose={() => setDialog(null)} onStale={refresh} />
      )}
      {dialog?.kind === 'approve' && (
        <ReasonDialog title="Approve application" label="Note for the record (optional). The customer will see this." action="Approve application" optional
          submit={(note) => api.post<ReviewDetail>(`/review/applications/${id}/approve`, { rowVersion: a.rowVersion, note: note || null })}
          onDone={(r) => saved('Application approved')(r as ReviewDetail)} onClose={() => setDialog(null)} onStale={refresh} />
      )}
    </>
  );
}

function ReasonDialog({ title, label, action, danger, optional, submit, onDone, onClose, onStale }: {
  title: string; label: string; action: string; danger?: boolean; optional?: boolean;
  submit: (text: string) => Promise<unknown>; onDone: (result: unknown) => void; onClose: () => void; onStale?: () => void;
}) {
  const { register, handleSubmit, formState: { errors } } = useForm({ defaultValues: { text: '' } });
  const run = useMutation({
    mutationFn: (text: string) => submit(text),
    onSuccess: onDone,
    // Somebody else changed it: load the new state behind the dialog.
    onError: (e) => { if (e instanceof ApiError && e.status === 409) onStale?.(); },
  });
  return (
    <Modal title={title} onClose={onClose}>
      <form className="stack" noValidate onSubmit={handleSubmit((f) => run.mutate(f.text.trim()))}>
        <FormError error={run.error} />
        <Field label={label} error={errors.text?.message}>
          {(p) => <textarea {...p} {...register('text', {
            validate: (v) => (optional && !v.trim()) || v.trim().length >= 5 || 'Write at least 5 characters.',
            maxLength: { value: 500, message: 'Use at most 500 characters.' },
          })} />}
        </Field>
        <div className="row"><Button type="submit" variant={danger ? 'danger' : 'primary'} busy={run.isPending}>{action}</Button><Button variant="secondary" onClick={onClose}>Cancel</Button></div>
      </form>
    </Modal>
  );
}

function DocumentViewer({ document: d, onClose }: { document: KycDocument; onClose: () => void }) {
  const toast = useToast();
  const path = `/review/documents/${d.id}/content`;
  const isImage = d.contentType.startsWith('image/');
  const [url, setUrl] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);

  useEffect(() => {
    if (!isImage) return;
    let created: string | null = null;
    let cancelled = false;
    api.blob(path).then((blob) => {
      if (cancelled) return;
      created = URL.createObjectURL(blob);
      setUrl(created);
    }).catch(setError);
    return () => { cancelled = true; if (created) URL.revokeObjectURL(created); };
  }, [path, isImage]);

  return (
    <Modal title={documentLabel[d.type]} onClose={onClose} wide>
      <FormError error={error} />
      {isImage ? (url ? <img src={url} alt={`Uploaded ${documentLabel[d.type].toLowerCase()}`} /> : !error && <Loading rows={1} />)
        : <p>PDF files open in your own viewer.</p>}
      <p className="small muted">Viewing is recorded in the audit log.</p>
      <div className="row">
        <Button variant={isImage ? 'secondary' : 'primary'} onClick={() => saveFile(path, d.fileName).catch(toast.error)}>Download {d.fileName}</Button>
        <Button variant="secondary" onClick={onClose}>Close</Button>
      </div>
    </Modal>
  );
}
