import { useQuery } from '@tanstack/react-query';
import {
  Bell, ClipboardCheck, FileText, Home, Landmark, LayoutDashboard, LifeBuoy, LogOut, Menu, Package,
  ScrollText, ShieldCheck, UserRound, Users, X, type LucideIcon,
} from 'lucide-react';
import { useEffect, useState } from 'react';
import { NavLink, Outlet, useLocation } from 'react-router-dom';
import { api } from '../api/client';
import type { Role } from '../api/types';
import { useAuth, useUser } from '../auth/AuthContext';
import { Guilloche, Logo } from './Guilloche';

interface NavItem { to: string; label: string; icon: LucideIcon; end?: boolean }

const navigation: Record<Role, NavItem[]> = {
  Customer: [
    { to: '/home', label: 'Home', icon: Home },
    { to: '/products', label: 'Products', icon: Landmark },
    { to: '/applications', label: 'Applications', icon: FileText },
    { to: '/documents', label: 'Documents', icon: ShieldCheck },
    { to: '/support', label: 'Support', icon: LifeBuoy },
    { to: '/profile', label: 'Profile', icon: UserRound },
  ],
  KycOfficer: [{ to: '/review', label: 'Review queue', icon: ClipboardCheck }],
  SupportAgent: [{ to: '/desk', label: 'Support desk', icon: LifeBuoy }],
  Admin: [
    { to: '/admin', label: 'Overview', icon: LayoutDashboard, end: true },
    { to: '/admin/users', label: 'Users', icon: Users },
    { to: '/admin/products', label: 'Products', icon: Package },
    { to: '/admin/audit', label: 'Audit log', icon: ScrollText },
  ],
};

export const homeOf: Record<Role, string> = {
  Customer: '/home', KycOfficer: '/review', SupportAgent: '/desk', Admin: '/admin',
};

const roleName: Record<Role, string> = {
  Customer: 'Customer', KycOfficer: 'KYC officer', SupportAgent: 'Support agent', Admin: 'Administrator',
};

export function Layout() {
  const user = useUser();
  const { signOut } = useAuth();
  const location = useLocation();
  const [open, setOpen] = useState(false);

  useEffect(() => {
    setOpen(false);
    window.scrollTo(0, 0);
  }, [location.pathname]);

  const unread = useQuery({
    queryKey: ['notifications', 'unread'],
    queryFn: ({ signal }) => api.get<{ count: number }>('/notifications/unread-count', signal),
    refetchInterval: 20_000, // pauses by itself while the tab is in the background
    enabled: user.role === 'Customer',
  });
  const count = unread.data?.count ?? 0;

  return (
    <div className="shell">
      <a className="skip-link" href="#main">Skip to content</a>
      <aside className={`rail ${open ? 'rail-open' : ''}`}>
        <Guilloche pattern="brand" className="rail-pattern" strokeWidth={0.35} />
        <div className="rail-top">
          <NavLink to={homeOf[user.role]} className="rail-logo"><Logo /></NavLink>
          <button type="button" className="rail-toggle" aria-expanded={open} aria-label={open ? 'Close menu' : 'Open menu'} onClick={() => setOpen(!open)}>
            {open ? <X size={22} /> : <Menu size={22} />}
          </button>
        </div>
        <div className="rail-content">
          <nav aria-label="Main">
            {navigation[user.role].map(({ to, label, icon: Icon, end }) => (
              <NavLink key={to} to={to} end={end} className="rail-link"><Icon size={18} aria-hidden="true" />{label}</NavLink>
            ))}
            {user.role === 'Customer' && (
              <NavLink to="/notifications" className="rail-link">
                <Bell size={18} aria-hidden="true" />Notifications
                {count > 0 && <span className="count" aria-label={`${count} unread`}>{count > 99 ? '99+' : count}</span>}
              </NavLink>
            )}
          </nav>
          <div className="rail-user">
            <NavLink to="/account" className="rail-person">
              <span className="avatar" aria-hidden="true">{user.fullName.charAt(0).toUpperCase()}</span>
              <span><strong>{user.fullName}</strong><small>{roleName[user.role]}</small></span>
            </NavLink>
            <button type="button" className="rail-link" onClick={signOut}>
              <LogOut size={18} aria-hidden="true" />Sign out
            </button>
          </div>
        </div>
      </aside>
      <main id="main" className="main" tabIndex={-1}><Outlet /></main>
    </div>
  );
}
