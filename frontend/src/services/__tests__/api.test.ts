import { describe, it, expect, vi, beforeEach } from 'vitest';
import { api } from '../api';

describe('api service', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it('shorten sends POST to /shorten with correct body', async () => {
    const mockResponse = { alias: 'abc', fullUrl: 'https://ex.com', shortUrl: 'http://host/abc' };
    globalThis.fetch = vi.fn().mockResolvedValue({
      ok: true,
      status: 201,
      json: async () => mockResponse,
    } as Response);

    const result = await api.shorten({ fullUrl: 'https://ex.com', customAlias: 'abc' });

    expect(fetch).toHaveBeenCalledWith('/shorten', expect.objectContaining({
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ fullUrl: 'https://ex.com', customAlias: 'abc' }),
    }));
    expect(result).toEqual(mockResponse);
  });

  it('shorten throws with error message from API on failure', async () => {
    globalThis.fetch = vi.fn().mockResolvedValue({
      ok: false,
      status: 400,
      json: async () => ({ error: 'Alias already taken.' }),
    } as Response);

    await expect(api.shorten({ fullUrl: 'https://ex.com', customAlias: 'taken' }))
      .rejects.toThrow('Alias already taken.');
  });

  it('listAll sends GET to /urls and returns the page', async () => {
    const mockPage = {
      items: [{ alias: 'abc', fullUrl: 'https://ex.com', shortUrl: 'http://host/abc' }],
      page: 1,
      pageSize: 20,
      totalCount: 1,
      totalPages: 1,
    };
    globalThis.fetch = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      json: async () => mockPage,
    } as Response);

    const result = await api.listAll();

    expect(fetch).toHaveBeenCalledWith('/urls?page=1');
    expect(result).toEqual(mockPage);
  });

  it('listAll requests the page it is given', async () => {
    globalThis.fetch = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      json: async () => ({ items: [], page: 3, pageSize: 20, totalCount: 0, totalPages: 0 }),
    } as Response);

    await api.listAll(3);

    expect(fetch).toHaveBeenCalledWith('/urls?page=3');
  });

  it('delete sends DELETE to /{alias}', async () => {
    globalThis.fetch = vi.fn().mockResolvedValue({
      ok: true,
      status: 204,
      json: async () => undefined,
    } as Response);

    await api.delete('my-alias');

    expect(fetch).toHaveBeenCalledWith('/my-alias', expect.objectContaining({ method: 'DELETE' }));
  });

  it('delete throws on 404', async () => {
    globalThis.fetch = vi.fn().mockResolvedValue({
      ok: false,
      status: 404,
      json: async () => ({ error: "No URL found for alias 'ghost'." }),
    } as Response);

    await expect(api.delete('ghost'))
      .rejects.toThrow("No URL found for alias 'ghost'.");
  });
});
