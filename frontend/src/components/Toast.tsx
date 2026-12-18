import { createContext, useCallback, useContext, useMemo, useState, type ReactNode } from 'react';
import { ApiError } from '../api/client';

interface Toast { id: number; text: string; bad: boolean }
interface ToastApi { success: (text: string) => void; error: (error: unknown) => void }

const ToastContext = createContext<ToastApi | null>(null);
let nextId = 1;

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<Toast[]>([]);

  const push = useCallback((text: string, bad: boolean) => {
    const id = nextId++;
    setToasts((all) => [...all.slice(-2), { id, text, bad }]);
    setTimeout(() => setToasts((all) => all.filter((t) => t.id !== id)), bad ? 7000 : 4000);
  }, []);

  const value = useMemo<ToastApi>(() => ({
    success: (text) => push(text, false),
    error: (error) => push(error instanceof ApiError ? error.message : 'Something went wrong. Please try again.', true),
  }), [push]);

  return (
    <ToastContext value={value}>
      {children}
      <div className="toasts" aria-live="polite">
        {toasts.map((t) => <div key={t.id} className={`toast ${t.bad ? 'toast-bad' : ''}`}>{t.text}</div>)}
      </div>
    </ToastContext>
  );
}

export function useToast(): ToastApi {
  const value = useContext(ToastContext);
  if (!value) throw new Error('useToast must be used inside ToastProvider');
  return value;
}
