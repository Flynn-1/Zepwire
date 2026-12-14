import React, { forwardRef } from 'react';
import { LucideIcon } from 'lucide-react';
import { cn } from './utils';

export interface CardProps extends React.HTMLAttributes<HTMLDivElement> {
  title?: string;
  subtitle?: string;
  icon?: LucideIcon;
  actions?: React.ReactNode;
  footer?: React.ReactNode;
  hoverable?: boolean;
  headerClassName?: string;
  bodyClassName?: string;
  footerClassName?: string;
  children: React.ReactNode;
}

export const CardHeader = forwardRef<HTMLDivElement, React.HTMLAttributes<HTMLDivElement>>(
  ({ className, ...props }, ref) => (
    <div
      ref={ref}
      className={cn('px-5 py-4 border-b border-[var(--border)] flex items-center justify-between', className)}
      {...props}
    />
  )
);
CardHeader.displayName = 'CardHeader';

export const CardTitle = forwardRef<HTMLHeadingElement, React.HTMLAttributes<HTMLHeadingElement>>(
  ({ className, ...props }, ref) => (
    <h3
      ref={ref}
      className={cn('text-sm font-semibold text-[var(--text-primary)]', className)}
      {...props}
    />
  )
);
CardTitle.displayName = 'CardTitle';

export const CardDescription = forwardRef<HTMLParagraphElement, React.HTMLAttributes<HTMLParagraphElement>>(
  ({ className, ...props }, ref) => (
    <p
      ref={ref}
      className={cn('text-[11px] text-[var(--text-muted)] mt-0.5', className)}
      {...props}
    />
  )
);
CardDescription.displayName = 'CardDescription';

export const CardActions = forwardRef<HTMLDivElement, React.HTMLAttributes<HTMLDivElement>>(
  ({ className, ...props }, ref) => (
    <div
      ref={ref}
      className={cn('flex items-center gap-2 shrink-0', className)}
      {...props}
    />
  )
);
CardActions.displayName = 'CardActions';

export const CardBody = forwardRef<HTMLDivElement, React.HTMLAttributes<HTMLDivElement>>(
  ({ className, ...props }, ref) => (
    <div
      ref={ref}
      className={cn('p-5 text-xs text-[var(--text-primary)]', className)}
      {...props}
    />
  )
);
CardBody.displayName = 'CardBody';

export const CardContent = CardBody;

export const CardFooter = forwardRef<HTMLDivElement, React.HTMLAttributes<HTMLDivElement>>(
  ({ className, ...props }, ref) => (
    <div
      ref={ref}
      className={cn(
        'px-5 py-3.5 border-t border-[var(--border)] bg-[var(--bg-app)] text-xs text-[var(--text-muted)] flex items-center justify-between',
        className
      )}
      {...props}
    />
  )
);
CardFooter.displayName = 'CardFooter';

export const Card = forwardRef<HTMLDivElement, CardProps>(
  (
    {
      title,
      subtitle,
      icon: Icon,
      actions,
      footer,
      hoverable = false,
      headerClassName,
      bodyClassName,
      footerClassName,
      className,
      children,
      ...props
    },
    ref
  ) => {
    const hasHeader = Boolean(title || subtitle || actions || Icon);

    return (
      <div
        ref={ref}
        className={cn(
          'rounded-[var(--radius-card)] border border-[var(--border)] bg-[var(--bg-surface)] shadow-xs overflow-hidden transition-[border-color,box-shadow]',
          hoverable && 'hover:border-[var(--accent-border)] hover:shadow-md cursor-pointer',
          className
        )}
        {...props}
      >
        {hasHeader && (
          <CardHeader className={headerClassName}>
            <div className="flex items-center gap-2.5 min-w-0 pr-2">
              {Icon && (
                <div className="w-7 h-7 rounded-[10px] bg-[var(--input-bg)] border border-[var(--border)] flex items-center justify-center text-[var(--text-primary)] shrink-0">
                  <Icon size={14} />
                </div>
              )}
              <div className="min-w-0">
                {title && <CardTitle>{title}</CardTitle>}
                {subtitle && <CardDescription>{subtitle}</CardDescription>}
              </div>
            </div>
            {actions && <CardActions>{actions}</CardActions>}
          </CardHeader>
        )}

        {hasHeader ? (
          <CardBody className={bodyClassName}>{children}</CardBody>
        ) : (
          children
        )}

        {footer && <CardFooter className={footerClassName}>{footer}</CardFooter>}
      </div>
    );
  }
);

Card.displayName = 'Card';
