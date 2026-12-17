import { renderHook, act, waitFor } from '@testing-library/react';
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { useUrlShortener } from '../useUrlShortener';
import { api } from '../../services/api';
import type { UrlListPage } from '../../types/api';

vi.mock('../../services/api', () => ({
  api: {
    listAll: vi.fn(),
    shorten: vi.fn(),
    delete: vi.fn(),
  },
}));

const page = (overrides: Partial<UrlListPage> = {}): UrlListPage => ({
  items: [{ alias: 'abc', fullUrl: 'https://example.com', shortUrl: 'http://localhost/abc' }],
  page: 1,
  pageSize: 20,
  totalCount: 41,
  totalPages: 3,
  ...overrides,
});

describe('useUrlShortener paging', () => {
  beforeEach(() => {
    vi.mocked(api.listAll).mockReset();
    vi.mocked(api.delete).mockReset();
  });

  it('loads the first page and exposes its totals', async () => {
    vi.mocked(api.listAll).mockResolvedValue(page());

    const { result } = renderHook(() => useUrlShortener());

    await waitFor(() => expect(result.current.loading).toBe(false));

    expect(api.listAll).toHaveBeenCalledWith(1);
    expect(result.current.urls).toHaveLength(1);
    expect(result.current.totalPages).toBe(3);
    expect(result.current.totalCount).toBe(41);
  });

  it('requests the page it is sent to', async () => {
    vi.mocked(api.listAll).mockResolvedValue(page());
    const { result } = renderHook(() => useUrlShortener());
    await waitFor(() => expect(result.current.loading).toBe(false));

    vi.mocked(api.listAll).mockResolvedValue(page({ page: 2 }));
    act(() => result.current.goToPage(2));

    await waitFor(() => expect(result.current.page).toBe(2));
    expect(api.listAll).toHaveBeenCalledWith(2);
  });

  it('steps back a page when the requested one comes back empty', async () => {
    vi.mocked(api.listAll).mockResolvedValueOnce(page());
    const { result } = renderHook(() => useUrlShortener());
    await waitFor(() => expect(result.current.loading).toBe(false));

    // Deleting the only entry on the last page leaves it empty.
    vi.mocked(api.listAll).mockResolvedValueOnce(page({ items: [], page: 3, totalPages: 3 }));
    vi.mocked(api.listAll).mockResolvedValue(page({ page: 2 }));

    act(() => result.current.goToPage(3));

    await waitFor(() => expect(result.current.page).toBe(2));
    expect(api.listAll).toHaveBeenCalledWith(2);
  });
});