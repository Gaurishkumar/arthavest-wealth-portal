import { beforeEach, describe, expect, it, vi } from 'vitest';
import { api, ApiError, query, refreshSession, setSession, setSessionEndedHandler } from './client';

const json = (status: number, body: unknown) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
const inTenMinutes = () => new Date(Date.now() + 600_000).toISOString();
const auth = { accessToken: 'new-token', expiresAt: inTenMinutes(), user: { id: '1', fullName: 'A', email: 'a@x.test', role: 'Customer' as const } };
const signedInWithOldToken = (expiresAt = inTenMinutes()) => setSession({ ...auth, accessToken: 'old', expiresAt });

/** Server that accepts only `new-token`, and hands it out on refresh. */
function server(refreshStatus = 200) {
  const calls: string[] = [];
  const fetchMock = vi.fn(async (url: string, init: RequestInit) => {
    calls.push(url);
    if (url.endsWith('/auth/refresh')) return refreshStatus === 200 ? json(200, auth) : json(refreshStatus, {});
    const token = new Headers(init.headers).get('Authorization');
    return token === 'Bearer new-token' ? json(200, { ok: true }) : json(401, {});
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

describe('api client', () => {
  beforeEach(() => { vi.unstubAllGlobals(); setSession(null); setSessionEndedHandler(() => {}); });

  it('refreshes once and repeats the request after a 401', async () => {
    const calls = server();
    signedInWithOldToken();
    expect(await api.get('/profile')).toEqual({ ok: true });
    expect(calls).toEqual(['/api/v1/profile', '/api/v1/auth/refresh', '/api/v1/profile']);
  });

  it('shares one refresh between parallel requests', async () => {
    const calls = server();
    signedInWithOldToken();
    await Promise.all([api.get('/a'), api.get('/b'), api.get('/c')]);
    expect(calls.filter((c) => c.endsWith('/auth/refresh'))).toHaveLength(1);
  });

  it('ends the session when the refresh fails', async () => {
    server(401);
    signedInWithOldToken();
    const ended = vi.fn();
    setSessionEndedHandler(ended);
    await expect(api.get('/profile')).rejects.toMatchObject({ status: 401 });
    expect(ended).toHaveBeenCalledOnce();
  });

  it('keeps the session when the server is only busy', async () => {
    server(503);
    signedInWithOldToken();
    const ended = vi.fn();
    setSessionEndedHandler(ended);
    await expect(api.get('/profile')).rejects.toMatchObject({ status: 503 });
    expect(ended).not.toHaveBeenCalled();
  });

  it('never acts as another person who signed in on a different tab', async () => {
    const calls = server();
    setSession({ ...auth, accessToken: 'old', user: { ...auth.user, id: 'somebody-else' } });
    const ended = vi.fn();
    setSessionEndedHandler(ended);
    await expect(api.post('/applications', {})).rejects.toMatchObject({ status: 401 });
    expect(ended).toHaveBeenCalledOnce();
    expect(calls.filter((c) => c.endsWith('/applications'))).toHaveLength(1); // not replayed
  });

  it('renews a token it knows is expired before sending', async () => {
    const calls = server();
    signedInWithOldToken(new Date(Date.now() - 1000).toISOString());
    await api.get('/products');
    expect(calls).toEqual(['/api/v1/auth/refresh', '/api/v1/products']);
  });

  it('does not try to refresh for a wrong password', async () => {
    const calls = server();
    await expect(api.post('/auth/login', {})).rejects.toBeInstanceOf(ApiError);
    expect(calls).toEqual(['/api/v1/auth/login']);
  });

  it('sends the header that proves the call is ours', async () => {
    const fetchMock = vi.fn(async (_url: string, _init: RequestInit) => json(200, auth));
    vi.stubGlobal('fetch', fetchMock);
    await refreshSession();
    expect(new Headers(fetchMock.mock.calls[0]![1].headers).get('X-Requested-With')).toBe('wealth-portal');
  });

  it('maps ASP.NET validation errors to form field names', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => json(400, { title: 'x', errors: { FullName: ['Too short.'], '$.amount': ['Not a number.'] } })));
    const error = await api.get('/x').catch((e: ApiError) => e) as ApiError;
    expect(error.fieldErrors).toEqual({ fullName: 'Too short.', amount: 'Not a number.' });
    expect(error.message).toBe('Too short.');
  });

  it('keeps the business error code and message', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => json(422, { detail: 'Upload these documents.', errorCode: 'documents_missing' })));
    await expect(api.post('/x')).rejects.toMatchObject({ status: 422, code: 'documents_missing', message: 'Upload these documents.' });
  });

  it('survives an error page that is not JSON', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response('<html>', { status: 502 })));
    await expect(api.get('/x')).rejects.toMatchObject({ status: 502 });
  });

  it('returns null for 204', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(null, { status: 204 })));
    expect(await api.get('/profile')).toBeNull();
  });

  it('leaves empty values out of the query string', () => {
    expect(query({ a: 1, b: '', c: null, d: false, e: 'x y' })).toBe('?a=1&e=x+y');
    expect(query({})).toBe('');
  });
});
