import { useState, type FormEvent } from 'react';

interface ShortenFormProps {
  onSubmit: (fullUrl: string, customAlias?: string) => Promise<boolean>;
}

// Same rule as the API's Alias.IsWellFormed: 2-64 ASCII letters, digits or hyphens.
// The backend folds ASCII uppercase to lowercase, so the pattern also accepts uppercase.
const ALIAS_PATTERN = /^[A-Za-z0-9-]{2,64}$/;

function isHttpUrl(value: string): boolean {
  try {
    const url = new URL(value);
    return url.protocol === 'http:' || url.protocol === 'https:';
  } catch {
    return false;
  }
}

function validate(fullUrl: string, customAlias: string): string | null {
  if (!fullUrl) return 'URL is required.';
  if (!isHttpUrl(fullUrl)) return 'Please enter a valid URL.';
  if (customAlias && !ALIAS_PATTERN.test(customAlias)) {
    return 'Alias may only contain letters, numbers, and hyphens (2–64 characters).';
  }
  return null;
}

export function ShortenForm({ onSubmit }: ShortenFormProps) {
  const [fullUrl, setFullUrl] = useState('');
  const [customAlias, setCustomAlias] = useState('');
  const [validationError, setValidationError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();

    const url = fullUrl.trim();
    const alias = customAlias.trim();
    const error = validate(url, alias);
    if (error) {
      setValidationError(error);
      return;
    }

    setValidationError(null);
    setSubmitting(true);
    try {
      const succeeded = await onSubmit(url, alias || undefined);
      if (succeeded) {
        setFullUrl('');
        setCustomAlias('');
      }
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <form className="shorten-form" onSubmit={handleSubmit} noValidate>
      <div className="field">
        <label htmlFor="fullUrl">Long URL</label>
        <input
          id="fullUrl"
          type="url"
          placeholder="https://example.com/very/long/path"
          value={fullUrl}
          onChange={(e) => {
            setFullUrl(e.target.value);
            setValidationError(null);
          }}
          disabled={submitting}
          aria-required="true"
          aria-describedby={validationError ? 'form-error' : undefined}
        />
      </div>

      <div className="field">
        <label htmlFor="customAlias">
          Custom alias <span className="optional">(optional)</span>
        </label>
        <input
          id="customAlias"
          type="text"
          placeholder="my-custom-alias"
          value={customAlias}
          onChange={(e) => {
            setCustomAlias(e.target.value);
            setValidationError(null);
          }}
          disabled={submitting}
          aria-describedby={validationError ? 'form-error' : undefined}
        />
      </div>

      {validationError && (
        <p id="form-error" className="error" role="alert">
          {validationError}
        </p>
      )}

      <button type="submit" className="btn-primary" disabled={submitting}>
        {submitting ? 'Shortening…' : 'Shorten URL'}
      </button>
    </form>
  );
}
