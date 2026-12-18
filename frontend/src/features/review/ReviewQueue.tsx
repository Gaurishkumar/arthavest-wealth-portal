import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { api, query } from '../../api/client';
import type { ApplicationStatus, Paged, ReviewListItem, ReviewSummary } from '../../api/types';
import { ApplicationBadge, EmptyState, ErrorState, Loading, PageHeader, Pagination, SearchInput } from '../../components/ui';
import { money, statusLabel, timeAgo } from '../../lib/format';
import { useDebounced } from '../../lib/useDebounced';

const statuses: ApplicationStatus[] = ['Submitted', 'UnderReview', 'InfoRequired', 'Approved', 'Rejected', 'Withdrawn'];

export default function ReviewQueue() {
  const [status, setStatus] = useState<ApplicationStatus | ''>('Submitted');
  const [mine, setMine] = useState(false);
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const term = useDebounced(search);
  const params = query({ status, mine, search: term, page });
  const summary = useQuery({ queryKey: ['review', 'summary'], queryFn: ({ signal }) => api.get<ReviewSummary>('/review/summary', signal), refetchInterval: 30_000 });
  const list = useQuery({
    queryKey: ['review', 'list', params],
    queryFn: ({ signal }) => api.get<Paged<ReviewListItem>>(`/review/applications${params}`, signal),
    placeholderData: keepPreviousData, refetchInterval: 30_000,
  });
  const s = summary.data;

  return (
    <>
      <PageHeader title="Review queue" lead="Longest-waiting applications first." />
      <dl className="stats">
        <div className="stat"><dt>Waiting for an officer</dt><dd>{s?.submitted ?? '–'}</dd></div>
        <div className="stat"><dt>In review by me</dt><dd>{s?.myReviews ?? '–'}</dd></div>
        <div className="stat"><dt>Waiting for customer</dt><dd>{s?.awaitingCustomer ?? '–'}</dd></div>
        <div className="stat"><dt>Decided in 7 days</dt><dd>{s?.decidedLast7Days ?? '–'}</dd></div>
      </dl>
      <div className="filters">
        <select aria-label="Status" value={status} onChange={(e) => { setStatus(e.target.value as ApplicationStatus | ''); setPage(1); }}>
          <option value="">All statuses</option>
          {statuses.map((x) => <option key={x} value={x}>{statusLabel[x]}</option>)}
        </select>
        <SearchInput placeholder="Reference or customer name" aria-label="Search" value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        <label className="check"><input type="checkbox" checked={mine} onChange={(e) => { setMine(e.target.checked); setPage(1); }} />Assigned to me</label>
      </div>
      {list.isPending && <Loading />}
      {list.isError && <ErrorState error={list.error} onRetry={() => list.refetch()} />}
      {list.data?.items.length === 0 && <EmptyState title="No applications match">Try another status or clear the search.</EmptyState>}
      {!!list.data?.items.length && (
        <div className="table-wrap">
          <table>
            <thead><tr><th>Reference</th><th>Customer</th><th>Product</th><th className="right">Amount</th><th>Status</th><th>Officer</th><th>Submitted</th></tr></thead>
            <tbody>
              {list.data.items.map((a) => (
                <tr key={a.id}>
                  <td><Link to={`/review/${a.id}`} className="mono">{a.referenceNumber}</Link></td>
                  <td>{a.customerName}</td>
                  <td>{a.productName}</td>
                  <td className="right num">{money(a.amount)}</td>
                  <td><ApplicationBadge status={a.status} /></td>
                  <td>{a.assignedOfficerName ?? <span className="muted">None</span>}</td>
                  <td className="muted">{a.submittedAt ? timeAgo(a.submittedAt) : ''}</td>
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
