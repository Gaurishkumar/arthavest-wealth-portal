import { api } from '../api/client';

/** Files need the access token, so a plain link cannot be used. Fetch, then hand the browser a local copy. */
export async function saveFile(path: string, fileName: string) {
  const url = URL.createObjectURL(await api.blob(path));
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 10_000);
}
