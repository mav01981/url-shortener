import { render, screen, act, fireEvent } from '@testing-library/react';
import { describe, it, expect, vi, afterEach } from 'vitest';
import { ResultBanner } from '../ResultBanner';

const result = {
  alias: 'abc',
  fullUrl: 'https://example.com',
  shortUrl: 'http://localhost/abc',
};

function setClipboard(writeText: (text: string) => Promise<void>) {
  Object.defineProperty(navigator, 'clipboard', {
    value: { writeText },
    configurable: true,
  });
}

afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
});

describe('ResultBanner', () => {
  it('shows Copied! after a successful copy and resets after 2 seconds', async () => {
    vi.useFakeTimers();
    const writeText = vi.fn().mockResolvedValue(undefined);
    setClipboard(writeText);
    render(<ResultBanner result={result} onDismiss={vi.fn()} />);

    await act(async () => {
      fireEvent.click(screen.getByRole('button', { name: /copy short url/i }));
    });

    expect(writeText).toHaveBeenCalledWith('http://localhost/abc');
    expect(screen.getByRole('button', { name: /copy short url/i })).toHaveTextContent('Copied!');

    act(() => {
      vi.advanceTimersByTime(2000);
    });

    expect(screen.getByRole('button', { name: /copy short url/i })).toHaveTextContent('Copy');
  });

  it('shows Copy failed when the clipboard rejects', async () => {
    setClipboard(vi.fn().mockRejectedValue(new Error('blocked')));
    render(<ResultBanner result={result} onDismiss={vi.fn()} />);

    await act(async () => {
      fireEvent.click(screen.getByRole('button', { name: /copy short url/i }));
    });

    expect(screen.getByRole('button', { name: /copy short url/i })).toHaveTextContent('Copy failed');
  });
});
