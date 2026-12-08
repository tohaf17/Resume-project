import React from 'react';
import type { Metadata } from 'next';
import { StaticPageArticle } from '@/features/public/StaticPageArticle';
import { publicServerApi } from '@/lib/api/publicApi';

export const dynamic = 'force-dynamic';

export const metadata: Metadata = {
    title: 'Про сервіс — Resume Builder',
    description: 'Дізнайтеся більше про платформу Resume Builder та її можливості.',
    alternates: { canonical: '/about' },
};

export default async function AboutPage() {
    const page = await publicServerApi.getStaticPage('about');

    return (
        <div className="mx-auto max-w-7xl px-4 py-12 sm:px-6 lg:px-8">
            <StaticPageArticle
                page={
                    page ?? {
                        slug: 'about',
                        title: 'Про сервіс Resume Builder',
                        content:
                            'Resume Builder — сучасний онлайн-конструктор резюме, створений для швидкої підготовки структурованих CV із підтримкою експорту у PDF та Microsoft Word (.docx).\n\nВи можете почати заповнення документа без реєстрації у гостьовому режимі або увійти через Telegram, щоб зберігати версії резюме та ділитися публічним посиланням.',
                        updatedAt: new Date().toISOString(),
                    }
                }
            />
        </div>
    );
}