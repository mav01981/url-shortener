import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, it, expect, vi } from 'vitest';
import { ShortenForm } from '../ShortenForm';

describe('ShortenForm', () => {
  it('renders the URL input and submit button', () => {
    render(<ShortenForm onSubmit={vi.fn()} />);
    expect(screen.getByLabelText(/long url/i)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /shorten url/i })).toBeInTheDocument();
  });

  it('shows a validation error when submitted with empty URL', async () => {
    render(<ShortenForm onSubmit={vi.fn()} />);
    await userEvent.click(screen.getByRole('button', { name: /shorten url/i }));
    expect(await screen.findByText(/url is required/i)).toBeInTheDocument();
  });

  it('shows a validation error for an invalid URL', async () => {
    render(<ShortenForm onSubmit={vi.fn()} />);
    await userEvent.type(screen.getByLabelText(/long url/i), 'not-a-url');
    await userEvent.click(screen.getByRole('button', { name: /shorten url/i }));
    expect(await screen.findByText(/valid url/i)).toBeInTheDocument();
  });

  it('shows a validation error for an invalid alias', async () => {
    render(<ShortenForm onSubmit={vi.fn()} />);
    await userEvent.type(screen.getByLabelText(/long url/i), 'https://example.com');
    await userEvent.type(screen.getByLabelText(/custom alias/i), 'bad alias');
    await userEvent.click(screen.getByRole('button', { name: /shorten url/i }));
    expect(await screen.findByText(/letters, numbers, and hyphens/i)).toBeInTheDocument();
  });

  it('shows a validation error for a non-ASCII alias', async () => {
    render(<ShortenForm onSubmit={vi.fn()} />);
    await userEvent.type(screen.getByLabelText(/long url/i), 'https://example.com');
    await userEvent.type(screen.getByLabelText(/custom alias/i), 'café');
    await userEvent.click(screen.getByRole('button', { name: /shorten url/i }));
    expect(await screen.findByText(/letters, numbers, and hyphens/i)).toBeInTheDocument();
  });

  it('rejects a Unicode letter that lowercases to ASCII', async () => {
    render(<ShortenForm onSubmit={vi.fn()} />);
    await userEvent.type(screen.getByLabelText(/long url/i), 'https://example.com');
    // Kelvin sign, which JavaScript lowercases to 'k' but the server does not accept.
    await userEvent.type(screen.getByLabelText(/custom alias/i), '\u212AE');
    await userEvent.click(screen.getByRole('button', { name: /shorten url/i }));
    expect(await screen.findByText(/letters, numbers, and hyphens/i)).toBeInTheDocument();
  });

  it('accepts an uppercase alias and passes it to onSubmit', async () => {
    const onSubmit = vi.fn().mockResolvedValue(true);
    render(<ShortenForm onSubmit={onSubmit} />);
    await userEvent.type(screen.getByLabelText(/long url/i), 'https://example.com');
    await userEvent.type(screen.getByLabelText(/custom alias/i), 'MyBrand');
    await userEvent.click(screen.getByRole('button', { name: /shorten url/i }));
    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith('https://example.com', 'MyBrand'));
  });

  it('passes a reserved name to onSubmit and lets the server decide', async () => {
    const onSubmit = vi.fn().mockResolvedValue(false);
    render(<ShortenForm onSubmit={onSubmit} />);
    await userEvent.type(screen.getByLabelText(/long url/i), 'https://example.com');
    await userEvent.type(screen.getByLabelText(/custom alias/i), 'urls');
    await userEvent.click(screen.getByRole('button', { name: /shorten url/i }));

    // The client does not keep its own reserved list; the server is the only judge.
    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith('https://example.com', 'urls'));
    expect(screen.queryByText(/reserved/i)).not.toBeInTheDocument();
  });

  it('does not call onSubmit when validation fails', async () => {
    const onSubmit = vi.fn();
    render(<ShortenForm onSubmit={onSubmit} />);
    await userEvent.click(screen.getByRole('button', { name: /shorten url/i }));
    expect(await screen.findByText(/url is required/i)).toBeInTheDocument();
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it('calls onSubmit with fullUrl and no alias when alias is empty', async () => {
    const onSubmit = vi.fn().mockResolvedValue(true);
    render(<ShortenForm onSubmit={onSubmit} />);
    await userEvent.type(screen.getByLabelText(/long url/i), 'https://example.com');
    await userEvent.click(screen.getByRole('button', { name: /shorten url/i }));
    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith('https://example.com', undefined));
  });

  it('calls onSubmit with customAlias when provided', async () => {
    const onSubmit = vi.fn().mockResolvedValue(true);
    render(<ShortenForm onSubmit={onSubmit} />);
    await userEvent.type(screen.getByLabelText(/long url/i), 'https://example.com');
    await userEvent.type(screen.getByLabelText(/custom alias/i), 'my-alias');
    await userEvent.click(screen.getByRole('button', { name: /shorten url/i }));
    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith('https://example.com', 'my-alias'));
  });

  it('clears the form after successful submission', async () => {
    const onSubmit = vi.fn().mockResolvedValue(true);
    render(<ShortenForm onSubmit={onSubmit} />);
    const urlInput = screen.getByLabelText(/long url/i);
    await userEvent.type(urlInput, 'https://example.com');
    await userEvent.click(screen.getByRole('button', { name: /shorten url/i }));
    await waitFor(() => expect(urlInput).toHaveValue(''));
  });

  it('keeps the entered values when submission fails', async () => {
    const onSubmit = vi.fn().mockResolvedValue(false);
    render(<ShortenForm onSubmit={onSubmit} />);
    const urlInput = screen.getByLabelText(/long url/i);
    const aliasInput = screen.getByLabelText(/custom alias/i);
    await userEvent.type(urlInput, 'https://example.com');
    await userEvent.type(aliasInput, 'urls');
    await userEvent.click(screen.getByRole('button', { name: /shorten url/i }));
    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith('https://example.com', 'urls'));
    expect(urlInput).toHaveValue('https://example.com');
    expect(aliasInput).toHaveValue('urls');
  });
});
