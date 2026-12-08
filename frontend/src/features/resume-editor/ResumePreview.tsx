'use client';

import React, { useEffect, useState } from 'react';
import { publicClientApi } from '@/lib/api/publicApi';
import { resolveBackendAssetUrl } from '@/lib/api/resumeApi';
import type { ResumeBlockKey, ResumeContent } from '@/lib/api/types';
import {
    DEFAULT_BLOCKS_ORDER,
    RESUME_SECTION_LABELS,
    resolveColorScheme,
    resolveFontFamily,
} from './resumeSchema';

export interface ResumePreviewProps {
    content: ResumeContent;
    blocksOrder?: ResumeBlockKey[];
    colorScheme?: string | null;
    fontFamily?: string | null;
    language?: 'uk' | 'en' | 'pl';
    photoUrl?: string | null;
    templateId?: string | null;
    isTwoColumn?: boolean;
}

const CONTACT_LABELS: Record<'uk' | 'en' | 'pl', string> = {
    uk: 'Контакти',
    en: 'Contacts',
    pl: 'Kontakt',
};

let cachedTwoColumnIds: Set<string> | null = null;

export function ResumePreview({
    content,
    blocksOrder = DEFAULT_BLOCKS_ORDER,
    colorScheme = 'blue',
    fontFamily = 'Inter',
    language = 'uk',
    photoUrl,
    templateId,
    isTwoColumn,
}: ResumePreviewProps) {
    const palette = resolveColorScheme(colorScheme);
    const font = resolveFontFamily(fontFamily);
    const labels = RESUME_SECTION_LABELS[language] ?? RESUME_SECTION_LABELS.uk;
    const resolvedPhoto = resolveBackendAssetUrl(photoUrl);

    const [detectedTwoColumn, setDetectedTwoColumn] = useState<boolean>(() => {
        if (!templateId || !cachedTwoColumnIds) return false;
        return cachedTwoColumnIds.has(templateId);
    });

    useEffect(() => {
        if (typeof isTwoColumn === 'boolean') return;
        if (!templateId) {
            setDetectedTwoColumn(false);
            return;
        }

        if (cachedTwoColumnIds) {
            setDetectedTwoColumn(cachedTwoColumnIds.has(templateId));
            return;
        }

        let cancelled = false;
        publicClientApi
            .getTemplates()
            .then((templates) => {
                if (cancelled) return;
                const proIds = new Set(
                    templates
                        .filter(
                            (t) =>
                                t.isPremium ||
                                /двоколонк|two-column|modern/i.test(t.name)
                        )
                        .map((t) => t.id)
                );
                cachedTwoColumnIds = proIds;
                setDetectedTwoColumn(proIds.has(templateId));
            })
            .catch(() => {
                // Залишаємо базовий рендер при помилці завантаження списку шаблонів
            });

        return () => {
            cancelled = true;
        };
    }, [templateId, isTwoColumn]);

    const useTwoColumnLayout =
        typeof isTwoColumn === 'boolean' ? isTwoColumn : detectedTwoColumn;

    const { personalInfo, experience, education, skills } = content;

    // =========================================================================
    // PRO ДВОКОЛОНКОВИЙ МАКЕТ («Сучасний двоколонковий»)
    // =========================================================================
    if (useTwoColumnLayout) {
        const sidebarBlocks = blocksOrder.filter(
            (b) => b === 'skills' || b === 'education'
        );
        const mainBlocks = blocksOrder.filter(
            (b) => b === 'personalInfo' || b === 'experience'
        );

        const initials = personalInfo.fullName
            .trim()
            .split(/\s+/)
            .slice(0, 2)
            .map((part) => part[0]?.toUpperCase() ?? '')
            .join('');

        return (
            <div
                id="resume-print-area"
                lang={language}
                style={{ fontFamily: font.cssFont }}
                className="mx-auto grid w-full max-w-[794px] min-h-[1123px] grid-cols-1 md:grid-cols-[260px_1fr] bg-white text-slate-900 shadow-lg border border-slate-200 overflow-hidden print:max-w-none print:min-h-[296.5mm] print:grid-cols-[260px_1fr] print:shadow-none print:border-none"
            >
                {/* Ліва контрастна колонка (Sidebar) */}
                <aside
                    className="flex flex-col gap-5 bg-slate-900 text-slate-100 p-6 border-t-4"
                    style={{ borderTopColor: palette.accent }}
                >
                    {/* Фото або монограма */}
                    <div className="flex flex-col items-center text-center">
                        {resolvedPhoto ? (
                            <div
                                style={{ borderColor: palette.accent, width: '96px', height: '96px' }}
                                className="box-border h-24 w-24 shrink-0 aspect-square overflow-hidden rounded-2xl border-2 shadow-md"
                            >
                                {/* eslint-disable-next-line @next/next/no-img-element */}
                                <img
                                    src={resolvedPhoto}
                                    alt={personalInfo.fullName || 'Фото профілю'}
                                    className="block h-full w-full rounded-[14px] object-cover [clip-path:inset(0_round_14px)]"
                                />
                            </div>
                        ) : (
                            <div
                                className="flex h-24 w-24 shrink-0 aspect-square items-center justify-center rounded-2xl border-2 bg-slate-800 text-2xl font-bold tracking-wider text-white"
                                style={{ borderColor: palette.accent }}
                            >
                                {initials || 'CV'}
                            </div>
                        )}
                    </div>

                    {/* Контакти */}
                    {(personalInfo.email || personalInfo.phone || personalInfo.location) && (
                        <section>
                            <h2
                                className="mb-2.5 text-[11px] font-bold uppercase tracking-[0.14em]"
                                style={{ color: palette.accent }}
                            >
                                {CONTACT_LABELS[language] ?? CONTACT_LABELS.uk}
                            </h2>
                            <ul className="flex flex-col gap-2 text-xs text-slate-300">
                                {personalInfo.email && (
                                    <li className="flex items-start gap-2.5 break-all">
                                        <svg
                                            className="mt-0.5 h-3.5 w-3.5 shrink-0"
                                            style={{ color: palette.accent }}
                                            viewBox="0 0 20 20"
                                            fill="currentColor"
                                            aria-hidden="true"
                                        >
                                            <path d="M3 4a2 2 0 00-2 2v1.161l8.441 4.221a1.25 1.25 0 001.118 0L19 7.162V6a2 2 0 00-2-2H3z" />
                                            <path d="M19 8.839l-7.77 3.885a2.75 2.75 0 01-2.46 0L1 8.839V14a2 2 0 002 2h14a2 2 0 002-2V8.839z" />
                                        </svg>
                                        <a href={`mailto:${personalInfo.email}`} className="hover:text-white">
                                            {personalInfo.email}
                                        </a>
                                    </li>
                                )}
                                {personalInfo.phone && (
                                    <li className="flex items-center gap-2.5">
                                        <svg
                                            className="h-3.5 w-3.5 shrink-0"
                                            style={{ color: palette.accent }}
                                            viewBox="0 0 20 20"
                                            fill="currentColor"
                                            aria-hidden="true"
                                        >
                                            <path
                                                fillRule="evenodd"
                                                d="M2 3.5A1.5 1.5 0 013.5 2h1.148a1.5 1.5 0 011.465 1.175l.716 3.223a1.5 1.5 0 01-1.052 1.767l-.933.267c-.41.117-.643.555-.48.95a11.542 11.542 0 006.254 6.254c.395.163.833-.07.95-.48l.267-.933a1.5 1.5 0 011.767-1.052l3.223.716A1.5 1.5 0 0118 15.352V16.5a1.5 1.5 0 01-1.5 1.5H15c-1.149 0-2.263-.15-3.326-.43A13.022 13.022 0 012.43 8.326 13.019 13.019 0 012 5V3.5z"
                                                clipRule="evenodd"
                                            />
                                        </svg>
                                        <a href={`tel:${personalInfo.phone}`} className="hover:text-white">
                                            {personalInfo.phone}
                                        </a>
                                    </li>
                                )}
                                {personalInfo.location && (
                                    <li className="flex items-start gap-2.5">
                                        <svg
                                            className="mt-0.5 h-3.5 w-3.5 shrink-0"
                                            style={{ color: palette.accent }}
                                            viewBox="0 0 20 20"
                                            fill="currentColor"
                                            aria-hidden="true"
                                        >
                                            <path
                                                fillRule="evenodd"
                                                d="M9.69 18.933l.003.001C9.89 19.02 10 19 10 19s.11.02.308-.066l.002-.001.006-.003.018-.008a5.741 5.741 0 00.281-.14c.186-.096.446-.24.757-.433.62-.384 1.445-.966 2.274-1.765C15.302 14.988 17 12.493 17 9A7 7 0 103 9c0 3.492 1.698 5.988 3.355 7.584a13.731 13.731 0 002.273 1.765 11.842 11.842 0 00.976.544l.062.029.018.008.006.003zM10 11.25a2.25 2.25 0 100-4.5 2.25 2.25 0 000 4.5z"
                                                clipRule="evenodd"
                                            />
                                        </svg>
                                        <span>{personalInfo.location}</span>
                                    </li>
                                )}
                            </ul>
                        </section>
                    )}

                    {/* Секції сайдбару (Навички та Освіта) */}
                    {sidebarBlocks.map((block) => {
                        if (block === 'skills' && skills.length > 0) {
                            return (
                                <section key="skills">
                                    <h2
                                        className="mb-2.5 text-[11px] font-bold uppercase tracking-[0.14em]"
                                        style={{ color: palette.accent }}
                                    >
                                        {labels.skills}
                                    </h2>
                                    <div className="flex flex-wrap gap-1.5">
                                        {skills.map((skill, idx) => (
                                            <span
                                                key={`${skill}-${idx}`}
                                                className="rounded-md border border-slate-700 bg-slate-800/90 px-2.5 py-1 text-[11px] font-medium text-slate-100"
                                            >
                                                {skill}
                                            </span>
                                        ))}
                                    </div>
                                </section>
                            );
                        }

                        if (block === 'education' && education.length > 0) {
                            return (
                                <section key="education">
                                    <h2
                                        className="mb-2.5 text-[11px] font-bold uppercase tracking-[0.14em]"
                                        style={{ color: palette.accent }}
                                    >
                                        {labels.education}
                                    </h2>
                                    <div className="flex flex-col gap-3">
                                        {education.map((item) => (
                                            <div
                                                key={item.id}
                                                className="border-l-2 border-slate-700 pl-3"
                                            >
                                                <h3 className="text-xs font-bold leading-snug text-white">
                                                    {item.institution || 'Навчальний заклад'}
                                                </h3>
                                                {(item.degree || item.fieldOfStudy) && (
                                                    <p className="mt-0.5 text-[11px] text-slate-300">
                                                        {[item.degree, item.fieldOfStudy]
                                                            .filter(Boolean)
                                                            .join(' • ')}
                                                    </p>
                                                )}
                                                {(item.startDate || item.endDate) && (
                                                    <p className="mt-1 text-[10px] font-medium text-slate-400">
                                                        {[item.startDate, item.endDate]
                                                            .filter(Boolean)
                                                            .join(' — ')}
                                                    </p>
                                                )}
                                            </div>
                                        ))}
                                    </div>
                                </section>
                            );
                        }

                        return null;
                    })}
                </aside>

                {/* Права основна колонка */}
                <main className="flex flex-col p-7 sm:p-8">
                    {/* Заголовок профілю */}
                    <header className="mb-5 pb-4 border-b border-slate-200">
                        <h1 className="text-2xl font-extrabold tracking-tight text-slate-900">
                            {personalInfo.fullName.trim() || 'Ваше Ім’я та Прізвище'}
                        </h1>

                        {personalInfo.jobTitle && (
                            <p
                                className="mt-1 text-sm font-bold uppercase tracking-[0.08em]"
                                style={{ color: palette.accent }}
                            >
                                {personalInfo.jobTitle}
                            </p>
                        )}

                        <div
                            className="mt-2.5 h-1 w-14 rounded-full"
                            style={{ backgroundColor: palette.accent }}
                        />
                    </header>

                    {/* Основні секції (Summary та Досвід роботи) */}
                    <div className="flex flex-col gap-5">
                        {mainBlocks.map((block) => {
                            if (block === 'personalInfo' && personalInfo.summary.trim()) {
                                return (
                                    <section key="personalInfo">
                                        <h2 className="mb-2 flex items-center gap-2 text-xs font-extrabold uppercase tracking-[0.12em] text-slate-900">
                                            <span
                                                className="h-2 w-2 rounded-full"
                                                style={{ backgroundColor: palette.accent }}
                                            />
                                            {labels.summary}
                                        </h2>
                                        <p
                                            className="border-l-2 pl-3.5 text-xs sm:text-[13px] leading-relaxed text-slate-700 whitespace-pre-line"
                                            style={{ borderColor: palette.accent }}
                                        >
                                            {personalInfo.summary}
                                        </p>
                                    </section>
                                );
                            }

                            if (block === 'experience' && experience.length > 0) {
                                return (
                                    <section key="experience">
                                        <h2 className="mb-3 flex items-center gap-2 text-xs font-extrabold uppercase tracking-[0.12em] text-slate-900">
                                            <span
                                                className="h-2 w-2 rounded-full"
                                                style={{ backgroundColor: palette.accent }}
                                            />
                                            {labels.experience}
                                        </h2>

                                        <div className="relative ml-1.5 border-l-2 border-slate-200 pl-5 flex flex-col gap-4">
                                            {experience.map((item) => (
                                                <div key={item.id} className="relative">
                                                    {/* Маркер на таймлайні */}
                                                    <span
                                                        className="absolute -left-[25px] top-1 h-2.5 w-2.5 rounded-full ring-4 ring-white"
                                                        style={{ backgroundColor: palette.accent }}
                                                    />

                                                    <div className="flex flex-wrap items-start justify-between gap-2">
                                                        <div>
                                                            <h3 className="text-sm font-bold text-slate-900">
                                                                {item.position || 'Посада'}
                                                            </h3>
                                                            <p
                                                                className="text-xs font-semibold"
                                                                style={{ color: palette.accent }}
                                                            >
                                                                {item.company || 'Компанія'}
                                                            </p>
                                                        </div>

                                                        {(item.startDate ||
                                                            item.endDate ||
                                                            item.isCurrent) && (
                                                                <span className="rounded-full bg-slate-100 px-2.5 py-0.5 text-[11px] font-medium text-slate-600">
                                                                    {item.startDate}
                                                                    {(item.startDate ||
                                                                        item.endDate ||
                                                                        item.isCurrent) &&
                                                                        ' — '}
                                                                    {item.isCurrent
                                                                        ? labels.present
                                                                        : item.endDate}
                                                                </span>
                                                            )}
                                                    </div>

                                                    {item.description && (
                                                        <p className="mt-1.5 text-xs leading-relaxed text-slate-600 whitespace-pre-line">
                                                            {item.description}
                                                        </p>
                                                    )}
                                                </div>
                                            ))}
                                        </div>
                                    </section>
                                );
                            }

                            return null;
                        })}
                    </div>
                </main>
            </div>
        );
    }

    // =========================================================================
    // БАЗОВИЙ ОДНОКОЛОНКОВИЙ МАКЕТ (Free)
    // =========================================================================
    const renderClassicSection = (block: ResumeBlockKey) => {
        if (block === 'personalInfo') {
            if (!personalInfo.summary.trim()) return null;
            return (
                <section key="personalInfo" className="mb-6">
                    <h2
                        className="text-xs font-bold uppercase tracking-wider pb-1 mb-2 border-b"
                        style={{ color: palette.accent, borderColor: palette.accent }}
                    >
                        {labels.summary}
                    </h2>
                    <p className="text-sm leading-relaxed text-slate-700 whitespace-pre-line">
                        {personalInfo.summary}
                    </p>
                </section>
            );
        }

        if (block === 'experience') {
            if (experience.length === 0) return null;
            return (
                <section key="experience" className="mb-6">
                    <h2
                        className="text-xs font-bold uppercase tracking-wider pb-1 mb-3 border-b"
                        style={{ color: palette.accent, borderColor: palette.accent }}
                    >
                        {labels.experience}
                    </h2>
                    <div className="flex flex-col gap-4">
                        {experience.map((item) => (
                            <div key={item.id}>
                                <div className="flex flex-wrap items-baseline justify-between gap-2">
                                    <div>
                                        <h3 className="text-sm font-bold text-slate-900">
                                            {item.position || 'Посада'}
                                        </h3>
                                        <p className="text-xs font-medium text-slate-600">
                                            {item.company || 'Компанія'}
                                        </p>
                                    </div>
                                    {(item.startDate || item.endDate || item.isCurrent) && (
                                        <span className="text-xs text-slate-500">
                                            {item.startDate}
                                            {(item.startDate || item.endDate || item.isCurrent) && ' — '}
                                            {item.isCurrent ? labels.present : item.endDate}
                                        </span>
                                    )}
                                </div>
                                {item.description && (
                                    <p className="mt-1.5 text-xs leading-relaxed text-slate-700 whitespace-pre-line">
                                        {item.description}
                                    </p>
                                )}
                            </div>
                        ))}
                    </div>
                </section>
            );
        }

        if (block === 'education') {
            if (education.length === 0) return null;
            return (
                <section key="education" className="mb-6">
                    <h2
                        className="text-xs font-bold uppercase tracking-wider pb-1 mb-3 border-b"
                        style={{ color: palette.accent, borderColor: palette.accent }}
                    >
                        {labels.education}
                    </h2>
                    <div className="flex flex-col gap-3">
                        {education.map((item) => (
                            <div
                                key={item.id}
                                className="flex flex-wrap items-baseline justify-between gap-2"
                            >
                                <div>
                                    <h3 className="text-sm font-bold text-slate-900">
                                        {item.institution || 'Навчальний заклад'}
                                    </h3>
                                    {(item.degree || item.fieldOfStudy) && (
                                        <p className="text-xs text-slate-600">
                                            {[item.degree, item.fieldOfStudy]
                                                .filter(Boolean)
                                                .join(' • ')}
                                        </p>
                                    )}
                                </div>
                                {(item.startDate || item.endDate) && (
                                    <span className="text-xs text-slate-500">
                                        {[item.startDate, item.endDate].filter(Boolean).join(' — ')}
                                    </span>
                                )}
                            </div>
                        ))}
                    </div>
                </section>
            );
        }

        if (block === 'skills') {
            if (skills.length === 0) return null;
            return (
                <section key="skills" className="mb-4">
                    <h2
                        className="text-xs font-bold uppercase tracking-wider pb-1 mb-2.5 border-b"
                        style={{ color: palette.accent, borderColor: palette.accent }}
                    >
                        {labels.skills}
                    </h2>
                    <div className="flex flex-wrap gap-1.5">
                        {skills.map((skill, idx) => (
                            <span
                                key={`${skill}-${idx}`}
                                className="rounded px-2.5 py-0.5 text-xs font-medium"
                                style={{
                                    backgroundColor: palette.accentSoft,
                                    color: palette.headerText,
                                }}
                            >
                                {skill}
                            </span>
                        ))}
                    </div>
                </section>
            );
        }

        return null;
    };

    return (
        <div
            id="resume-print-area"
            lang={language}
            style={{ fontFamily: font.cssFont }}
            className="mx-auto w-full max-w-[794px] min-h-[1040px] bg-white text-slate-900 shadow-lg border border-slate-200 p-8 sm:p-12 print:max-w-none print:min-h-0 print:shadow-none print:border-none print:p-12"
        >
            {/* Header block */}
            <header
                className="flex items-start justify-between gap-6 pb-6 mb-6 border-b-2"
                style={{ borderColor: palette.accent }}
            >
                <div className="min-w-0 flex-1">
                    <h1
                        className="text-2xl sm:text-3xl font-bold tracking-tight"
                        style={{ color: palette.headerText }}
                    >
                        {personalInfo.fullName.trim() || 'Ваше Ім’я та Прізвище'}
                    </h1>

                    {personalInfo.jobTitle && (
                        <p className="mt-1 text-base font-medium" style={{ color: palette.accent }}>
                            {personalInfo.jobTitle}
                        </p>
                    )}

                    <div className="mt-3 flex flex-wrap gap-x-4 gap-y-1 text-xs text-slate-600">
                        {personalInfo.email && (
                            <a href={`mailto:${personalInfo.email}`} className="hover:underline">
                                {personalInfo.email}
                            </a>
                        )}
                        {personalInfo.phone && (
                            <a href={`tel:${personalInfo.phone}`} className="hover:underline">
                                {personalInfo.phone}
                            </a>
                        )}
                        {personalInfo.location && <span>{personalInfo.location}</span>}
                    </div>
                </div>

                {resolvedPhoto && (
                    <div
                        className="h-20 w-20 sm:h-24 sm:w-24 shrink-0 overflow-hidden rounded-full border-2"
                        style={{ borderColor: palette.accent }}
                    >
                        {/* eslint-disable-next-line @next/next/no-img-element */}
                        <img
                            src={resolvedPhoto}
                            alt={personalInfo.fullName || 'Фото профілю'}
                            className="h-full w-full rounded-full object-cover [clip-path:circle(50%)]"
                        />
                    </div>
                )}
            </header>

            {/* Ordered resume sections */}
            <div>{blocksOrder.map((blockKey) => renderClassicSection(blockKey))}</div>
        </div>
    );
}