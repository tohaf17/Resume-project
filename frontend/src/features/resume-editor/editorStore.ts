'use client';

import { create } from 'zustand';
import type {
    PhotoCroppingDto,
    ResumeBlockKey,
    ResumeContent,
    ResumeEducationItem,
    ResumeExperienceItem,
    ResumePersonalInfo,
} from '@/lib/api/types';
import {
    createEmptyResumeContent,
    DEFAULT_BLOCKS_ORDER,
} from './resumeSchema';

export type EditorMode = 'Guest' | 'User';
export type SaveStatus = 'Idle' | 'Saving' | 'Saved' | 'Error' | 'Conflict';

export interface ResumeEditorState {
    resumeId: string;
    mode: EditorMode;
    title: string;
    templateId: string;
    status: string;
    content: ResumeContent;
    language: 'uk' | 'en' | 'pl';
    colorScheme: string;
    fontFamily: string;
    blocksOrder: ResumeBlockKey[];
    photoUrl: string | null;
    photoCropping: PhotoCroppingDto | null;

    isDirty: boolean;
    revision: number;
    lastSavedAt: string | null;
    saveStatus: SaveStatus;
    saveError: string | null;
    expectedUpdatedAt: string | null;
    guestExpiresAt: string | null;
    publishedSlug: string | null;

    initializeEditor: (payload: {
        resumeId: string;
        mode: EditorMode;
        title?: string;
        templateId?: string;
        status?: string;
        content: ResumeContent;
        language?: 'uk' | 'en' | 'pl';
        colorScheme?: string;
        fontFamily?: string;
        blocksOrder?: ResumeBlockKey[];
        photoUrl?: string | null;
        expectedUpdatedAt?: string | null;
        guestExpiresAt?: string | null;
    }) => void;

    setTitle: (title: string) => void;
    updatePersonalInfo: (patch: Partial<ResumePersonalInfo>) => void;

    addExperience: () => void;
    updateExperience: (id: string, patch: Partial<ResumeExperienceItem>) => void;
    removeExperience: (id: string) => void;

    addEducation: () => void;
    updateEducation: (id: string, patch: Partial<ResumeEducationItem>) => void;
    removeEducation: (id: string) => void;

    setSkills: (skills: string[]) => void;

    setBlocksOrder: (blocksOrder: ResumeBlockKey[]) => void;
    setColorScheme: (colorScheme: string) => void;
    setFontFamily: (fontFamily: string) => void;
    setLanguage: (language: 'uk' | 'en' | 'pl') => void;
    setPhoto: (photoUrl: string | null, cropping: PhotoCroppingDto | null) => void;

    setSaveStatus: (
        status: SaveStatus,
        options?: {
            error?: string | null;
            lastSavedAt?: string | null;
            expectedUpdatedAt?: string | null;
            markCleanIfRevision?: number;
        }
    ) => void;

    setPublishedSlug: (slug: string | null) => void;
}

