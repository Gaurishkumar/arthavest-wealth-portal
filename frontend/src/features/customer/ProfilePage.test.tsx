import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, it, vi } from 'vitest';
import { AuthProvider, useAuth } from '../../auth/AuthContext';
import { ToastProvider } from '../../components/Toast';
import { ProfilePage } from './ProfilePage';

const profile = {
  fullName: 'Old Name', dateOfBirth: '1994-06-18', phoneNumber: '9876543210', maskedTaxId: 'AA******4C',
  addressLine: '1 Road', city: 'Pune', state: 'Maharashtra', postalCode: '411001',
  employmentType: 'Salaried', annualIncome: 900000, riskAppetite: 'Moderate', updatedAt: '2026-11-01T10:00:00Z',
};

/** Stands in for the sidebar, which shows the signed-in user's name. */
function App() {
  const { user, signIn } = useAuth();
  if (!user) return <button onClick={() => void signIn('a@b.test', 'x')}>Sign in</button>;
  return <><p data-testid="sidebar">{user.fullName}</p><ProfilePage /></>;
}

afterEach(() => { vi.unstubAllGlobals(); localStorage.clear(); });

it('shows the new name in the sidebar as soon as the profile is saved', async () => {
  vi.stubGlobal('fetch', vi.fn(async (url: string, init: RequestInit) => {
    if (url.endsWith('/auth/login'))
      return Response.json({
        accessToken: 't', expiresAt: new Date(Date.now() + 900_000).toISOString(),
        user: { id: '1', fullName: 'Old Name', email: 'a@b.test', role: 'Customer' },
      });
    return Response.json(init.method === 'PUT' ? { ...profile, fullName: 'New Name' } : profile);
  }));
  render(
    <QueryClientProvider client={new QueryClient()}>
      <ToastProvider><AuthProvider><App /></AuthProvider></ToastProvider>
    </QueryClientProvider>,
  );

  await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));
  const name = await screen.findByLabelText('Full name, as on your PAN');
  await userEvent.clear(name);
  await userEvent.type(name, 'New Name');
  await userEvent.click(screen.getByRole('button', { name: 'Save profile' }));

  expect(await screen.findByText('New Name')).toBe(screen.getByTestId('sidebar'));
});
