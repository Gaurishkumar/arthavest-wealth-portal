import { Link } from 'react-router-dom';
import { EmptyState } from '../../components/ui';

export function NotFound() {
  return (
    <main className="page-loading">
      <EmptyState title="This page does not exist" action={<Link className="btn btn-primary" to="/">Go to the start page</Link>}>
        The address may be mistyped, or the page may have moved.
      </EmptyState>
    </main>
  );
}
