import React from 'react';
import type { StaticPageDetailsResponse } from '@/lib/api/types';

export interface StaticPageArticleProps {
    page: StaticPageDetailsResponse;
}

export function StaticPageArticle({ page }: StaticPageArticleProps) {
    const paragraphs = page.content
        .split(/\n{2,}/)
        .map((p) => p.trim())
        .filter(Boolean);

    return (
        <article className="mx-auto max-w-3xl">
            <header className="mb-8 border-b border-border pb-6">
                <h1 className="text-3xl font-bold tracking-tight text-text sm:text-4xl">
                    {page.title}
                </h1>
                <p className="mt-2 text-xs text-text-muted">
                    Оновлено: {new Date(page.updatedAt).toLocaleDateString('uk-UA')}
                </p>
            </header>

            <div className="flex flex-col gap-4 text-base leading-relaxed text-text">
                {paragraphs.map((paragraph, idx) => (
                    <p key={idx} className="whitespace-pre-line">
                        {paragraph}
                    </p>
                ))}
            </div>
        </article>
    );
}