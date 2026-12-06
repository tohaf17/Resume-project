'use client';

import React, { createContext, useCallback, useContext, useState } from 'react';
import { cn } from '@/lib/cn';

export type ToastVariant = 'info' | 'success' | 'warning' | 'error';

export interface ToastItem {
    id: string;
    title: string;
    description?: string;
    variant?: ToastVariant;
    durationMs?: number;
}

const variantClasses: Record<ToastVariant, string> = {
    info: 'border-border-strong bg-surface-elevated text-text',
    success: 'border-success bg-success-bg text-text',
    warning: 'border-warning bg-warning-bg text-text',
    error: 'border-error bg-error-bg text-text',
};

const dotClasses: Record<ToastVariant, string> = {
    info: 'bg-primary',
    success: 'bg-success',
    warning: 'bg-warning',
    error: 'bg-error',
};

export interface ToastBannerProps extends Omit<ToastItem, 'id' | 'durationMs'> {
    onDismiss?: () => void;
    closeLabel?: string;
}

export function ToastBanner({
    title,
    description,
    variant = 'info',
    onDismiss,
    closeLabel = 'Закрити сповіщення',
}: ToastBannerProps) {
    return (
        <div
            role={variant === 'error' ? 'alert' : 'status'}
            aria-live={variant === 'error' ? 'assertive' : 'polite'}
            className={cn(
                'flex items-start gap-3 rounded-lg border p-3.5 shadow-md text-sm',
                variantClasses[variant]
            )}
        >
            <span
                className={cn('mt-1.5 h-2.5 w-2.5 shrink-0 rounded-full', dotClasses[variant])}
                aria-hidden="true"
            />
            <div className="flex-1 min-w-0">
                <p className="font-medium text-text">{title}</p>
                {description && <p className="mt-0.5 text-xs text-text-muted">{description}</p>}
            </div>
            {onDismiss && (
                <button
                    type="button"
                    onClick={onDismiss}
                    aria-label={closeLabel}
                    className="rounded p-1 text-text-muted hover:text-text"
                >
                    <svg className="h-4 w-4" viewBox="0 0 20 20" fill="currentColor" aria-hidden="true">
                        <path d="M6.28 5.22a.75.75 0 00-1.06 1.06L8.94 10l-3.72 3.72a.75.75 0 101.06 1.06L10 11.06l3.72 3.72a.75.75 0 101.06-1.06L11.06 10l3.72-3.72a.75.75 0 00-1.06-1.06L10 8.94 6.28 5.22z" />
                    </svg>
                </button>
            )}
        </div>
    );
}

interface ToastContextValue {
    pushToast: (toast: Omit<ToastItem, 'id'>) => void;
    dismissToast: (id: string) => void;
}

const ToastContext = createContext<ToastContextValue | null>(null);

export function ToastProvider({ children }: { children: React.ReactNode }) {
    const [toasts, setToasts] = useState<ToastItem[]>([]);

    const dismissToast = useCallback((id: string) => {
        setToasts((prev) => prev.filter((t) => t.id !== id));
    }, []);

    const pushToast = useCallback(
        (toast: Omit<ToastItem, 'id'>) => {
            const id = `${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
            const duration = toast.durationMs ?? 4500;
            setToasts((prev) => [...prev, { ...toast, id }]);
            if (duration > 0) {
                window.setTimeout(() => dismissToast(id), duration);
            }
        },
        [dismissToast]
    );

    return (
        <ToastContext.Provider value={{ pushToast, dismissToast }}>
            {children}
            <div
                aria-label="Сповіщення"
                className="fixed bottom-4 right-4 z-50 flex flex-col gap-2 w-full max-w-sm pointer-events-none px-4 sm:px-0"
            >
                {toasts.map((t) => (
                    <div key={t.id} className="pointer-events-auto">
                        <ToastBanner
                            title={t.title}
                            description={t.description}
                            variant={t.variant}
                            onDismiss={() => dismissToast(t.id)}
                        />
                    </div>
                ))}
            </div>
        </ToastContext.Provider>
    );
}

export function useToast() {
    const ctx = useContext(ToastContext);
    if (!ctx) throw new Error('useToast must be used within ToastProvider');
    return ctx;
}