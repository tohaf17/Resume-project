import React from 'react';
import type { Metadata } from 'next';
import Link from 'next/link';
import {
    Badge,
    Button,
    Card,
    CardDescription,
    CardHeader,
    CardTitle,
} from '@/components/UI';
import { publicServerApi, resolveTemplatePreviewUrl } from '@/lib/api/publicApi';

export const dynamic = 'force-dynamic';

export const metadata: Metadata = {
    title: 'Resume Builder — Створіть професійне резюме онлайн',
    description:
        'Швидкий конструктор резюме з live-переглядом, сучасними шаблонами та експортом у PDF і DOCX.',
    alternates: { canonical: '/' },
};

export default async function LandingPage() {
    const [landing, templates] = await Promise.all([
        publicServerApi.getLanding(),
        publicServerApi.getTemplates(),
    ]);

    const ctaText = landing?.ctaText || 'Створити резюме безкоштовно';
    const ctaUrl = landing?.ctaUrl || '/templates';
    const shortDescription =
        landing?.shortDescription ||
        'Оберіть готовий шаблон, заповніть блоки в інтерактивному редакторі та завантажте актуальний файл у PDF або Word за кілька хвилин.';

    const featuredTemplates = (templates ?? []).slice(0, 3);

    return (
        <div>
            {/* Hero section */}
            <section className="border-b border-border bg-surface-muted/40">
                <div className="mx-auto max-w-7xl px-4 py-16 sm:px-6 sm:py-24 lg:px-8">
                    <div className="max-w-3xl">
                        <Badge variant="primary" className="mb-4">
                            Без реєстрації для старту • Експорт у PDF та DOCX
                        </Badge>
                        <h1 className="text-4xl font-bold tracking-tight text-text sm:text-5xl">
                            Професійне резюме за лічені хвилини
                        </h1>
                        <p className="mt-5 text-lg leading-relaxed text-text-muted">
                            {shortDescription}
                        </p>
                        <div className="mt-8 flex flex-wrap items-center gap-4">
                            <Link href={ctaUrl}>
                                <Button size="lg">{ctaText}</Button>
                            </Link>
                            <Link href="/pricing">
                                <Button variant="outline" size="lg">
                                    Переглянути тарифи
                                </Button>
                            </Link>
                        </div>
                    </div>
                </div>
            </section>

            {/* Key benefits */}
            <section className="mx-auto max-w-7xl px-4 py-16 sm:px-6 lg:px-8">
                <div className="grid grid-cols-1 gap-6 md:grid-cols-3">
                    <Card>
                        <CardHeader>
                            <CardTitle>WYSIWYG Live Preview</CardTitle>
                            <CardDescription>
                                Змінюйте порядок блоків, шрифти та акценти й бачте фінальний вигляд документа миттєво.
                            </CardDescription>
                        </CardHeader>
                    </Card>

                    <Card>
                        <CardHeader>
                            <CardTitle>PDF та DOCX в один клік</CardTitle>
                            <CardDescription>
                                Генеруйте акуратний PDF для відгуків або редагований Microsoft Word (.docx) під вимоги рекрутерів.
                            </CardDescription>
                        </CardHeader>
                    </Card>

                    <Card>
                        <CardHeader>
                            <CardTitle>Вхід через Telegram без паролів</CardTitle>
                            <CardDescription>
                                Почніть як гість, а потім збережіть чернетку в особистий кабінет за один код у Telegram.
                            </CardDescription>
                        </CardHeader>
                    </Card>
                </div>
            </section>

            {/* Featured templates */}
            {featuredTemplates.length > 0 && (
                <section className="border-t border-border bg-surface-muted/30">
                    <div className="mx-auto max-w-7xl px-4 py-16 sm:px-6 lg:px-8">
                        <div className="mb-8 flex items-end justify-between gap-4">
                            <div>
                                <h2 className="text-2xl font-bold text-text">Популярні шаблони</h2>
                                <p className="mt-1 text-sm text-text-muted">
                                    Оберіть дизайн під вашу спеціальність і почніть редагування.
                                </p>
                            </div>
                            <Link href="/templates">
                                <Button variant="outline" size="sm">
                                    Усі шаблони →
                                </Button>
                            </Link>
                        </div>

                        <div className="grid grid-cols-1 gap-6 sm:grid-cols-3">
                            {featuredTemplates.map((tpl) => {
                                const previewSrc = resolveTemplatePreviewUrl(tpl.previewImageUrl);
                                return (
                                    <Card key={tpl.id} interactive padding="none" className="overflow-hidden">
                                        <div className="aspect-[4/3] bg-surface-muted border-b border-border overflow-hidden">
                                            {previewSrc ? (
                                                // eslint-disable-next-line @next/next/no-img-element
                                                <img
                                                    src={previewSrc}
                                                    alt={tpl.name}
                                                    className="h-full w-full object-cover object-top"
                                                />
                                            ) : (
                                                <div className="flex h-full items-center justify-center text-sm text-text-muted">
                                                    {tpl.name}
                                                </div>
                                            )}
                                        </div>
                                        <div className="flex items-center justify-between p-4">
                                            <div>
                                                <p className="font-semibold text-text">{tpl.name}</p>
                                                <p className="text-xs text-text-muted">{tpl.category}</p>
                                            </div>
                                            <Badge variant={tpl.isPremium ? 'primary' : 'success'}>
                                                {tpl.isPremium ? 'Pro' : 'Free'}
                                            </Badge>
                                        </div>
                                    </Card>
                                );
                            })}
                        </div>
                    </div>
                </section>
            )}
        </div>
    );
}