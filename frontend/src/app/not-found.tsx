import React from 'react';
import Link from 'next/link';
import { Button } from '@/components/UI';

export default function NotFoundPage() {
    return (
        <main className="min-h-screen flex flex-col items-center justify-center px-4 text-center bg-surface text-text">
            <p className="font-mono text-sm font-semibold text-primary-hover">404</p>
            <h1 className="mt-2 text-3xl font-bold tracking-tight">Сторінку не знайдено</h1>
            <p className="mt-2 max-w-md text-sm text-text-muted">
                Перевірте правильність адреси або поверніться на головну сторінку сервісу.
            </p>
            <div className="mt-6 flex gap-3">
                <Link href="/">
                    <Button>На головну</Button>
                </Link>
                <Link href="/templates">
                    <Button variant="outline">Каталог шаблонів</Button>
                </Link>
            </div>
        </main>
    );
}