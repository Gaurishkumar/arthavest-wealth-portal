import { lazy, Suspense, type ReactNode } from 'react';
import { Navigate, Route, Routes, useLocation } from 'react-router-dom';
import type { Role } from './api/types';
import { useAuth } from './auth/AuthContext';
import { homeOf, Layout } from './components/Layout';
import { Loading } from './components/ui';
import { Landing } from './features/public/Landing';
import { SignIn } from './features/public/SignIn';
import { Register } from './features/public/Register';
import { NotFound } from './features/public/NotFound';

// Each area is a separate download, so a customer never loads the staff screens.
const customer = () => import('./features/customer');
const Dashboard = lazy(() => customer().then((m) => ({ default: m.Dashboard })));
const Products = lazy(() => customer().then((m) => ({ default: m.Products })));
const ProductPage = lazy(() => customer().then((m) => ({ default: m.ProductPage })));
const Applications = lazy(() => customer().then((m) => ({ default: m.Applications })));
const ApplicationPage = lazy(() => customer().then((m) => ({ default: m.ApplicationPage })));
const Documents = lazy(() => customer().then((m) => ({ default: m.Documents })));
const ProfilePage = lazy(() => customer().then((m) => ({ default: m.ProfilePage })));
const Support = lazy(() => customer().then((m) => ({ default: m.Support })));
const NewTicket = lazy(() => customer().then((m) => ({ default: m.NewTicket })));
const TicketPage = lazy(() => customer().then((m) => ({ default: m.TicketPage })));
const Notifications = lazy(() => customer().then((m) => ({ default: m.Notifications })));

const ReviewQueue = lazy(() => import('./features/review/ReviewQueue'));
const ReviewPage = lazy(() => import('./features/review/ReviewPage'));
const Desk = lazy(() => import('./features/desk/Desk'));
const DeskTicket = lazy(() => import('./features/desk/DeskTicket'));
const AdminOverview = lazy(() => import('./features/admin/Overview'));
const AdminUsers = lazy(() => import('./features/admin/Users'));
const AdminProducts = lazy(() => import('./features/admin/AdminProducts'));
const AdminAudit = lazy(() => import('./features/admin/Audit'));
const Account = lazy(() => import('./features/account/Account'));

/**
 * Convenience only: hides screens a role cannot use. The server checks every request itself,
 * so bypassing this in the browser reveals an empty page and nothing else.
 */
function Require({ role, children }: { role?: Role; children: ReactNode }) {
  const { user, isLoading, signedOut } = useAuth();
  const location = useLocation();
  if (isLoading) return <div className="page-loading"><Loading /></div>;
  if (!user && signedOut) return <Navigate to="/" replace />;
  if (!user) return <Navigate to="/sign-in" replace state={{ from: location.pathname }} />;
  if (role && user.role !== role) return <Navigate to={homeOf[user.role]} replace />;
  return children;
}

function PublicOnly({ children }: { children: ReactNode }) {
  const { user, isLoading } = useAuth();
  const location = useLocation();
  if (isLoading) return <div className="page-loading"><Loading /></div>;
  const from = (location.state as { from?: string } | null)?.from;
  return user ? <Navigate to={from ?? homeOf[user.role]} replace /> : children;
}

const area = (role: Role, page: ReactNode) => <Require role={role}>{page}</Require>;

export function App() {
  return (
    <Suspense fallback={<div className="page-loading"><Loading /></div>}>
      <Routes>
        <Route path="/" element={<PublicOnly><Landing /></PublicOnly>} />
        <Route path="/sign-in" element={<PublicOnly><SignIn /></PublicOnly>} />
        <Route path="/register" element={<PublicOnly><Register /></PublicOnly>} />
        <Route element={<Require><Layout /></Require>}>
          <Route path="/home" element={area('Customer', <Dashboard />)} />
          <Route path="/products" element={area('Customer', <Products />)} />
          <Route path="/products/:id" element={area('Customer', <ProductPage />)} />
          <Route path="/applications" element={area('Customer', <Applications />)} />
          <Route path="/applications/:id" element={area('Customer', <ApplicationPage />)} />
          <Route path="/documents" element={area('Customer', <Documents />)} />
          <Route path="/profile" element={area('Customer', <ProfilePage />)} />
          <Route path="/support" element={area('Customer', <Support />)} />
          <Route path="/support/new" element={area('Customer', <NewTicket />)} />
          <Route path="/support/:id" element={area('Customer', <TicketPage />)} />
          <Route path="/notifications" element={area('Customer', <Notifications />)} />
          <Route path="/review" element={area('KycOfficer', <ReviewQueue />)} />
          <Route path="/review/:id" element={area('KycOfficer', <ReviewPage />)} />
          <Route path="/desk" element={area('SupportAgent', <Desk />)} />
          <Route path="/desk/:id" element={area('SupportAgent', <DeskTicket />)} />
          <Route path="/admin" element={area('Admin', <AdminOverview />)} />
          <Route path="/admin/users" element={area('Admin', <AdminUsers />)} />
          <Route path="/admin/products" element={area('Admin', <AdminProducts />)} />
          <Route path="/admin/audit" element={area('Admin', <AdminAudit />)} />
          <Route path="/account" element={<Account />} />
        </Route>
        <Route path="*" element={<NotFound />} />
      </Routes>
    </Suspense>
  );
}
