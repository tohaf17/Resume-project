import React from 'react';
import { cn } from '@/lib/cn';

export interface SkeletonProps extends React.HTMLAttributes<HTMLDivElement> {
    variant?: 'text' | 'circular' | 'rectangular';
    lines?: number;
}

export function Skeleton({
    className,
    variant = 'rectangular',
    lines = 1,
    ...props
}: SkeletonProps) {
    const baseClass =
        'animate-pulse motion-reduce:animate-none bg-surface-muted border border-border/50';

    if (variant === 'text' && lines > 1) {
        return (
            <div className="flex flex-col gap-2" aria-hidden="true" {...props}>
                {Array.from({ length: lines }).map((_, idx) => (
                    <div
                        key={idx}
                        className={cn(
                            baseClass,
                            'h-4 rounded-sm',
                            idx === lines - 1 ? 'w-3/4' : 'w-full',
                            className
                        )}
                    />
                ))}
            </div>
        );
    }

    return (
        <div
            aria-hidden="true"
            className={cn(
                baseClass,
                variant === 'circular' && 'rounded-full',
                variant === 'text' && 'h-4 w-full rounded-sm',
                variant === 'rectangular' && 'rounded-md',
                className
            )}
            {...props}
        />
    );
}