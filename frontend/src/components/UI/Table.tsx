import React from 'react';
import { cn } from '@/lib/cn';
import { Skeleton } from './Skeleton';

export interface TableColumn<T> {
    key: string;
    header: React.ReactNode;
    align?: 'left' | 'center' | 'right';
    render?: (row: T) => React.ReactNode;
}

export interface TableProps<T> {
    columns: TableColumn<T>[];
    data: T[];
    keyExtractor: (row: T, index: number) => string;
    loading?: boolean;
    skeletonRows?: number;
    emptyState?: React.ReactNode;
    ariaLabel?: string;
    className?: string;
}

const alignClasses = {
    left: 'text-left',
    center: 'text-center',
    right: 'text-right',
};

export function Table<T extends object>({
    columns,
    data,
    keyExtractor,
    loading = false,
    skeletonRows = 4,
    emptyState,
    ariaLabel = 'Таблиця даних',
    className,
}: TableProps<T>) {
    if (!loading && data.length === 0 && emptyState) {
        return <>{emptyState}</>;
    }

    return (
        <div
            className={cn(
                'w-full overflow-x-auto rounded-lg border border-border bg-surface shadow-sm',
                className
            )}
        >
            <table aria-label={ariaLabel} className="w-full border-collapse text-sm">
                <thead className="border-b border-border bg-surface-muted">
                    <tr>
                        {columns.map((col) => (
                            <th
                                key={col.key}
                                scope="col"
                                className={cn(
                                    'px-4 py-3 font-semibold text-text-muted whitespace-nowrap',
                                    alignClasses[col.align ?? 'left']
                                )}
                            >
                                {col.header}
                            </th>
                        ))}
                    </tr>
                </thead>
                <tbody className="divide-y divide-border">
                    {loading
                        ? Array.from({ length: skeletonRows }).map((_, rIdx) => (
                            <tr key={`skeleton-${rIdx}`}>
                                {columns.map((col) => (
                                    <td key={col.key} className="px-4 py-3">
                                        <Skeleton variant="text" className="h-4 w-24" />
                                    </td>
                                ))}
                            </tr>
                        ))
                        : data.map((row, rIdx) => (
                            <tr
                                key={keyExtractor(row, rIdx)}
                                className="hover:bg-surface-muted/60 transition-colors motion-reduce:transition-none"
                            >
                                {columns.map((col) => (
                                    <td
                                        key={col.key}
                                        className={cn(
                                            'px-4 py-3 text-text',
                                            alignClasses[col.align ?? 'left']
                                        )}
                                    >
                                        {col.render
                                            ? col.render(row)
                                            : ((row as Record<string, unknown>)[col.key] as React.ReactNode)}
                                    </td>
                                ))}
                            </tr>
                        ))}
                </tbody>
            </table>
        </div>
    );
}