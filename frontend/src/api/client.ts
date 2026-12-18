import type { AuthResponse } from './types';

/** Every failed call becomes one of these, built from the server's problem+json body. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    message: string,
    readonly fieldErrors: Record<string, string> = {},
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

const BASE = '/api/v1';
// Proves to the server that the call came from our own code (see EnsureFromOurFrontend in AuthController).
const FRONTEND_HEADER = { 'X-Requested-With': 'wealth-portal' };

// The access token lives in this variable only. Not in localStorage, where any injected script could read it.
let accessToken: string | null = null;
let expiresAt = 0;
let sessionUserId: string | null = null;
let refreshing: Promise<AuthResponse | null> | null = null;
let onSessionEnded: () => void = () => {};

export function setSession(auth: AuthResponse | null) {
  accessToken = auth?.accessToken ?? null;
  expiresAt = auth ? Date.parse(auth.expiresAt) : 0;
  sessionUserId = auth?.user.id ?? null;
}

export function setSessionEndedHandler(handler: () => void) {
  onSessionEnded = handler;
}

/**
 * Exchanges the HttpOnly cookie for a new access token.
 * Single flight: if five requests get a 401 together, they all wait for this one refresh.
 * Returns null only when the server says the session is over. A busy or unreachable server throws instead,
 * so a short outage does not sign anybody out.
 */
export function refreshSession(): Promise<AuthResponse | null> {
  refreshing ??= (async () => {
    const response = await send('/auth/refresh', { method: 'POST', headers: FRONTEND_HEADER }, false);
    if (response.status === 401) return null;
    if (!response.ok) throw await toApiError(response);
    const auth = (await response.json()) as AuthResponse;
    // Tabs share the cookie. If another tab signed in as somebody else, this tab must not act as that person.
    if (sessionUserId !== null && auth.user.id !== sessionUserId) return null;
    setSession(auth);
    return auth;
  })().finally(() => {
    refreshing = null;
  });
  return refreshing;
}

async function send(path: string, init: RequestInit, withToken = true): Promise<Response> {
  const headers = new Headers(init.headers);
  if (withToken && accessToken) headers.set('Authorization', `Bearer ${accessToken}`);
  try {
    return await fetch(BASE + path, { ...init, headers });
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error;
    throw new ApiError(0, 'network', 'We could not reach the server. Check your connection and try again.');
  }
}

// These carry no token or end the session, so a refresh makes no sense.
const NO_REFRESH = new Set(['/auth/login', '/auth/register', '/auth/logout']);

function endSession() {
  setSession(null);
  onSessionEnded();
}

async function request(path: string, init: RequestInit): Promise<Response> {
  const canRefresh = !NO_REFRESH.has(path);
  // Known to be expired: renew first. Endpoints that also allow anonymous visitors (products)
  // would otherwise quietly answer as if nobody were signed in.
  if (canRefresh && accessToken && Date.now() >= expiresAt - 5_000 && (await refreshSession()) === null) {
    endSession();
    throw new ApiError(401, 'session_expired', 'Your session has ended. Please sign in again.');
  }
  const tokenUsed = accessToken;
  let response = await send(path, init);
  // Refused although not expired by our clock: refresh once and repeat.
  if (response.status === 401 && tokenUsed && canRefresh) {
    // Another request may have refreshed while this one was on its way.
    const renewed = accessToken !== tokenUsed || (await refreshSession()) !== null;
    if (renewed) response = await send(path, init);
    if (!renewed || response.status === 401) endSession();
  }
  if (!response.ok) throw await toApiError(response);
  return response;
}

export async function toApiError(response: Response): Promise<ApiError> {
  let body: { title?: string; detail?: string; errorCode?: string; errors?: Record<string, string[]> } = {};
  try {
    body = await response.json();
  } catch {
    // Not JSON (for example a proxy error page).
  }
  const fieldErrors: Record<string, string> = {};
  for (const [key, messages] of Object.entries(body.errors ?? {})) {
    const name = key.replace(/^\$\./, '');
    // ASP.NET reports "FullName"; our form fields are called "fullName".
    fieldErrors[name.charAt(0).toLowerCase() + name.slice(1)] = messages.join(' ');
  }
  const firstField = Object.values(fieldErrors)[0];
  const message = body.detail && body.errorCode !== 'validation_failed'
    ? body.detail
    : firstField ?? body.detail ?? defaultMessage(response.status);
  return new ApiError(response.status, body.errorCode ?? 'http_' + response.status, message, fieldErrors);
}

function defaultMessage(status: number): string {
  if (status === 401) return 'Please sign in again.';
  if (status === 403) return 'You do not have access to this.';
  if (status === 404) return 'We could not find that.';
  if (status === 413) return 'That file is too large. The limit is 5 MB.';
  return 'Something went wrong. Please try again.';
}

async function json<T>(response: Response): Promise<T> {
  return response.status === 204 ? (null as T) : ((await response.json()) as T);
}

const withBody = (method: string, body: unknown, headers: Record<string, string> = {}): RequestInit => ({
  method,
  headers: { 'Content-Type': 'application/json', ...headers },
  body: JSON.stringify(body ?? {}),
});

export const api = {
  get: async <T>(path: string, signal?: AbortSignal) => json<T>(await request(path, { method: 'GET', signal })),
  post: async <T>(path: string, body?: unknown) => json<T>(await request(path, withBody('POST', body, FRONTEND_HEADER))),
  put: async <T>(path: string, body: unknown) => json<T>(await request(path, withBody('PUT', body))),
  // The browser sets the multipart boundary itself, so no Content-Type here.
  upload: async <T>(path: string, form: FormData) => json<T>(await request(path, { method: 'POST', body: form })),
  blob: async (path: string) => (await request(path, { method: 'GET' })).blob(),
};

/** Builds ?a=1&b=2 and leaves out empty values. */
export function query(params: Record<string, string | number | boolean | null | undefined>): string {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params))
    if (value !== undefined && value !== null && value !== '' && value !== false) search.set(key, String(value));
  const text = search.toString();
  return text ? `?${text}` : '';
}
