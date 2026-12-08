import React from 'react';
import type { Metadata } from 'next';
import { TemplateCatalog } from '@/features/public/TemplateCatalog';
import { publicServerApi } from '@/lib/api/publicApi';

export const dynamic = 'force-dynamic';

export const metadata: Metadata = {
    title: 'Каталог шаблонів резюме — Resume Builder',
    description: 'Оберіть безкоштовний або Pro-шаблон резюме та почніть редагування онлайн.',
    alternates: { canonical: '/templates' },
};

export default async function TemplatesPage() {
    const templates = await publicServerApi.getTemplates();

    return (
        <div className="mx-auto max-w-7xl px-4 py-12 sm:px-6 lg:px-8">
            <div className="mb-8 max-w-2xl">
                <h1 className="text-3xl font-bold tracking-tight text-text sm:text-4xl">
                    Каталог шаблонів резюме
                </h1>
                <p className="mt-2 text-base text-text-muted">
                    Оберіть безкоштовний шаблон, щоб одразу відкрити редактор без реєстрації, або
                    ознайомтеся з преміум-оформленнями.
                </p>
            </div>

            <TemplateCatalog initialTemplates={templates ?? []} />
        </div>
    );
}