import React from 'react';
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
}

export function ResumePreview({
    content,
    blocksOrder = DEFAULT_BLOCKS_ORDER,
    colorScheme = 'blue',
    fontFamily = 'Inter',
    language = 'uk',
    photoUrl,
}: ResumePreviewProps) {
    const palette = resolveColorScheme(colorScheme);
    const font = resolveFontFamily(fontFamily);
    const labels = RESUME_SECTION_LABELS[language] ?? RESUME_SECTION_LABELS.uk;
    const resolvedPhoto = resolveBackendAssetUrl(photoUrl);

    const { personalInfo, experience, education, skills } = content;

    const renderSection = (block: ResumeBlockKey) => {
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
                            <div key={item.id} className="flex flex-wrap items-baseline justify-between gap-2">
                                <div>
                                    <h3 className="text-sm font-bold text-slate-900">
                                        {item.institution || 'Навчальний заклад'}
                                    </h3>
                                    {(item.degree || item.fieldOfStudy) && (
                                        <p className="text-xs text-slate-600">
                                            {[item.degree, item.fieldOfStudy].filter(Boolean).join(' • ')}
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
            className="mx-auto w-full max-w-[794px] min-h-[1040px] bg-white text-slate-900 shadow-lg border border-slate-200 p-8 sm:p-12 print:max-w-none print:min-h-0 print:shadow-none print:border-none print:p-0"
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
            <div>{blocksOrder.map((blockKey) => renderSection(blockKey))}</div>
        </div>
    );
}