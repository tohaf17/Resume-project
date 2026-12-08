'use client';

import React, { useEffect, useId, useRef } from 'react';
import { cn } from '@/lib/cn';

export type ModalSize = 'sm' | 'md' | 'lg';

export interface ModalProps {
    open: boolean;
    onClose: () => void;
    title: string;
    description?: string;
    size?: ModalSize;
    closeOnOverlayClick?: boolean;
    closeLabel?: string;
    footer?: React.ReactNode;
    children: React.ReactNode;
}

const sizeClasses: Record<ModalSize, string> = {
    sm: 'max-w-md',
    md: 'max-w-lg',
    lg: 'max-w-2xl',
};

const FOCUSABLE_SELECTORS =
    'a[href], button:not([disabled]), textarea:not([disabled]), input:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])';

export function Modal({
    open,
    onClose,
    title,
    description,
    size = 'md',
    closeOnOverlayClick = true,
    closeLabel = 'Закрити вікно',
    footer,
    children,
}: ModalProps) {
    const titleId = useId();
    const descId = useId();
    const dialogRef = useRef<HTMLDivElement>(null);
    const previousFocusRef = useRef<HTMLElement | null>(null);

    useEffect(() => {
        if (!open) return;

        previousFocusRef.current = document.activeElement as HTMLElement | null;
        const originalOverflow = document.body.style.overflow;
        document.body.style.overflow = 'hidden';

        const focusable = dialogRef.current?.querySelectorAll<HTMLElement>(FOCUSABLE_SELECTORS);
        focusable?.[0]?.focus();

        const handleKeyDown = (e: KeyboardEvent) => {
            if (e.key === 'Escape') {
                e.stopPropagation();
                onClose();
                return;
            }

            if (e.key === 'Tab' && dialogRef.current) {
                const nodes = Array.from(
                    dialogRef.current.querySelectorAll<HTMLElement>(FOCUSABLE_SELECTORS)
                );
                if (nodes.length === 0) {
                    e.preventDefault();
                    return;
                }
                const first = nodes[0];
                const last = nodes[nodes.length - 1];

                if (e.shiftKey && document.activeElement === first) {
                    e.preventDefault();
                    last.focus();
                } else if (!e.shiftKey && document.activeElement === last) {
                    e.preventDefault();
                    first.focus();
                }
            }
        };

        document.addEventListener('keydown', handleKeyDown);
        return () => {
            document.removeEventListener('keydown', handleKeyDown);
            document.body.style.overflow = originalOverflow;
            previousFocusRef.current?.focus();
        };
    }, [open, onClose]);

    if (!open) return null;

    return (
        <div
            className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/50 backdrop-blur-[1px]"
            onMouseDown={(e) => {
                if (closeOnOverlayClick && e.target === e.currentTarget) {
                    onClose();
                }
            }}
        >
            <div
                ref={dialogRef}
                role="dialog"
                aria-modal="true"
                aria-labelledby={titleId}
                aria-describedby={description ? descId : undefined}
                className={cn(
                    'w-full rounded-xl border border-border bg-surface-elevated text-text shadow-lg',
                    'flex flex-col max-h-[90vh]',
                    sizeClasses[size]
                )}
            >
                <div className="flex items-start justify-between gap-4 border-b border-border px-6 py-4">
                    <div>
                        <h2 id={titleId} className="text-lg font-semibold text-text">
                            {title}
                        </h2>
                        {description && (
                            <p id={descId} className="mt-1 text-sm text-text-muted">
                                {description}
                            </p>
                        )}
                    </div>
                    <button
                        type="button"
                        onClick={onClose}
                        aria-label={closeLabel}
                        className="rounded-md p-1.5 text-text-muted hover:bg-surface-muted hover:text-text"
                    >
                        <svg className="h-5 w-5" viewBox="0 0 20 20" fill="currentColor" aria-hidden="true">
                            <path d="M6.28 5.22a.75.75 0 00-1.06 1.06L8.94 10l-3.72 3.72a.75.75 0 101.06 1.06L10 11.06l3.72 3.72a.75.75 0 101.06-1.06L11.06 10l3.72-3.72a.75.75 0 00-1.06-1.06L10 8.94 6.28 5.22z" />
                        </svg>
                    </button>
                </div>

                <div className="overflow-y-auto px-6 py-4 text-sm">{children}</div>

                {footer && (
                    <div className="flex items-center justify-end gap-2 border-t border-border px-6 py-3 bg-surface-muted/50 rounded-b-xl">
                        {footer}
                    </div>
                )}
            </div>
        </div>
    );
}