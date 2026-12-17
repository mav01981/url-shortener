import type { UrlListItem } from '../types/api';
import { Pagination } from './Pagination';

interface UrlTableProps {
  urls: UrlListItem[];
  onDelete: (alias: string) => void;
  page: number;
  totalPages: number;
  onPageChange: (page: number) => void;
}

export function UrlTable({ urls, onDelete, page, totalPages, onPageChange }: UrlTableProps) {
  if (urls.length === 0) {
    return <p className="empty-state">No shortened URLs yet.</p>;
  }

  return (
    <>
      <div className="url-table-wrapper">
        <table className="url-table">
          <thead>
            <tr>
              <th scope="col">Short URL</th>
              <th scope="col">Original URL</th>
              <th scope="col" className="actions-cell">
                Actions
              </th>
            </tr>
          </thead>
          <tbody>
            {urls.map((url) => (
              <tr key={url.alias}>
                <td>
                  <a
                    href={url.shortUrl}
                    target="_blank"
                    rel="noopener noreferrer"
                    className="short-url-link"
                  >
                    {url.shortUrl}
                  </a>
                </td>
                <td>
                  <span className="full-url" title={url.fullUrl}>
                    {url.fullUrl}
                  </span>
                </td>
                <td className="actions-cell">
                  <button
                    className="btn-danger"
                    onClick={() => onDelete(url.alias)}
                    aria-label={`Delete ${url.alias}`}
                  >
                    Delete
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <Pagination page={page} totalPages={totalPages} onPageChange={onPageChange} />
    </>
  );
}