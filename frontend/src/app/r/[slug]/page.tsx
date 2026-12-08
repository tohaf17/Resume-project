import React from 'react';
import type { Metadata } from 'next';
import Link from 'next/link';
import { notFound } from 'next/navigation';
import { ResumePreview } from '@/features/resume-editor/ResumePreview';
import {
    normalizeBlocksOrder,
    normalizeResumeContent,
    normalizeResumeLanguage,
} from '@/features/resume-editor/resumeSchema';
import { publicServerApi } from '@/lib/api/publicApi';
import { fetchPublicResumeServer } from '@/lib/api/resumeApi';

export const dynamic = 'force-dynamic';
export const revalidate = 0;

export async function generateMetadata({
    params,
}: {
    params: Promise<{ slug: string }>;
}): Promise<Metadata> {
    const { slug } = await params;
    const result = await fetchPublicResumeServer(slug);

    if (result.status !== 'ok') {
        return {
            title: 'Резюме не знайдено — Resume Builder',
            robots: { index: false, follow: false },
        };
    }

    const content = normalizeResumeContent(result.data.content);
    const fullName = content.personalInfo.fullName.trim();
    const jobTitle = content.personalInfo.jobTitle.trim();

    const safeTitle = fullName
        ? `${fullName}${jobTitle ? ` — ${jobTitle}` : ''} | CV`
        : result.data.title || 'Публічне резюме — Resume Builder';

    return {
        title: safeTitle,
        description: jobTitle
            ? `Професійне резюме: ${jobTitle}`
            : 'Публічна версія резюме, створена у Resume Builder.',
        robots: {
            index: false,
            follow: false,
        },
        openGraph: {
            title: safeTitle,
            description: 'Переглянути актуальну версію резюме',
            type: 'profile',
        },
    };
}

export default async function PublicResumeViewerPage({
    params,
}: {
    params: Promise<{ slug: string }>;
}) {
    const { slug } = await params;
    const [result, templates] = await Promise.all([
        fetchPublicResumeServer(slug),
        publicServerApi.getTemplates(),
    ]);

    if (result.status === 'not_found') {
        notFound();
    }

    if (result.status === 'error') {
        throw new Error('Сервіс тимчасово недоступний при завантаженні резюме.');
    }

    const resume = result.data;
    const content = normalizeResumeContent(resume.content);
    const blocksOrder = normalizeBlocksOrder(resume.blocksOrder);
    const language = normalizeResumeLanguage(resume.language);

    const matchedTemplate = (templates ?? []).find((t) => t.id === resume.templateId);
    const isTwoColumn = Boolean(
        matchedTemplate &&
        (matchedTemplate.isPremium ||
            /двоколонк|two-column|modern/i.test(matchedTemplate.name))
    );

    return (
        <div className="min-h-screen bg-slate-100 text-slate-900 print:bg-white">
            {/* Top bar (hidden when printing) */}
            <header className="border-b border-slate-200 bg-white px-4 py-3 print:hidden">
                <div className="mx-auto flex max-w-[794px] flex-wrap items-center justify-between gap-3">
                    <Link href="/" className="text-sm font-semibold text-slate-800 hover:text-blue-600">
                        Resume Builder
                    </Link>

                    <div className="flex items-center gap-3 text-xs text-slate-500">
                        <span>
                            Опубліковано:{' '}
                            {new Date(resume.publishedAt).toLocaleDateString('uk-UA')}
                        </span>
                        <Link
                            href="/templates"
                            className="rounded-md bg-blue-600 px-3 py-1.5 font-medium text-white hover:bg-blue-700"
                        >
                            Створити своє CV
                        </Link>
                    </div>
                </div>
            </header>

            <main className="px-4 py-8 print:p-0">
                <ResumePreview
                    content={content}
                    blocksOrder={blocksOrder}
                    colorScheme={resume.colorScheme}
                    fontFamily={resume.fontFamily}
                    language={language}
                    photoUrl={resume.photoUrl}
                    templateId={resume.templateId}
                    isTwoColumn={isTwoColumn}
                />
            </main>
        </div>
    );
}