import React from 'react';
import { cn } from '@/lib/cn';

export interface EmptyStateProps {
    icon?: React.ReactNode;
    title: string;
    description?: string;
    action?: React.ReactNode;
    compact?: boolean;
    className?: string;
}

export function EmptyState({
    icon,
    title,
    description,
    action,
    compact = false,
    className,
}: EmptyStateProps) {
    return (
        <div
            className={cn(
                'flex flex-col items-center justify-center text-center rounded-lg border border-dashed border-border-strong bg-surface-muted/40',
                compact ? 'px-4 py-8' : 'px-6 py-12',
                className
            )}
        >
            {icon && (
                <div
                    aria-hidden="true"
                    className="mb-3 flex h-12 w-12 items-center justify-center rounded-full bg-surface-muted text-text-muted border border-border"
                >
                    {icon}
                </div>
            )}
            <h3 className="text-base font-semibold text-text">{title}</h3>
            {description && (
                <p className="mt-1 max-w-md text-sm text-text-muted">{description}</p>
            )}
            {action && <div className="mt-5">{action}</div>}
        </div>
    );
}