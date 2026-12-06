import React from 'react';
import { cn } from '@/lib/cn';

export type BadgeVariant = 'neutral' | 'primary' | 'success' | 'warning' | 'error';

export interface BadgeProps extends React.HTMLAttributes<HTMLSpanElement> {
    variant?: BadgeVariant;
    dot?: boolean;
}

const variantClasses: Record<BadgeVariant, string> = {
    neutral: 'bg-surface-muted text-text-muted border-border',
    primary: 'bg-primary/20 text-text border-primary/40',
    success: 'bg-success-bg text-success border-success/30',
    warning: 'bg-warning-bg text-warning border-warning/30',
    error: 'bg-error-bg text-error border-error/30',
};

export function Badge({
    className,
    variant = 'neutral',
    dot = false,
    children,
    ...props
}: BadgeProps) {
    return (
        <span
            className={cn(
                'inline-flex items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-xs font-medium',
                variantClasses[variant],
                className
            )}
            {...props}
        >
            {dot && (
                <span
                    className="h-1.5 w-1.5 rounded-full bg-current"
                    aria-hidden="true"
                />
            )}
            {children}
        </span>
    );
}