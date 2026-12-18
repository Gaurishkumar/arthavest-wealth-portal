import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../../api/client';
import type { ApplicationListItem, Paged } from '../../api/types';
import { ApplicationBadge, EmptyState, ErrorState, Loading, PageHeader, Pagination } from '../../components/ui';
import { money, tenureText, timeAgo } from '../../lib/format';

export function ApplicationRow({ item: a }: { item: ApplicationListItem }) {
  return (
    <Link to={`/applications/${a.id}`} className="list-item">
      <span>
        <strong>{a.productName}</strong>
        <span className="small muted"><span className="mono">{a.referenceNumber}</span>, {money(a.amount)}, {tenureText(a.tenureMonths).toLowerCase()}</span>
      </span>
      <span className="stack" style={{ gap: 4, justifyItems: 'end' }}>
        <ApplicationBadge status={a.status} />
        <span className="small muted">{timeAgo(a.updatedAt)}</span>
      </span>
    </Link>
  );
}

export function Applications() {
  const [page, setPage] = useState(1);
  const list = useQuery({
    queryKey: ['applications', page],
    queryFn: ({ signal }) => api.get<Paged<ApplicationListItem>>(`/applications?page=${page}`, signal),
  });
  return (
    <>
      <PageHeader title="Applications" lead="Every application you have made, most recently changed first."
        actions={<Link className="btn btn-primary" to="/products">New application</Link>} />
      {list.isPending && <Loading />}
      {list.isError && <ErrorState error={list.error} onRetry={() => list.refetch()} />}
      {list.data?.items.length === 0 && (
        <EmptyState title="No applications yet" action={<Link className="btn btn-secondary" to="/products">Browse products</Link>}>
          Choose a product to start one.
        </EmptyState>
      )}
      {!!list.data?.items.length && <div className="list">{list.data.items.map((a) => <ApplicationRow key={a.id} item={a} />)}</div>}
      {list.data && <Pagination page={page} pageSize={list.data.pageSize} total={list.data.totalCount} onPage={setPage} />}
    </>
  );
}
