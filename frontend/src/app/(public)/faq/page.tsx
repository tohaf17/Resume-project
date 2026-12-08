import React from 'react';
import type { Metadata } from 'next';
import { StaticPageArticle } from '@/features/public/StaticPageArticle';
import { publicServerApi } from '@/lib/api/publicApi';

export const dynamic = 'force-dynamic';

export const metadata: Metadata = {
    title: 'Часті запитання (FAQ) — Resume Builder',
    description: 'Відповіді на поширені запитання про створення, збереження та експорт резюме.',
    alternates: { canonical: '/faq' },
};

export default async function FaqPage() {
    const page = await publicServerApi.getStaticPage('faq');

    return (
        <div className="mx-auto max-w-7xl px-4 py-12 sm:px-6 lg:px-8">
            <StaticPageArticle
                page={
                    page ?? {
                        slug: 'faq',
                        title: 'Часті запитання (FAQ)',
                        content:
                            'Чи можна створити резюме без реєстрації?\nТак. Оберіть будь-який безкоштовний шаблон у каталозі — система створить тимчасову гостьову чернетку, яку можна редагувати та завантажити у PDF.\n\nЯк зберегти чернетку назавжди?\nАвторизуйтеся через Telegram-бота — ваша поточна гостьова чернетка автоматично перенесеться в особистий кабінет.',
                        updatedAt: new Date().toISOString(),
                    }
                }
            />
        </div>
    );
}