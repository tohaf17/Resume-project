import React from 'react';
import type { Metadata } from 'next';
import Link from 'next/link';
import { Button, EmptyState } from '@/components/UI';

export const dynamic = 'force-dynamic';

export const metadata: Metadata = {
    title: 'Блог та поради з працевлаштування — Resume Builder',
    description: 'Корисні статті про складання резюме, супровідних листів та підготовку до співбесід.',
    alternates: { canonical: '/blog' },
};

export default function BlogPage() {
    return (
        <div className="mx-auto max-w-7xl px-4 py-12 sm:px-6 lg:px-8">
            <div className="mb-8 max-w-2xl">
                <h1 className="text-3xl font-bold tracking-tight text-text sm:text-4xl">
                    Блог та кар’єрні поради
                </h1>
                <p className="mt-2 text-base text-text-muted">
                    Практичні матеріали про оформлення резюме та проходження технічних інтерв’ю.
                </p>
            </div>

            <EmptyState
                title="Статті скоро з’являться"
                description="Розділ блогу готується до публікації. Поки що ви можете створити своє резюме у каталозі шаблонів."
                action={
                    <Link href="/templates">
                        <Button>Перейти до шаблонів</Button>
                    </Link>
                }
            />
        </div>
    );
}