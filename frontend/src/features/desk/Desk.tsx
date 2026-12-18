import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { api, query } from '../../api/client';
import type { AgentTicketListItem, Paged, Sentiment, SupportSummary, TicketStatus } from '../../api/types';
import { EmptyState, ErrorState, Loading, PageHeader, Pagination, PriorityBadge, SearchInput, SentimentBadge, TicketBadge } from '../../components/ui';
import { humanize, timeAgo } from '../../lib/format';
import { useDebounced } from '../../lib/useDebounced';

const statuses: TicketStatus[] = ['Open', 'InProgress', 'AwaitingCustomer', 'Resolved', 'Closed'];
const sentiments: Sentiment[] = ['VeryNegative', 'Negative', 'Neutral', 'Positive'];

export default function Desk() {
  const [status, setStatus] = useState<TicketStatus | ''>('');
  const [sentiment, setSentiment] = useState<Sentiment | ''>('');
  const [mine, setMine] = useState(false);
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const term = useDebounced(search);
  const params = query({ status, sentiment, mine, search: term, page });
  const summary = useQuery({ queryKey: ['desk', 'summary'], queryFn: ({ signal }) => api.get<SupportSummary>('/support/summary', signal), refetchInterval: 20_000 });
  const list = useQuery({
    queryKey: ['desk', 'list', params],
    queryFn: ({ signal }) => api.get<Paged<AgentTicketListItem>>(`/support/tickets${params}`, signal),
    placeholderData: keepPreviousData, refetchInterval: 20_000,
  });
  const s = summary.data;

  return (
    <>
      <PageHeader title="Support desk" lead="Most urgent first. Sentiment is read from the customer's latest message." />
      <dl className="stats">
        <div className="stat"><dt>Need an answer</dt><dd>{s?.open ?? '–'}</dd></div>
        <div className="stat"><dt>Assigned to me</dt><dd>{s?.mine ?? '–'}</dd></div>
        <div className="stat"><dt>Unhappy customers</dt><dd>{s?.unhappy ?? '–'}</dd></div>
        <div className="stat"><dt>Waiting for customer</dt><dd>{s?.awaitingCustomer ?? '–'}</dd></div>
      </dl>
      <div className="filters">
        <select aria-label="Status" value={status} onChange={(e) => { setStatus(e.target.value as TicketStatus | ''); setPage(1); }}>
          <option value="">All but closed</option>
          {statuses.map((x) => <option key={x} value={x}>{humanize(x)}</option>)}
        </select>
        <select aria-label="Sentiment" value={sentiment} onChange={(e) => { setSentiment(e.target.value as Sentiment | ''); setPage(1); }}>
          <option value="">Any sentiment</option>
          {sentiments.map((x) => <option key={x} value={x}>{humanize(x)}</option>)}
        </select>
        <SearchInput placeholder="Reference or subject" aria-label="Search" value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        <label className="check"><input type="checkbox" checked={mine} onChange={(e) => { setMine(e.target.checked); setPage(1); }} />Assigned to me</label>
      </div>
      {list.isPending && <Loading />}
      {list.isError && <ErrorState error={list.error} onRetry={() => list.refetch()} />}
      {list.data?.items.length === 0 && <EmptyState title="No tickets match">Change the filters to see more.</EmptyState>}
      {!!list.data?.items.length && (
        <div className="table-wrap">
          <table>
            <thead><tr><th>Ticket</th><th>Customer</th><th>Sentiment</th><th>Priority</th><th>Status</th><th>Agent</th><th>Updated</th></tr></thead>
            <tbody>
              {list.data.items.map((t) => (
                <tr key={t.id}>
                  <td style={{ minWidth: 220 }}><Link to={`/desk/${t.id}`}>{t.subject}</Link><div className="small muted"><span className="mono">{t.referenceNumber}</span>, {humanize(t.category).toLowerCase()}</div></td>
                  <td>{t.customerName}</td>
                  <td><SentimentBadge sentiment={t.sentiment} /></td>
                  <td><PriorityBadge priority={t.priority} /></td>
                  <td><TicketBadge status={t.status} /></td>
                  <td>{t.assignedAgentName ?? <span className="muted">None</span>}</td>
                  <td className="muted">{timeAgo(t.updatedAt)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {list.data && <Pagination page={page} pageSize={list.data.pageSize} total={list.data.totalCount} onPage={setPage} />}
    </>
  );
}
