import React from 'react';
import { render, screen, waitFor } from '@testing-library/react';
import { describe, test, expect, vi, beforeEach } from 'vitest';
import ConfirmEmailView from './ConfirmEmailView';
import { api } from '../lib/api';

vi.mock('../lib/api', () => ({
  api: {
    confirmEmail: vi.fn(),
  },
}));

const mockConfirmEmail = vi.mocked(api.confirmEmail);

describe('ConfirmEmailView', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    window.location.hash = '';
  });

  test('shows missing-params guidance and does not call the API when params are absent', () => {
    render(<ConfirmEmailView />);
    expect(screen.getByText(/confirmation link incomplete/i)).toBeInTheDocument();
    expect(mockConfirmEmail).not.toHaveBeenCalled();
  });

  test('confirms via POST helper and shows success state with sign-in action', async () => {
    mockConfirmEmail.mockResolvedValue({ Message: 'Email confirmed successfully. You may now sign in.' });
    render(<ConfirmEmailView email="user@example.com" token="abc123" />);
    expect(await screen.findByText(/email confirmed!/i)).toBeInTheDocument();
    expect(mockConfirmEmail).toHaveBeenCalledTimes(1);
    expect(mockConfirmEmail).toHaveBeenCalledWith('user@example.com', 'abc123');
    expect(screen.getByRole('button', { name: /go to sign in/i })).toBeInTheDocument();
  });

  test('shows error guidance for an invalid or expired token', async () => {
    mockConfirmEmail.mockRejectedValue(new Error('Invalid or expired confirmation token.'));
    render(<ConfirmEmailView email="user@example.com" token="bad-token" />);
    expect(await screen.findByText(/confirmation failed/i)).toBeInTheDocument();
    expect(screen.getByText(/invalid or expired confirmation token/i)).toBeInTheDocument();
    await waitFor(() => expect(mockConfirmEmail).toHaveBeenCalledTimes(1));
  });
});
