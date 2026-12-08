import React, { Suspense } from 'react';
import Link from 'next/link';
import { Skeleton } from '@/components/UI';
import { TelegramLoginForm } from '@/features/auth/TelegramLoginForm';

export default function TelegramLoginPage() {
    return (
        <main className="min-h-screen flex flex-col items-center justify-center px-4 py-12 bg-surface-muted/40">
            <div className="w-full max-w-md mb-6 flex items-center justify-between text-sm">
                <Link href="/" className="font-semibold text-text hover:text-primary-hover">
                    ← На головну
                </Link>
                <Link href="/templates" className="text-text-muted hover:text-text">
                    Спробувати без входу
                </Link>
            </div>

            <Suspense
                fallback={
                    <div className="w-full max-w-md p-6 rounded-lg border border-border bg-surface">
                        <Skeleton variant="text" lines={4} />
                    </div>
                }
            >
                <TelegramLoginForm />
            </Suspense>

            <p className="mt-6 text-xs text-text-muted">
                Доступ для персоналу:{' '}
                <Link href="/admin/login" className="font-medium text-text hover:text-primary hover:underline">
                    Вхід для адміністратора
                </Link>
            </p>
        </main>
    );
}