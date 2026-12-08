import React from 'react';
import { cn } from '@/lib/cn';

export interface PaginationProps {
    page: number;
    totalPages: number;
    onPageChange: (page: number) => void;
    disabled?: boolean;
    ariaLabel?: string;
    className?: string;
}

function buildPages(current: number, total: number): Array<number | 'ellipsis'> {
    if (total <= 7) {
        return Array.from({ length: total }, (_, i) => i + 1);
    }
    if (current <= 3) {
        return [1, 2, 3, 4, 'ellipsis', total];
    }
    if (current >= total - 2) {
        return [1, 'ellipsis', total - 3, total - 2, total - 1, total];
    }
    return [1, 'ellipsis', current - 1, current, current + 1, 'ellipsis', total];
}

export function Pagination({
    page,
    totalPages,
    onPageChange,
    disabled = false,
    ariaLabel = 'Навігація по сторінках',
    className,
}: PaginationProps) {
    if (totalPages <= 1) return null;

    const items = buildPages(page, totalPages);

    return (
        <nav aria-label={ariaLabel} className={cn('flex items-center gap-1', className)}>
            <button
                type="button"
                disabled={disabled || page <= 1}
                onClick={() => onPageChange(page - 1)}
                aria-label="Попередня сторінка"
                className="h-9 px-3 rounded-md border border-border bg-surface text-sm text-text hover:bg-surface-muted disabled:opacity-50 disabled:pointer-events-none"
            >
                ←
            </button>

            {items.map((item, idx) =>
                item === 'ellipsis' ? (
                    <span
                        key={`el-${idx}`}
                        aria-hidden="true"
                        className="px-2 text-sm text-text-muted select-none"
                    >
                        …
                    </span>
                ) : (
                    <button
                        key={item}
                        type="button"
                        disabled={disabled}
                        aria-current={item === page ? 'page' : undefined}
                        onClick={() => onPageChange(item)}
                        className={cn(
                            'h-9 min-w-[2.25rem] px-2.5 rounded-md border text-sm font-medium transition-colors motion-reduce:transition-none',
                            'disabled:opacity-50 disabled:pointer-events-none',
                            item === page
                                ? 'border-primary bg-primary text-primary-foreground'
                                : 'border-border bg-surface text-text hover:bg-surface-muted'
                        )}
                    >
                        {item}
                    </button>
                )
            )}

            <button
                type="button"
                disabled={disabled || page >= totalPages}
                onClick={() => onPageChange(page + 1)}
                aria-label="Наступна сторінка"
                className="h-9 px-3 rounded-md border border-border bg-surface text-sm text-text hover:bg-surface-muted disabled:opacity-50 disabled:pointer-events-none"
            >
                →
            </button>
        </nav>
    );
}