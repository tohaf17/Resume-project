'use client';

import React from 'react';
import Link from 'next/link';
import { Button } from '@/components/UI';

export default function PublicResumeErrorPage({
    reset,
}: {
    error: Error & { digest?: string };
    reset: () => void;
}) {
    return (
        <main className="min-h-screen flex flex-col items-center justify-center px-4 text-center bg-surface text-text">
            <p className="font-mono text-sm font-semibold text-error">503</p>
            <h1 className="mt-2 text-2xl font-bold">Не вдалося завантажити резюме</h1>
            <p className="mt-2 max-w-md text-sm text-text-muted">
                Виникла тимчасова помилка сервера під час отримання публічної версії документа.
            </p>
            <div className="mt-6 flex gap-3">
                <Button onClick={reset}>Спробувати ще раз</Button>
                <Link href="/">
                    <Button variant="outline">На головну</Button>
                </Link>
            </div>
        </main>
    );
}