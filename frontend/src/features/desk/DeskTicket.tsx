import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useParams } from 'react-router-dom';
import { api, ApiError } from '../../api/client';
import type { AgentTicketDetail, TicketAnalysis, TicketPriority } from '../../api/types';
import { useUser } from '../../auth/AuthContext';
import { Conversation } from '../../components/Conversation';
import { useToast } from '../../components/Toast';
import { ApplicationBadge, Button, ErrorState, Field, Loading, PageHeader, TicketBadge } from '../../components/ui';
import { formatDateTime, humanize } from '../../lib/format';
import { AssistantPanel } from './AssistantPanel';

const priorities: TicketPriority[] = ['Low', 'Normal', 'High', 'Urgent'];

/** The key gives every ticket its own state, so a draft can never carry over to another customer. */
export default function DeskTicket() {
  const { id } = useParams();
  return <TicketWorkspace key={id} id={id!} />;
}

function TicketWorkspace({ id }: { id: string }) {
  const user = useUser();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [body, setBody] = useState('');
  const [internal, setInternal] = useState(false);
  // Which AI suggestion the text in the box started from. Sent with the reply to measure usefulness.
  const [analysisId, setAnalysisId] = useState<string | null>(null);
  // The analysis the agent last asked for. Kept here because the polled ticket only carries the newest one,
  // which may have another tone.
  const [chosen, setChosen] = useState<TicketAnalysis | null>(null);

  const key = ['desk', 'ticket', id];
  const query = useQuery({ queryKey: key, queryFn: ({ signal }) => api.get<AgentTicketDetail>(`/support/tickets/${id}`, signal), refetchInterval: 20_000 });
  const saved = (message: string) => (t: AgentTicketDetail) => {
    queryClient.setQueryData(key, t);
    queryClient.invalidateQueries({ queryKey: ['desk', 'list'] });
    queryClient.invalidateQueries({ queryKey: ['desk', 'summary'] });
    toast.success(message);
  };
  /** The server refuses a reply if the customer has written since this message. */
  const lastSeen = () => query.data?.messages.filter((m) => m.author === 'Customer').at(-1)?.id;
  const failed = (error: unknown) => {
    toast.error(error);
    if (error instanceof ApiError && error.code === 'ticket_changed') queryClient.invalidateQueries({ queryKey: key });
  };
  const assign = useMutation({ mutationFn: () => api.post<AgentTicketDetail>(`/support/tickets/${id}/assign`), onSuccess: saved('Assigned to you'), onError: toast.error });
  const resolve = useMutation({ mutationFn: () => api.post<AgentTicketDetail>(`/support/tickets/${id}/resolve`, { lastCustomerMessageId: lastSeen() }), onSuccess: saved('Ticket resolved'), onError: failed });
  const priority = useMutation({ mutationFn: (p: TicketPriority) => api.put<AgentTicketDetail>(`/support/tickets/${id}/priority`, { priority: p }), onSuccess: saved('Priority changed'), onError: toast.error });
  const send = useMutation({
    mutationFn: () => api.post<AgentTicketDetail>(`/support/tickets/${id}/messages`, { body, isInternal: internal, analysisId: internal ? null : analysisId, lastCustomerMessageId: lastSeen() }),
    onSuccess: (t) => {
      saved(internal ? 'Note added' : 'Reply sent')(t);
      setBody('');
      setAnalysisId(null);
      setInternal(false);
    },
    onError: failed,
  });

  if (query.isPending) return <Loading />;
  if (query.isError) return <ErrorState error={query.error} onRetry={() => query.refetch()} />;
  const t = query.data;
  const closed = t.status === 'Closed';
  const isStale = (a: TicketAnalysis) => t.messages.some((m) => m.author === 'Customer' && Date.parse(m.sentAt) > Date.parse(a.analyzedThrough));
  const analysis = chosen && !isStale(chosen) ? chosen : t.latestAnalysis;

  return (
    <>
      <PageHeader title={t.subject}
        lead={<span className="row"><TicketBadge status={t.status} /><span className="mono">{t.referenceNumber}</span><span>{humanize(t.category)}</span><span>Opened {formatDateTime(t.createdAt)}</span></span>}
        actions={!closed && (
          <>
            {t.assignedAgentId !== user.id && <Button variant="secondary" busy={assign.isPending} onClick={() => assign.mutate()}>Assign to me</Button>}
            {t.status !== 'Resolved' && <Button busy={resolve.isPending} onClick={() => resolve.mutate()}>Resolve</Button>}
          </>
        )} />
      <div className="split">
        <div className="stack">
          <section className="sheet">
            <dl className="facts">
              <div><dt>Customer</dt><dd>{t.customerName}</dd></div>
              <div><dt>Email</dt><dd>{t.customerEmail}</dd></div>
              <div><dt>Agent</dt><dd>{t.assignedAgentName ?? 'None'}</dd></div>
              <div>
                <dt><label htmlFor="priority">Priority</label></dt>
                <dd><select id="priority" className="input" style={{ padding: '6px 10px' }} disabled={closed || priority.isPending} value={t.priority} onChange={(e) => priority.mutate(e.target.value as TicketPriority)}>{priorities.map((p) => <option key={p}>{p}</option>)}</select></dd>
              </div>
              {t.application && <div><dt>Application</dt><dd><span className="mono">{t.application.referenceNumber}</span><br />{t.application.productName} <ApplicationBadge status={t.application.status} /></dd></div>}
            </dl>
          </section>
          <section className="sheet">
            <Conversation messages={t.messages} own="Agent" />
            {closed ? <p className="notice" style={{ marginTop: 24 }}>The customer closed this ticket.</p> : (
              <form className="composer" onSubmit={(e) => { e.preventDefault(); if (body.trim()) send.mutate(); }}>
                <div className="segmented" role="group" aria-label="Message type" style={{ justifySelf: 'start' }}>
                  <button type="button" aria-pressed={!internal} onClick={() => setInternal(false)}>Reply to customer</button>
                  <button type="button" aria-pressed={internal} onClick={() => setInternal(true)}>Internal note</button>
                </div>
                <Field label={internal ? 'Note, visible to agents only' : 'Reply'}>{(p) => <textarea {...p} rows={8} maxLength={4000} value={body} onChange={(e) => setBody(e.target.value)} />}</Field>
                {analysisId && !internal && <p className="small muted">Started from the suggested reply. Check every statement before sending.</p>}
                <div><Button type="submit" busy={send.isPending} disabled={!body.trim()}>{internal ? 'Add note' : 'Send reply'}</Button></div>
              </form>
            )}
          </section>
        </div>
        <AssistantPanel ticketId={t.id} analysis={analysis} isStale={!!analysis && isStale(analysis)} onAnalysed={setChosen}
          onUseReply={closed ? undefined : (a) => { setInternal(false); setBody(a.suggestedResponse); setAnalysisId(a.id); }} />
      </div>
    </>
  );
}
