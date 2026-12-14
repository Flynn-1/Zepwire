import React, { createRef } from 'react';
import { render, screen, fireEvent, act } from '@testing-library/react';
import { describe, test, expect, vi, beforeEach } from 'vitest';
import {
  Button,
  Badge,
  Input,
  Modal,
  Drawer,
  Card,
  CardHeader,
  CardTitle,
  CardDescription,
  CardActions,
  CardBody,
  CardFooter,
} from './index';
import CustomSelect from '../CustomSelect';
import { applyTheme, THEMES } from '../../lib/theme';
import { Terminal, ShieldAlert } from 'lucide-react';

describe('Milestone 1 Empirical Stress Test Suite', () => {
  beforeEach(() => {
    document.body.style.overflow = '';
  });

  /* ═══════════════════════════════════════════════════════════════════════
     1. BUTTON PRIMITIVE STRESS TESTS
     ═══════════════════════════════════════════════════════════════════════ */
  describe('Button Primitive Stress & Edge Cases', () => {
    test('disabled button does NOT fire onClick under click event', () => {
      const handleClick = vi.fn();
      render(<Button disabled onClick={handleClick}>Disabled Action</Button>);
      const btn = screen.getByRole('button', { name: /disabled action/i });
      expect(btn).toBeDisabled();
      fireEvent.click(btn);
      expect(handleClick).not.toHaveBeenCalled();
    });

    test('loading button is disabled, sets aria-busy, and suppresses onClick', () => {
      const handleClick = vi.fn();
      render(<Button loading onClick={handleClick}>Submit Report</Button>);
      const btn = screen.getByRole('button');
      expect(btn).toBeDisabled();
      expect(btn).toHaveAttribute('aria-busy', 'true');
      fireEvent.click(btn);
      expect(handleClick).not.toHaveBeenCalled();
    });

    test('renders custom loadingText when loading=true', () => {
      render(
        <Button loading loadingText="Saving telemetry...">
          Save
        </Button>
      );
      expect(screen.getByText('Saving telemetry...')).toBeInTheDocument();
      expect(screen.queryByText('Save')).not.toBeInTheDocument();
    });

    test('supports left and right icon placements', () => {
      const { rerender } = render(
        <Button icon={Terminal} iconPosition="left">
          Launch Terminal
        </Button>
      );
      expect(screen.getByRole('button')).toBeInTheDocument();

      rerender(
        <Button icon={ShieldAlert} iconPosition="right">
          Alert Details
        </Button>
      );
      expect(screen.getByRole('button')).toBeInTheDocument();
    });

    test('ref forwarding properly binds to native HTMLButtonElement', () => {
      const ref = createRef<HTMLButtonElement>();
      render(<Button ref={ref}>Ref Target</Button>);
      expect(ref.current).toBeInstanceOf(HTMLButtonElement);
      expect(ref.current?.textContent).toBe('Ref Target');
    });

    test('fullWidth applies w-full and custom className overrides work', () => {
      render(<Button fullWidth className="custom-test-btn">Full Width</Button>);
      const btn = screen.getByRole('button');
      expect(btn).toHaveClass('w-full');
      expect(btn).toHaveClass('custom-test-btn');
    });
  });

  /* ═══════════════════════════════════════════════════════════════════════
     2. BADGE PRIMITIVE STRESS TESTS
     ═══════════════════════════════════════════════════════════════════════ */
  describe('Badge Primitive Stress & Edge Cases', () => {
    test('renders all 6 semantic variants without errors', () => {
      const variants = ['success', 'warning', 'danger', 'info', 'neutral', 'accent'] as const;
      variants.forEach((v) => {
        const { unmount } = render(<Badge variant={v}>{v.toUpperCase()}</Badge>);
        expect(screen.getByText(v.toUpperCase())).toBeInTheDocument();
        unmount();
      });
    });

    test('renders status dot and pulsing indicator', () => {
      const { container } = render(
        <Badge variant="success" dot dotPulse>
          Online Node
        </Badge>
      );
      expect(screen.getByText('Online Node')).toBeInTheDocument();
      const dotElements = container.querySelectorAll('span.rounded-full');
      expect(dotElements.length).toBeGreaterThan(0);
    });

    test('pill formatting toggles rounded-full vs rounded-md', () => {
      const { container: c1 } = render(<Badge pill>Pill Badge</Badge>);
      expect(c1.firstChild).toHaveClass('rounded-full');

      const { container: c2 } = render(<Badge pill={false}>Block Badge</Badge>);
      expect(c2.firstChild).toHaveClass('rounded-md');
    });

    test('ref forwarding properly binds to HTMLSpanElement', () => {
      const ref = createRef<HTMLSpanElement>();
      render(<Badge ref={ref}>Ref Badge</Badge>);
      expect(ref.current).toBeInstanceOf(HTMLSpanElement);
    });
  });

  /* ═══════════════════════════════════════════════════════════════════════
     3. INPUT PRIMITIVE STRESS TESTS
     ═══════════════════════════════════════════════════════════════════════ */
  describe('Input Primitive Stress & Edge Cases', () => {
    test('error state sets aria-invalid and aria-describedby with error message', () => {
      render(<Input id="test-inp" label="API Key" error="Key format is invalid" />);
      const inp = screen.getByLabelText('API Key');
      expect(inp).toHaveAttribute('aria-invalid', 'true');
      expect(inp).toHaveAttribute('aria-describedby', 'test-inp-error');
      expect(screen.getByText('Key format is invalid')).toBeInTheDocument();
    });

    test('helper text sets aria-describedby when error is absent', () => {
      render(<Input id="test-inp" label="Hostname" helperText="FQDN or IP address" />);
      const inp = screen.getByLabelText('Hostname');
      expect(inp).toHaveAttribute('aria-describedby', 'test-inp-helper');
      expect(screen.getByText('FQDN or IP address')).toBeInTheDocument();
    });

    test('onClear button fires callback when input has value and is not disabled', () => {
      const handleClear = vi.fn();
      render(<Input label="Search" value="test query" onClear={handleClear} onChange={() => {}} />);
      const clearBtn = screen.getByTitle('Clear input');
      expect(clearBtn).toBeInTheDocument();
      fireEvent.click(clearBtn);
      expect(handleClear).toHaveBeenCalledTimes(1);
    });

    test('onClear button is NOT rendered when input is disabled or empty', () => {
      const { rerender } = render(
        <Input label="Search" value="test query" disabled onClear={() => {}} onChange={() => {}} />
      );
      expect(screen.queryByTitle('Clear input')).not.toBeInTheDocument();

      rerender(<Input label="Search" value="" onClear={() => {}} onChange={() => {}} />);
      expect(screen.queryByTitle('Clear input')).not.toBeInTheDocument();
    });

    test('disabled state disables the underlying input element', () => {
      render(<Input label="Tenant" disabled value="tenant-123" onChange={() => {}} />);
      const inp = screen.getByLabelText('Tenant');
      expect(inp).toBeDisabled();
    });

    test('ref forwarding properly binds to HTMLInputElement', () => {
      const ref = createRef<HTMLInputElement>();
      render(<Input ref={ref} placeholder="Ref Input" />);
      expect(ref.current).toBeInstanceOf(HTMLInputElement);
    });
  });

  /* ═══════════════════════════════════════════════════════════════════════
     4. MODAL CONTAINER STRESS TESTS
     ═══════════════════════════════════════════════════════════════════════ */
  describe('Modal Container Stress & Edge Cases', () => {
    test('renders nothing when isOpen is false', () => {
      render(<Modal isOpen={false} onClose={() => {}} title="Closed Modal">Body</Modal>);
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });

    test('locks body scroll when open and restores it on unmount or close', () => {
      document.body.style.overflow = 'auto';
      const { rerender, unmount } = render(
        <Modal isOpen={true} onClose={() => {}} title="Open Modal">
          Body content
        </Modal>
      );
      expect(document.body.style.overflow).toBe('hidden');

      rerender(
        <Modal isOpen={false} onClose={() => {}} title="Open Modal">
          Body content
        </Modal>
      );
      expect(document.body.style.overflow).toBe('auto');

      rerender(
        <Modal isOpen={true} onClose={() => {}} title="Open Modal">
          Body content
        </Modal>
      );
      expect(document.body.style.overflow).toBe('hidden');
      unmount();
      expect(document.body.style.overflow).toBe('auto');
    });

    test('pressing Escape key triggers onClose when closeOnEsc=true', () => {
      const handleClose = vi.fn();
      render(<Modal isOpen={true} onClose={handleClose} title="ESC Test Modal">Content</Modal>);
      fireEvent.keyDown(window, { key: 'Escape' });
      expect(handleClose).toHaveBeenCalledTimes(1);
    });

    test('pressing Escape key does NOT trigger onClose when closeOnEsc=false', () => {
      const handleClose = vi.fn();
      render(
        <Modal isOpen={true} onClose={handleClose} closeOnEsc={false} title="No ESC Modal">
          Content
        </Modal>
      );
      fireEvent.keyDown(window, { key: 'Escape' });
      expect(handleClose).not.toHaveBeenCalled();
    });

    test('clicking backdrop triggers onClose when closeOnBackdropClick=true', () => {
      const handleClose = vi.fn();
      render(<Modal isOpen={true} onClose={handleClose} title="Backdrop Test">Content</Modal>);
      const backdrop = screen.getByRole('presentation');
      fireEvent.click(backdrop);
      expect(handleClose).toHaveBeenCalledTimes(1);
    });

    test('clicking backdrop does NOT trigger onClose when closeOnBackdropClick=false', () => {
      const handleClose = vi.fn();
      render(
        <Modal isOpen={true} onClose={handleClose} closeOnBackdropClick={false} title="Persistent">
          Content
        </Modal>
      );
      const backdrop = screen.getByRole('presentation');
      fireEvent.click(backdrop);
      expect(handleClose).not.toHaveBeenCalled();
    });

    test('clicking inside dialog does NOT bubble to backdrop (stopPropagation)', () => {
      const handleClose = vi.fn();
      render(<Modal isOpen={true} onClose={handleClose} title="Stop Prop">Inner Card</Modal>);
      const dialog = screen.getByRole('dialog');
      fireEvent.click(dialog);
      expect(handleClose).not.toHaveBeenCalled();
    });

    test('hides close button when showCloseButton=false', () => {
      render(
        <Modal isOpen={true} onClose={() => {}} showCloseButton={false} title="No Close Button">
          Body
        </Modal>
      );
      expect(screen.queryByLabelText('Close dialog')).not.toBeInTheDocument();
    });
  });

  /* ═══════════════════════════════════════════════════════════════════════
     5. DRAWER PRIMITIVE STRESS TESTS
     ═══════════════════════════════════════════════════════════════════════ */
  describe('Drawer Primitive Stress & Edge Cases', () => {
    test('renders nothing when isOpen is false', () => {
      render(<Drawer isOpen={false} onClose={() => {}} title="Closed Drawer">Body</Drawer>);
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    });

    test('locks body scroll when open and restores it when closed', () => {
      document.body.style.overflow = '';
      const { rerender } = render(
        <Drawer isOpen={true} onClose={() => {}} title="Open Drawer">Content</Drawer>
      );
      expect(document.body.style.overflow).toBe('hidden');

      rerender(<Drawer isOpen={false} onClose={() => {}} title="Open Drawer">Content</Drawer>);
      expect(document.body.style.overflow).toBe('');
    });

    test('Escape key closes drawer when closeOnEsc=true', () => {
      const handleClose = vi.fn();
      render(<Drawer isOpen={true} onClose={handleClose} title="ESC Drawer">Content</Drawer>);
      fireEvent.keyDown(window, { key: 'Escape' });
      expect(handleClose).toHaveBeenCalledTimes(1);
    });

    test('Escape key does NOT close drawer when closeOnEsc=false', () => {
      const handleClose = vi.fn();
      render(
        <Drawer isOpen={true} onClose={handleClose} closeOnEsc={false} title="No ESC Drawer">
          Content
        </Drawer>
      );
      fireEvent.keyDown(window, { key: 'Escape' });
      expect(handleClose).not.toHaveBeenCalled();
    });

    test('supports side="left" and side="right"', () => {
      const { rerender } = render(
        <Drawer isOpen={true} onClose={() => {}} side="right" title="Right Drawer">
          Right side
        </Drawer>
      );
      expect(screen.getByRole('dialog')).toHaveClass('right-0');

      rerender(
        <Drawer isOpen={true} onClose={() => {}} side="left" title="Left Drawer">
          Left side
        </Drawer>
      );
      expect(screen.getByRole('dialog')).toHaveClass('left-0');
    });

    test('clicking backdrop closes drawer', () => {
      const handleClose = vi.fn();
      render(<Drawer isOpen={true} onClose={handleClose} title="Backdrop Drawer">Content</Drawer>);
      const backdrop = screen.getByRole('presentation');
      fireEvent.click(backdrop);
      expect(handleClose).toHaveBeenCalledTimes(1);
    });
  });

  /* ═══════════════════════════════════════════════════════════════════════
     6. CARD PRIMITIVE STRESS TESTS
     ═══════════════════════════════════════════════════════════════════════ */
  describe('Card Primitive Stress & Edge Cases', () => {
    test('renders with composite shorthand props (title, subtitle, actions, footer, icon)', () => {
      render(
        <Card
          title="Fleet Health"
          subtitle="Real-time telemetry"
          icon={Terminal}
          actions={<button type="button">Refresh</button>}
          footer={<span>Last sync: 2s ago</span>}
          hoverable
        >
          <p>Card body payload</p>
        </Card>
      );
      expect(screen.getByText('Fleet Health')).toBeInTheDocument();
      expect(screen.getByText('Real-time telemetry')).toBeInTheDocument();
      expect(screen.getByText('Refresh')).toBeInTheDocument();
      expect(screen.getByText('Card body payload')).toBeInTheDocument();
      expect(screen.getByText('Last sync: 2s ago')).toBeInTheDocument();
    });

    test('renders with manual subcomponent composition and forwards refs', () => {
      const cardRef = createRef<HTMLDivElement>();
      render(
        <Card ref={cardRef}>
          <CardHeader>
            <CardTitle>Manual Title</CardTitle>
            <CardDescription>Manual Description</CardDescription>
            <CardActions>Action</CardActions>
          </CardHeader>
          <CardBody>Body content</CardBody>
          <CardFooter>Footer info</CardFooter>
        </Card>
      );
      expect(cardRef.current).toBeInstanceOf(HTMLDivElement);
      expect(screen.getByText('Manual Title')).toBeInTheDocument();
      expect(screen.getByText('Manual Description')).toBeInTheDocument();
      expect(screen.getByText('Body content')).toBeInTheDocument();
    });
  });

  /* ═══════════════════════════════════════════════════════════════════════
     7. CUSTOMSELECT STRESS TESTS
     ════════════════════════════════════════════════════════={══════════════ */
  describe('CustomSelect Dropdown Stress & Edge Cases', () => {
    const mockOptions = [
      { value: 'us-east', label: 'US East (N. Virginia)' },
      { value: 'us-west', label: 'US West (Oregon)' },
      { value: 'eu-central', label: 'EU Central (Frankfurt)' },
      { value: 'ap-south', label: 'AP South (Mumbai)' },
      { value: 'sa-east', label: 'SA East (São Paulo)' },
      { value: 'ca-central', label: 'CA Central (Montreal)' },
    ];

    test('renders selected option label or placeholder', () => {
      const { rerender } = render(
        <CustomSelect value="us-west" options={mockOptions} onChange={() => {}} />
      );
      expect(screen.getByText('US West (Oregon)')).toBeInTheDocument();

      rerender(
        <CustomSelect value="" placeholder="Choose region..." options={[]} onChange={() => {}} />
      );
      expect(screen.getByText('Choose region...')).toBeInTheDocument();
    });

    test('opens dropdown portal on button click and selects option', () => {
      const handleChange = vi.fn();
      render(<CustomSelect value="us-east" options={mockOptions} onChange={handleChange} />);
      const selectBtn = screen.getByRole('button');
      fireEvent.click(selectBtn);

      // Verify portal opened
      const frankfurtOption = screen.getByText('EU Central (Frankfurt)');
      expect(frankfurtOption).toBeInTheDocument();

      fireEvent.click(frankfurtOption);
      expect(handleChange).toHaveBeenCalledWith('eu-central');
    });

    test('disabled state disables trigger button and prevents dropdown opening', () => {
      render(<CustomSelect value="us-east" options={mockOptions} disabled onChange={() => {}} />);
      const selectBtn = screen.getByRole('button');
      expect(selectBtn).toBeDisabled();
      fireEvent.click(selectBtn);
      expect(screen.queryByText('EU Central (Frankfurt)')).not.toBeInTheDocument();
    });

    test('search input filters options and displays empty state when unmatched', () => {
      render(<CustomSelect value="us-east" options={mockOptions} onChange={() => {}} />);
      const selectBtn = screen.getByRole('button');
      fireEvent.click(selectBtn);

      const searchInput = screen.getByPlaceholderText('Search options...');
      expect(searchInput).toBeInTheDocument();

      // Filter to Mumbai
      fireEvent.change(searchInput, { target: { value: 'mumbai' } });
      expect(screen.getByText('AP South (Mumbai)')).toBeInTheDocument();
      expect(screen.queryByText('US West (Oregon)')).not.toBeInTheDocument();

      // Unmatched filter
      fireEvent.change(searchInput, { target: { value: 'nonexistent-zone' } });
      expect(screen.getByText('No matching options')).toBeInTheDocument();
    });

    test('clicking outside dropdown closes the open menu', () => {
      render(
        <div>
          <button type="button" data-testid="outside-el">Outside</button>
          <CustomSelect value="us-east" options={mockOptions} onChange={() => {}} />
        </div>
      );
      const selectBtn = screen.getAllByRole('button')[1];
      fireEvent.click(selectBtn);
      expect(screen.getByText('EU Central (Frankfurt)')).toBeInTheDocument();

      // Click outside
      fireEvent.mouseDown(screen.getByTestId('outside-el'));
      expect(screen.queryByText('EU Central (Frankfurt)')).not.toBeInTheDocument();
    });

    test('pressing Escape key when dropdown is open dismisses the dropdown', () => {
      render(<CustomSelect value="us-east" options={mockOptions} onChange={() => {}} />);
      const selectBtn = screen.getByRole('button');
      fireEvent.click(selectBtn);
      expect(screen.getByText('EU Central (Frankfurt)')).toBeInTheDocument();

      // Press Escape on window or button
      fireEvent.keyDown(window, { key: 'Escape' });
      expect(screen.queryByText('EU Central (Frankfurt)')).not.toBeInTheDocument();
    });
  });

  /* ═══════════════════════════════════════════════════════════════════════
     8. EXTREME THEME SWITCHING ENGINE TESTS
     ═══════════════════════════════════════════════════════════════════════ */
  describe('Extreme Theme Switching Engine (12 Themes & Edge Presets)', () => {
    test('applies all themes without runtime errors or missing variables', () => {
      expect(THEMES.length).toBe(12);

      THEMES.forEach((theme) => {
        act(() => {
          applyTheme(theme.id);
        });

        const root = document.documentElement;
        expect(root.getAttribute('data-theme')).toBe(theme.id);

        // Required CSS variables must exist and be non-empty
        const requiredVars = [
          '--bg-app',
          '--bg-surface',
          '--bg-card',
          '--border',
          '--text-primary',
          '--text-muted',
          '--accent',
          '--accent-fg',
          '--input-bg',
          '--ring',
        ];

        requiredVars.forEach((v) => {
          const val = root.style.getPropertyValue(v);
          expect(val, `Theme ${theme.id} must define ${v}`).toBeTruthy();
        });
      });
    });

    test('correctly toggles dark/light class on extreme high-contrast presets', () => {
      // lights-out is pure black background -> must be .dark
      act(() => {
        applyTheme('lights-out');
      });
      expect(document.documentElement).toHaveClass('dark');
      expect(document.documentElement).not.toHaveClass('light');

      // paper is light cream background -> must be .light
      act(() => {
        applyTheme('paper');
      });
      expect(document.documentElement).toHaveClass('light');
      expect(document.documentElement).not.toHaveClass('dark');

      // obsidian is near-black background -> must be .dark
      act(() => {
        applyTheme('obsidian');
      });
      expect(document.documentElement).toHaveClass('dark');

      // terminal is black background -> must be .dark
      act(() => {
        applyTheme('terminal');
      });
      expect(document.documentElement).toHaveClass('dark');
    });
  });
});
