'use client';

import React, { useEffect, useState } from 'react';
import type { ResumeBlockKey, ResumeContent } from '@/lib/api/types';
import { ResumePreview } from '@/features/resume-editor/ResumePreview';
import { DEFAULT_BLOCKS_ORDER } from '@/features/resume-editor/resumeSchema';

interface PrintPayload {
    title?: string;
    contentJson?: string;
    colorScheme?: string | null;
    fontFamily?: string | null;
    language?: string | null;
    blocksOrder?: string | null;
    photoUrl?: string | null;
}

declare global {
    interface Window {
        __RESUME_PRINT_PAYLOAD__?: PrintPayload;
    }
}

const VALID_BLOCKS: ResumeBlockKey[] = [
    'personalInfo',
    'experience',
    'education',
    'skills',
];

function parseBlocksOrder(raw?: string | null): ResumeBlockKey[] {
    if (!raw || !raw.trim()) return DEFAULT_BLOCKS_ORDER;

    let items: string[] = [];
    const trimmed = raw.trim();

    if (trimmed.startsWith('[')) {
        try {
            const parsed = JSON.parse(trimmed);
            if (Array.isArray(parsed)) {
                items = parsed.map(String);
            }
        } catch {
            items = [];
        }
    } else {
        items = trimmed.split(',').map((s) => s.trim());
    }

    const filtered = items.filter((key): key is ResumeBlockKey =>
        VALID_BLOCKS.includes(key as ResumeBlockKey)
    );

    return filtered.length > 0 ? filtered : DEFAULT_BLOCKS_ORDER;
}

function parseContent(rawJson?: string): ResumeContent {
    let parsed: Partial<ResumeContent> = {};
    if (rawJson) {
        try {
            parsed = JSON.parse(rawJson) as Partial<ResumeContent>;
        } catch {
            parsed = {};
        }
    }

    return {
        personalInfo: {
            fullName: parsed.personalInfo?.fullName ?? '',
            jobTitle: parsed.personalInfo?.jobTitle ?? '',
            email: parsed.personalInfo?.email ?? '',
            phone: parsed.personalInfo?.phone ?? '',
            location: parsed.personalInfo?.location ?? '',
            summary: parsed.personalInfo?.summary ?? '',
        },
        experience: Array.isArray(parsed.experience) ? parsed.experience : [],
        education: Array.isArray(parsed.education) ? parsed.education : [],
        skills: Array.isArray(parsed.skills) ? parsed.skills : [],
    };
}

function normalizeLanguage(lang?: string | null): 'uk' | 'en' | 'pl' {
    const normalized = lang?.trim().toLowerCase();
    if (normalized === 'en' || normalized === 'pl') return normalized;
    return 'uk';
}

export default function PrintResumePage() {
    const [payload, setPayload] = useState<PrintPayload | null>(null);

    useEffect(() => {
        setPayload(window.__RESUME_PRINT_PAYLOAD__ ?? {});
    }, []);

    if (!payload) {
        return null;
    }

    const content = parseContent(payload.contentJson);
    const blocksOrder = parseBlocksOrder(payload.blocksOrder);
    const language = normalizeLanguage(payload.language);

    return (
        <>
            <style>{`
                @media print {
                    body {
                        background: #ffffff !important;
                        margin: 0 !important;
                        padding: 0 !important;
                    }
                    header:not(#resume-print-area header),
                    nav,
                    footer {
                        display: none !important;
                    }
                    #resume-print-area .rounded-full:has(> img) {
                        aspect-ratio: 1 / 1 !important;
                        align-self: flex-start !important;
                        flex-shrink: 0 !important;
                    }
                    #resume-print-area .rounded-full img,
                    #resume-print-area img.rounded-full {
                        border-radius: 9999px !important;
                        clip-path: circle(50%) !important;
                    }
                }
            `}</style>

            <main data-resume-ready="true" className="bg-white min-h-screen">
                <ResumePreview
                    content={content}
                    blocksOrder={blocksOrder}
                    colorScheme={payload.colorScheme}
                    fontFamily={payload.fontFamily}
                    language={language}
                    photoUrl={payload.photoUrl}
                />
            </main>
        </>
    );
}