export const useResumeEditorStore = create<ResumeEditorState>((set) => ({
    resumeId: '',
    mode: 'Guest',
    title: 'Моє резюме',
    templateId: '',
    status: 'Draft',
    content: createEmptyResumeContent(),
    language: 'uk',
    colorScheme: 'blue',
    fontFamily: 'Inter',
    blocksOrder: [...DEFAULT_BLOCKS_ORDER],
    photoUrl: null,
    photoCropping: null,

    isDirty: false,
    revision: 0,
    lastSavedAt: null,
    saveStatus: 'Idle',
    saveError: null,
    expectedUpdatedAt: null,
    guestExpiresAt: null,
    publishedSlug: null,

    initializeEditor: (payload) =>
        set({
            resumeId: payload.resumeId,
            mode: payload.mode,
            title: payload.title || 'Моє резюме',
            templateId: payload.templateId || '',
            status: payload.status || 'Draft',
            content: payload.content,
            language: payload.language || 'uk',
            colorScheme: payload.colorScheme || 'blue',
            fontFamily: payload.fontFamily || 'Inter',
            blocksOrder: payload.blocksOrder?.length
                ? payload.blocksOrder
                : [...DEFAULT_BLOCKS_ORDER],
            photoUrl: payload.photoUrl ?? null,
            photoCropping: null,
            isDirty: false,
            revision: 0,
            lastSavedAt: payload.expectedUpdatedAt ?? null,
            saveStatus: 'Idle',
            saveError: null,
            expectedUpdatedAt: payload.expectedUpdatedAt ?? null,
            guestExpiresAt: payload.guestExpiresAt ?? null,
        }),

    setTitle: (title) =>
        set((s) => ({
            title,
            isDirty: true,
            revision: s.revision + 1,
        })),

    updatePersonalInfo: (patch) =>
        set((s) => ({
            content: {
                ...s.content,
                personalInfo: { ...s.content.personalInfo, ...patch },
            },
            isDirty: true,
            revision: s.revision + 1,
        })),

    addExperience: () =>
        set((s) => ({
            content: {
                ...s.content,
                experience: [
                    ...s.content.experience,
                    {
                        id: `exp-${Date.now()}`,
                        company: '',
                        position: '',
                        startDate: '',
                        endDate: '',
                        isCurrent: false,
                        description: '',
                    },
                ],
            },
            isDirty: true,
            revision: s.revision + 1,
        })),

    updateExperience: (id, patch) =>
        set((s) => ({
            content: {
                ...s.content,
                experience: s.content.experience.map((item) =>
                    item.id === id ? { ...item, ...patch } : item
                ),
            },
            isDirty: true,
            revision: s.revision + 1,
        })),

    removeExperience: (id) =>
        set((s) => ({
            content: {
                ...s.content,
                experience: s.content.experience.filter((item) => item.id !== id),
            },
            isDirty: true,
            revision: s.revision + 1,
        })),

    addEducation: () =>
        set((s) => ({
            content: {
                ...s.content,
                education: [
                    ...s.content.education,
                    {
                        id: `edu-${Date.now()}`,
                        institution: '',
                        degree: '',
                        fieldOfStudy: '',
                        startDate: '',
                        endDate: '',
                    },
                ],
            },
            isDirty: true,
            revision: s.revision + 1,
        })),

    updateEducation: (id, patch) =>
        set((s) => ({
            content: {
                ...s.content,
                education: s.content.education.map((item) =>
                    item.id === id ? { ...item, ...patch } : item
                ),
            },
            isDirty: true,
            revision: s.revision + 1,
        })),

    removeEducation: (id) =>
        set((s) => ({
            content: {
                ...s.content,
                education: s.content.education.filter((item) => item.id !== id),
            },
            isDirty: true,
            revision: s.revision + 1,
        })),

    setSkills: (skills) =>
        set((s) => ({
            content: {
                ...s.content,
                skills,
            },
            isDirty: true,
            revision: s.revision + 1,
        })),

    setBlocksOrder: (blocksOrder) =>
        set((s) => ({
            blocksOrder,
            isDirty: true,
            revision: s.revision + 1,
        })),

    setColorScheme: (colorScheme) =>
        set((s) => ({
            colorScheme,
            isDirty: true,
            revision: s.revision + 1,
        })),

    setFontFamily: (fontFamily) =>
        set((s) => ({
            fontFamily,
            isDirty: true,
            revision: s.revision + 1,
        })),

    setLanguage: (language) =>
        set((s) => ({
            language,
            isDirty: true,
            revision: s.revision + 1,
        })),

    setPhoto: (photoUrl, photoCropping) =>
        set({
            photoUrl,
            photoCropping,
        }),

    setSaveStatus: (saveStatus, options) =>
        set((s) => {
            const stillHasNewerEdits =
                typeof options?.markCleanIfRevision === 'number' &&
                s.revision > options.markCleanIfRevision;

            return {
                saveStatus,
                saveError: options?.error !== undefined ? options.error : s.saveError,
                lastSavedAt:
                    options?.lastSavedAt !== undefined ? options.lastSavedAt : s.lastSavedAt,
                expectedUpdatedAt:
                    options?.expectedUpdatedAt !== undefined
                        ? options.expectedUpdatedAt
                        : s.expectedUpdatedAt,
                isDirty:
                    typeof options?.markCleanIfRevision === 'number'
                        ? stillHasNewerEdits
                        : s.isDirty,
            };
        }),

    setPublishedSlug: (publishedSlug) =>
        set({
            publishedSlug,
            status: publishedSlug ? 'Published' : 'Draft',
        }),
}));
