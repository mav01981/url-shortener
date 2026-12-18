import { useState, useCallback, useEffect, useRef } from 'react';
import { api } from '../services/api';
import type { ShortenUrlResponse, UrlListItem } from '../types/api';

interface UseUrlShortenerReturn {
  urls: UrlListItem[];
  loading: boolean;
  error: string | null;
  lastCreated: ShortenUrlResponse | null;
  page: number;
  totalPages: number;
  totalCount: number;
  goToPage: (page: number) => void;
  shorten: (fullUrl: string, customAlias?: string) => Promise<boolean>;
  deleteUrl: (alias: string) => Promise<void>;
  clearLastCreated: () => void;
}

export function useUrlShortener(): UseUrlShortenerReturn {
  const [urls, setUrls] = useState<UrlListItem[]>([]);
  const [page, setPage] = useState(1);
  const [totalPages, setTotalPages] = useState(0);
  const [totalCount, setTotalCount] = useState(0);
  const [reloadKey, setReloadKey] = useState(0);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [lastCreated, setLastCreated] = useState<ShortenUrlResponse | null>(null);

  // Each load takes a new id; a response with an older id is stale and ignored, so a slow
  // request for an earlier page cannot overwrite a newer one.
  const loadId = useRef(0);

  const loadPage = useCallback(async (pageToLoad: number) => {
    const id = ++loadId.current;
    setLoading(true);
    setError(null);
    try {
      const data = await api.listAll(pageToLoad);
      if (id !== loadId.current) return;
      setUrls(data.items);
      setTotalPages(data.totalPages);
      setTotalCount(data.totalCount);
      // Deleting the only entry on the last page leaves it empty; show the page before it.
      setPage(data.items.length === 0 && data.page > 1 ? data.page - 1 : data.page);
    } catch (e) {
      if (id !== loadId.current) return;
      setError(e instanceof Error ? e.message : 'Failed to load URLs.');
    } finally {
      if (id === loadId.current) setLoading(false);
    }
  }, []);

  useEffect(() => {
    loadPage(page);
    // page selects the slice; reloadKey forces a refetch of the same slice after a write.
  }, [page, reloadKey, loadPage]);

  const goToPage = useCallback((nextPage: number) => setPage(nextPage), []);

  const shorten = useCallback(async (fullUrl: string, customAlias?: string): Promise<boolean> => {
    setError(null);
    setLastCreated(null);
    try {
      const result = await api.shorten({ fullUrl, customAlias: customAlias || undefined });
      setLastCreated(result);
      // Entries are newest first, so the one just created is on the first page.
      setPage(1);
      setReloadKey((key) => key + 1);
      return true;
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Failed to shorten URL.');
      return false;
    }
  }, []);

  const deleteUrl = useCallback(async (alias: string) => {
    setError(null);
    try {
      await api.delete(alias);
      // The API owns the order and the totals, so refetch instead of splicing the list locally.
      setReloadKey((key) => key + 1);
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Failed to delete URL.');
    }
  }, []);

  const clearLastCreated = useCallback(() => setLastCreated(null), []);

  return {
    urls,
    loading,
    error,
    lastCreated,
    page,
    totalPages,
    totalCount,
    goToPage,
    shorten,
    deleteUrl,
    clearLastCreated,
  };
}