import { useEffect, useRef, useState } from 'react';
import type { ShortenUrlResponse } from '../types/api';

interface ResultBannerProps {
  result: ShortenUrlResponse;
  onDismiss: () => void;
}

export function ResultBanner({ result, onDismiss }: ResultBannerProps) {
  const [copyStatus, setCopyStatus] = useState<'idle' | 'copied' | 'failed'>('idle');
  const resetTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  useEffect(() => () => {
    if (resetTimer.current) clearTimeout(resetTimer.current);
  }, []);

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(result.shortUrl);
      setCopyStatus('copied');
      if (resetTimer.current) clearTimeout(resetTimer.current);
      resetTimer.current = setTimeout(() => setCopyStatus('idle'), 2000);
    } catch {
      // Clipboard access can be blocked (for example on plain HTTP).
      setCopyStatus('failed');
    }
  };

  return (
    <div className="result-banner" role="status">
      <div className="result-banner__inner">
        <div className="result-banner__content">
          <span className="result-banner__label">Your short URL</span>
          <a
            href={result.shortUrl}
            target="_blank"
            rel="noopener noreferrer"
            className="result-banner__url"
          >
            {result.shortUrl}
          </a>
        </div>
        <div className="result-banner__actions">
          <button className="btn-secondary" onClick={copy} aria-label="Copy short URL">
            {copyStatus === 'copied' ? 'Copied!' : copyStatus === 'failed' ? 'Copy failed' : 'Copy'}
          </button>
          <button className="btn-ghost" onClick={onDismiss} aria-label="Dismiss">
            ✕
          </button>
        </div>
      </div>
    </div>
  );
}
