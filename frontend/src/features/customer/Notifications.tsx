import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { api } from '../../api/client';
import type { AppNotification, Paged } from '../../api/types';
import { Button, EmptyState, ErrorState, Loading, PageHeader, Pagination } from '../../components/ui';
import { timeAgo } from '../../lib/format';

export function Notifications() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [page, setPage] = useState(1);
  const list = useQuery({ queryKey: ['notifications', 'list', page], queryFn: ({ signal }) => api.get<Paged<AppNotification>>(`/notifications?page=${page}`, signal) });
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['notifications'] });
  const read = useMutation({ mutationFn: (id: string) => api.post(`/notifications/${id}/read`), onSettled: refresh });
  const readAll = useMutation({ mutationFn: () => api.post('/notifications/read-all'), onSettled: refresh });

  const open = (n: AppNotification) => {
    if (!n.isRead) read.mutate(n.id);
    if (n.link) navigate(n.link);
  };
  return (
    <>
      <PageHeader title="Notifications" lead="Decisions and updates. We also email each of these to you."
        actions={list.data?.items.some((n) => !n.isRead) && <Button variant="secondary" busy={readAll.isPending} onClick={() => readAll.mutate()}>Mark all as read</Button>} />
      {list.isPending && <Loading />}
      {list.isError && <ErrorState error={list.error} onRetry={() => list.refetch()} />}
      {list.data?.items.length === 0 && <EmptyState title="Nothing yet">Updates on your applications will appear here.</EmptyState>}
      {!!list.data?.items.length && (
        <div className="list">
          {list.data.items.map((n) => (
            <button type="button" key={n.id} className={`list-item ${n.isRead ? '' : 'unread'}`} onClick={() => open(n)}>
              <span><strong>{n.title}{!n.isRead && <span className="visually-hidden"> (unread)</span>}</strong><span className="small muted">{n.body}</span></span>
              <span className="small muted">{timeAgo(n.createdAt)}</span>
            </button>
          ))}
        </div>
      )}
      {list.data && <Pagination page={page} pageSize={list.data.pageSize} total={list.data.totalCount} onPage={setPage} />}
    </>
  );
}
