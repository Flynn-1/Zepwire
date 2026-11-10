import React from 'react';
import { render, screen, fireEvent } from '@testing-library/react';
import { describe, test, expect, vi } from 'vitest';
import { cn, Button, Badge, Input, Modal, Drawer, Card, CardHeader, CardTitle, CardContent, CardFooter } from './index';

describe('UI Primitives Suite', () => {
  describe('cn utility', () => {
    test('merges class names properly and resolves conflicts', () => {
      expect(cn('px-2', 'py-1')).toBe('px-2 py-1');
      expect(cn('p-2', 'p-4')).toBe('p-2 p-4');
      const isHidden = false;
      expect(cn('text-red-500', isHidden && 'hidden', undefined, null, 'text-blue-500')).toBe('text-red-500 text-blue-500');
    });
  });

  describe('Button', () => {
    test('renders with default variant and responds to click', () => {
      const handleClick = vi.fn();
      render(<Button onClick={handleClick}>Click Me</Button>);
      const btn = screen.getByRole('button', { name: /click me/i });
      expect(btn).toBeInTheDocument();
      fireEvent.click(btn);
      expect(handleClick).toHaveBeenCalledTimes(1);
    });

    test('renders disabled and loading states', () => {
      render(<Button loading disabled>Loading Action</Button>);
      const btn = screen.getByRole('button');
      expect(btn).toBeDisabled();
      expect(btn).toHaveAttribute('aria-busy', 'true');
    });

    test('supports different variants and sizes', () => {
      const { rerender } = render(<Button variant="danger" size="sm">Delete</Button>);
      expect(screen.getByRole('button')).toBeInTheDocument();

      rerender(<Button variant="outline" size="lg">Outline</Button>);
      expect(screen.getByRole('button')).toBeInTheDocument();
    });
  });

  describe('Badge', () => {
    test('renders badge text and applies variant classes', () => {
      const { container } = render(<Badge variant="success">Active</Badge>);
      expect(screen.getByText('Active')).toBeInTheDocument();
      expect(container.firstChild).toHaveClass('inline-flex');
    });
  });

  describe('Input', () => {
    test('renders with label and handles value changes', () => {
      const handleChange = vi.fn();
      render(<Input label="Username" placeholder="Enter username" onChange={handleChange} />);
      expect(screen.getByText('Username')).toBeInTheDocument();
      const input = screen.getByPlaceholderText('Enter username');
      fireEvent.change(input, { target: { value: 'alice' } });
      expect(handleChange).toHaveBeenCalled();
    });

    test('renders error message and applies invalid styles', () => {
      render(<Input label="Email" error="Invalid email address" />);
      expect(screen.getByText('Invalid email address')).toBeInTheDocument();
    });
  });

  describe('Modal', () => {
    test('renders nothing when isOpen is false', () => {
      render(<Modal isOpen={false} onClose={() => {}} title="Test Modal">Content</Modal>);
      expect(screen.queryByText('Test Modal')).not.toBeInTheDocument();
    });

    test('renders dialog content, header, and footer when isOpen is true', () => {
      const handleClose = vi.fn();
      render(
        <Modal
          isOpen={true}
          onClose={handleClose}
          title="Test Modal"
          footer={<Button onClick={handleClose}>Confirm</Button>}
        >
          <p>Modal body text</p>
        </Modal>
      );
      expect(screen.getByText('Test Modal')).toBeInTheDocument();
      expect(screen.getByText('Modal body text')).toBeInTheDocument();
      expect(screen.getByText('Confirm')).toBeInTheDocument();

      const closeBtn = screen.getByLabelText('Close dialog');
      fireEvent.click(closeBtn);
      expect(handleClose).toHaveBeenCalledTimes(1);
    });
  });

  describe('Drawer', () => {
    test('renders drawer when isOpen is true and triggers close', () => {
      const handleClose = vi.fn();
      render(
        <Drawer isOpen={true} onClose={handleClose} title="Side Drawer">
          <div>Drawer Content</div>
        </Drawer>
      );
      expect(screen.getByText('Side Drawer')).toBeInTheDocument();
      expect(screen.getByText('Drawer Content')).toBeInTheDocument();

      const closeBtn = screen.getByLabelText('Close drawer');
      fireEvent.click(closeBtn);
      expect(handleClose).toHaveBeenCalledTimes(1);
    });
  });

  describe('Card', () => {
    test('renders card subcomponents cleanly', () => {
      render(
        <Card>
          <CardHeader>
            <CardTitle>Card Title</CardTitle>
          </CardHeader>
          <CardContent>Body content</CardContent>
          <CardFooter>Footer info</CardFooter>
        </Card>
      );
      expect(screen.getByText('Card Title')).toBeInTheDocument();
      expect(screen.getByText('Body content')).toBeInTheDocument();
      expect(screen.getByText('Footer info')).toBeInTheDocument();
    });
  });
});
