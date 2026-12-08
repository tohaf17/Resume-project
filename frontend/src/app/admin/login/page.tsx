import React, { Suspense } from 'react';
import Link from 'next/link';
import { Skeleton } from '@/components/UI';
import { AdminLoginForm } from '@/features/auth/AdminLoginForm';

export default function AdminLoginPage() {
    return (
        <main className="min-h-screen flex flex-col items-center justify-center px-4 py-12 bg-surface-muted/40">
            <div className="w-full max-w-md mb-6 flex items-center justify-between text-sm">
                <Link href="/" className="font-semibold text-text hover:text-primary-hover">
                    ← На головну
                </Link>
                <span className="text-xs text-text-muted">Restricted Area</span>
            </div>

            <Suspense
                fallback={
                    <div className="w-full max-w-md p-6 rounded-lg border border-border bg-surface">
                        <Skeleton variant="text" lines={4} />
                    </div>
                }
            >
                <AdminLoginForm />
            </Suspense>
        </main>
    );
}
