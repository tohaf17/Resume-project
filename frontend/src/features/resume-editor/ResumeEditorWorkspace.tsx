'use client';

import React, { useEffect, useState } from 'react';
import Link from 'next/link';
import { useRouter } from 'next/navigation';
import {
    Badge,
    Button,
    Card,
    FileUpload,
    Input,
    Modal,
    Select,
    ToastBanner,
    useToast,
} from '@/components/UI';
import { useAuthStore } from '@/features/auth/authStore';
import { resumeEditorApi } from '@/lib/api/resumeApi';
import { ApiError, type PhotoCroppingDto, type ResumeBlockKey } from '@/lib/api/types';
import { useResumeEditorStore } from './editorStore';
import { PhotoCropModal } from './PhotoCropModal';
import { ResumePreview } from './ResumePreview';
import {
    COLOR_SCHEMES,
    FONT_FAMILIES,
    normalizeBlocksOrder,
    normalizeResumeContent,
    normalizeResumeLanguage,
} from './resumeSchema';
import { SortableBlocksManager } from './SortableBlocksManager';
import { getGuestDraftLocalKey, useAutosaveAndExport } from './useAutosaveAndExport';

export interface ResumeEditorWorkspaceProps {
    resumeId: string;
    initialMode: 'Guest' | 'User';
}

type EditorTab = 'content' | 'design' | 'photo';

export function ResumeEditorWorkspace({
    resumeId,
    initialMode,
}: ResumeEditorWorkspaceProps) {
    const router = useRouter();
    const { pushToast } = useToast();

    const hydrateAuth = useAuthStore((s) => s.hydrateFromSessionStorage);
    const isAuthInitialized = useAuthStore((s) => s.isInitialized);
    const refreshToken = useAuthStore((s) => s.refreshToken);

    const state = useResumeEditorStore();
    const { flushAutosave, saveExplicit, exportDocument } = useAutosaveAndExport();

    const [activeTab, setActiveTab] = useState<EditorTab>('content');
    const [loadingInitial, setLoadingInitial] = useState(true);
    const [loadError, setLoadError] = useState<string | null>(null);

    const [newSkill, setNewSkill] = useState('');
    const [exportingFormat, setExportingFormat] = useState<'pdf' | 'docx' | null>(null);
    const [publishing, setPublishing] = useState(false);
    const [publishedUrlModal, setPublishedUrlModal] = useState<string | null>(null);

    // Photo crop modal state
    const [rawImageSrc, setRawImageSrc] = useState<string | null>(null);
    const [selectedFile, setSelectedFile] = useState<File | null>(null);
    const [uploadingPhoto, setUploadingPhoto] = useState(false);

    useEffect(() => {
        hydrateAuth();
    }, [hydrateAuth]);

    const loadResumeData = React.useCallback(async () => {
        setLoadingInitial(true);
        setLoadError(null);

        try {
            if (initialMode === 'Guest') {
                const rawLocal =
                    typeof window !== 'undefined'
                        ? localStorage.getItem(getGuestDraftLocalKey(resumeId))
                        : null;

                if (rawLocal) {
                    const parsed = JSON.parse(rawLocal);
                    if (parsed.expiresAt && Date.parse(parsed.expiresAt) < Date.now()) {
                        localStorage.removeItem(getGuestDraftLocalKey(resumeId));
                        setLoadError('Термін дії цієї гостьової чернетки минув.');
                        setLoadingInitial(false);
                        return;
                    }

                    state.initializeEditor({
                        resumeId,
                        mode: 'Guest',
                        title: parsed.title || 'Гостьове резюме',
                        templateId: parsed.templateId || '',
                        content: normalizeResumeContent(parsed.content),
                        language: normalizeResumeLanguage(parsed.language),
                        colorScheme: parsed.colorScheme || 'blue',
                        fontFamily: parsed.fontFamily || 'Inter',
                        blocksOrder: normalizeBlocksOrder(parsed.blocksOrder),
                        guestExpiresAt: parsed.expiresAt ?? null,
                    });
                } else {
                    state.initializeEditor({
                        resumeId,
                        mode: 'Guest',
                        title: 'Гостьове резюме',
                        content: normalizeResumeContent(null),
                    });
                }
                setLoadingInitial(false);
                return;
            }

            // User mode
            if (!isAuthInitialized) return;
            if (!refreshToken) {
                router.replace(`/auth/login?returnUrl=${encodeURIComponent(`/editor/${resumeId}`)}`);
                return;
            }

            const details = await resumeEditorApi.getResumeById(resumeId);
            state.initializeEditor({
                resumeId: details.id,
                mode: 'User',
                title: details.title,
                templateId: details.templateId,
                status: details.status,
                content: normalizeResumeContent(details.content),
                language: normalizeResumeLanguage(details.language),
                colorScheme: details.colorScheme || 'blue',
                fontFamily: details.fontFamily || 'Inter',
                blocksOrder: normalizeBlocksOrder(details.blocksOrder),
                photoUrl: details.photoUrl ?? null,
                expectedUpdatedAt: details.updatedAt,
            });
        } catch (err) {
            if (err instanceof ApiError && err.status === 401) {
                router.replace(`/auth/login?returnUrl=${encodeURIComponent(`/editor/${resumeId}`)}`);
                return;
            }
            setLoadError(
                err instanceof Error ? err.message : 'Не вдалося завантажити резюме.'
            );
        } finally {
            setLoadingInitial(false);
        }
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [resumeId, initialMode, isAuthInitialized, refreshToken, router]);

    useEffect(() => {
        void loadResumeData();
    }, [loadResumeData]);

    // === Customization handlers ===
    const handleColorChange = async (colorScheme: string) => {
        const scheme = COLOR_SCHEMES[colorScheme];
        if (state.mode === 'Guest' && scheme?.isPro) {
            pushToast({
                variant: 'warning',
                title: 'Доступно у Pro-тарифі',
                description: 'Увійдіть та оформіть підписку, щоб використовувати Pro-кольори.',
            });
            return;
        }

        const previousColor = state.colorScheme;
        state.setColorScheme(colorScheme);
        if (state.mode === 'Guest') {
            void flushAutosave();
            return;
        }
        try {
            const updated = await resumeEditorApi.updateColor(state.resumeId, colorScheme);
            state.setSaveStatus('Saved', {
                expectedUpdatedAt: updated.updatedAt,
                markCleanIfRevision: useResumeEditorStore.getState().revision,
            });
        } catch (err) {
            state.setColorScheme(previousColor);
            if (err instanceof ApiError && err.status === 403) {
                pushToast({
                    variant: 'warning',
                    title: 'Доступно у Pro-тарифі',
                    description: 'Ця кольорова схема потребує активної підписки.',
                });
            } else {
                pushToast({ variant: 'error', title: 'Не вдалося зберегти колір' });
            }
        }
    };

    const handleFontChange = async (fontFamily: string) => {
        const font = FONT_FAMILIES[fontFamily];
        if (state.mode === 'Guest' && font?.isPro) {
            pushToast({
                variant: 'warning',
                title: 'Доступно у Pro-тарифі',
                description: 'Увійдіть та оформіть підписку, щоб використовувати Pro-шрифти.',
            });
            return;
        }

        const previousFont = state.fontFamily;
        state.setFontFamily(fontFamily);
        if (state.mode === 'Guest') {
            void flushAutosave();
            return;
        }
        try {
            const updated = await resumeEditorApi.updateFont(state.resumeId, fontFamily);
            state.setSaveStatus('Saved', {
                expectedUpdatedAt: updated.updatedAt,
                markCleanIfRevision: useResumeEditorStore.getState().revision,
            });
        } catch (err) {
            state.setFontFamily(previousFont);
            if (err instanceof ApiError && err.status === 403) {
                pushToast({
                    variant: 'warning',
                    title: 'Доступно у Pro-тарифі',
                    description: 'Цей шрифт доступний для користувачів із підпискою.',
                });
            } else {
                pushToast({ variant: 'error', title: 'Не вдалося зберегти шрифт' });
            }
        }
    };

    const handleLanguageChange = async (lang: 'uk' | 'en' | 'pl') => {
        state.setLanguage(lang);
        if (state.mode === 'Guest') {
            void flushAutosave();
            return;
        }
        try {
            const updated = await resumeEditorApi.updateLanguage(state.resumeId, lang);
            state.setSaveStatus('Saved', {
                expectedUpdatedAt: updated.updatedAt,
                markCleanIfRevision: useResumeEditorStore.getState().revision,
            });
        } catch {
            pushToast({ variant: 'error', title: 'Не вдалося оновити мову резюме' });
        }
    };

    const handleBlocksOrderChange = async (nextOrder: ResumeBlockKey[]) => {
        // Локально миттєво (< 200 мс за NFR-U-3)
        state.setBlocksOrder(nextOrder);
        if (state.mode === 'Guest') {
            void flushAutosave();
            return;
        }
        try {
            const updated = await resumeEditorApi.updateBlocksOrder(state.resumeId, nextOrder);
            state.setSaveStatus('Saved', {
                expectedUpdatedAt: updated.updatedAt,
                markCleanIfRevision: useResumeEditorStore.getState().revision,
            });
        } catch {
            // не блокуємо UI при збої
        }
    };

    // === Photo upload & crop ===
    const handleFileSelected = (file: File) => {
        setSelectedFile(file);
        const reader = new FileReader();
        reader.onload = () => {
            setRawImageSrc(String(reader.result));
        };
        reader.readAsDataURL(file);
    };

    const handleConfirmCrop = async (
        crop: PhotoCroppingDto,
        croppedPreviewUrl: string
    ) => {
        // Показуємо обрізане фото в Live Preview миттєво до upload (AC2 US4E11)
        state.setPhoto(croppedPreviewUrl, crop);

        if (state.mode === 'Guest') {
            setRawImageSrc(null);
            setSelectedFile(null);
            pushToast({
                variant: 'info',
                title: 'Фото додано до прев’ю',
                description: 'Увійдіть через Telegram, щоб зберегти фото у хмарі та експортувати з ним PDF.',
            });
            return;
        }

        if (!selectedFile) return;
        setUploadingPhoto(true);
        try {
            let fileToUpload: File = selectedFile;
            let uploadCrop: PhotoCroppingDto = crop;

            if (croppedPreviewUrl.startsWith('blob:')) {
                try {
                    const previewResponse = await fetch(croppedPreviewUrl);
                    if (previewResponse.ok) {
                        const previewBlob = await previewResponse.blob();
                        if (previewBlob.size > 0) {
                            fileToUpload = new File([previewBlob], 'avatar.jpg', {
                                type: previewBlob.type || 'image/jpeg',
                            });
                            uploadCrop = {
                                x: 0,
                                y: 0,
                                width: crop.width,
                                height: crop.height,
                                zoom: 1,
                            };
                        }
                    }
                } catch {
                    // Fallback to uploading the original file with crop coordinates
                }
            }

            const uploaded = await resumeEditorApi.uploadPhoto(
                state.resumeId,
                fileToUpload,
                uploadCrop
            );
            state.setPhoto(uploaded.blobUrl, uploaded.cropping);
            setRawImageSrc(null);
            setSelectedFile(null);
            pushToast({ variant: 'success', title: 'Фото профілю збережено' });
        } catch (err) {
            pushToast({
                variant: 'error',
                title: 'Помилка завантаження фото',
                description: err instanceof Error ? err.message : 'Спробуйте інший файл.',
            });
        } finally {
            setUploadingPhoto(false);
        }
    };

    // === Export & Publish ===
    const handleExport = async (format: 'pdf' | 'docx') => {
        if (exportingFormat) return;
        setExportingFormat(format);
        try {
            await exportDocument(format);
            pushToast({
                variant: 'success',
                title: `Файл ${format.toUpperCase()} готовий`,
            });
        } catch (err) {
            pushToast({
                variant: 'error',
                title: `Помилка експорту ${format.toUpperCase()}`,
                description: err instanceof Error ? err.message : 'Спробуйте ще раз.',
            });
        } finally {
            setExportingFormat(null);
        }
    };

    const handlePublish = async () => {
        if (state.mode !== 'User' || publishing) return;
        setPublishing(true);
        try {
            const saved = await saveExplicit({ saveVersion: true });
            if (!saved) return;

            const pub = await resumeEditorApi.publishResume(state.resumeId);
            const slug = pub.slug || pub.publicUrl?.split('/').pop() || '';
            if (slug) {
                state.setPublishedSlug(slug);
                const fullUrl = `${window.location.origin}/r/${slug}`;
                setPublishedUrlModal(fullUrl);
            } else {
                pushToast({ variant: 'success', title: 'Резюме опубліковано' });
            }
        } catch (err) {
            pushToast({
                variant: 'error',
                title: 'Не вдалося опублікувати резюме',
                description: err instanceof Error ? err.message : 'Спробуйте пізніше.',
            });
        } finally {
            setPublishing(false);
        }
    };

    const handleSafeBack = () => {
        if (
            state.isDirty &&
            !window.confirm('Є незбережені зміни. Вийти з редактора без очікування збереження?')
        ) {
            return;
        }
        router.push(state.mode === 'Guest' ? '/templates' : '/dashboard');
    };

    if (loadingInitial) {
        return (
            <div className="min-h-screen flex items-center justify-center bg-surface text-text">
                <p className="text-sm text-text-muted">Завантаження конструктора резюме...</p>
            </div>
        );
    }

    if (loadError) {
        return (
            <div className="min-h-screen flex flex-col items-center justify-center gap-4 px-4 bg-surface text-text">
                <ToastBanner variant="error" title="Помилка відкриття редактора" description={loadError} />
                <Link href="/templates">
                    <Button>Повернутися до шаблонів</Button>
                </Link>
            </div>
        );
    }

    return (
        <div className="min-h-screen flex flex-col bg-surface-muted/40 text-text">
            {/* Top Editor Toolbar */}
            <header className="sticky top-0 z-30 border-b border-border bg-surface px-4 py-3">
                <div className="mx-auto flex max-w-[1600px] flex-wrap items-center justify-between gap-3">
                    <div className="flex items-center gap-3 min-w-0">
                        <Button variant="ghost" size="sm" onClick={handleSafeBack}>
                            ← Назад
                        </Button>

                        {state.mode === 'User' ? (
                            <input
                                type="text"
                                aria-label="Назва резюме"
                                value={state.title}
                                onChange={(e) => state.setTitle(e.target.value)}
                                className="h-9 max-w-[220px] sm:max-w-xs rounded-md border border-transparent bg-transparent px-2 text-base font-semibold text-text hover:border-border focus:border-primary focus:bg-surface"
                            />
                        ) : (
                            <div className="flex items-center gap-2">
                                <span className="font-semibold text-sm sm:text-base">Гостьова чернетка</span>
                                <Badge variant="warning">Без акаунта</Badge>
                            </div>
                        )}

                        {/* Live Save Status Indicator (aria-live) */}
                        <span
                            role="status"
                            aria-live="polite"
                            className="text-xs text-text-muted hidden sm:inline"
                        >
                            {state.saveStatus === 'Saving' && 'Збереження...'}
                            {state.saveStatus === 'Saved' && 'Збережено'}
                            {state.saveStatus === 'Error' && 'Помилка збереження'}
                            {state.saveStatus === 'Conflict' && 'Конфлікт версій'}
                            {state.saveStatus === 'Idle' && (state.isDirty ? 'Є незбережені зміни' : 'Готово')}
                        </span>
                    </div>

                    {/* Right actions */}
                    <div className="flex flex-wrap items-center gap-2">
                        <Button
                            size="sm"
                            variant="outline"
                            loading={exportingFormat === 'pdf'}
                            disabled={Boolean(exportingFormat)}
                            onClick={() => handleExport('pdf')}
                        >
                            Завантажити PDF
                        </Button>

                        {state.mode === 'User' ? (
                            <>
                                <Button
                                    size="sm"
                                    variant="outline"
                                    loading={exportingFormat === 'docx'}
                                    disabled={Boolean(exportingFormat)}
                                    onClick={() => handleExport('docx')}
                                >
                                    DOCX
                                </Button>
                                <Button
                                    size="sm"
                                    variant="secondary"
                                    loading={state.saveStatus === 'Saving'}
                                    onClick={() => saveExplicit({ saveVersion: true })}
                                >
                                    Зберегти версію
                                </Button>
                                <Button size="sm" loading={publishing} onClick={handlePublish}>
                                    Опублікувати
                                </Button>
                            </>
                        ) : (
                            <Link href={`/auth/login?returnUrl=${encodeURIComponent('/dashboard')}`}>
                                <Button size="sm">Зберегти в акаунт (Telegram)</Button>
                            </Link>
                        )}
                    </div>
                </div>
            </header>

            {/* Banners: Guest TTL, Network Error or 409 Conflict */}
            <div className="mx-auto w-full max-w-[1600px] px-4 pt-3 flex flex-col gap-2">
                {state.mode === 'Guest' && (
                    <ToastBanner
                        variant="info"
                        title="Ви працюєте в гостьовому режимі"
                        description="Чернетка зберігається тимчасово. Авторизуйтеся через Telegram, щоб закріпити її в кабінеті, відкрити DOCX та публічне посилання."
                    />
                )}

                {state.saveStatus === 'Error' && state.saveError && (
                    <div className="flex items-center justify-between gap-4 rounded-lg border border-error bg-error-bg p-3 text-sm">
                        <span>{state.saveError}</span>
                        <Button size="sm" variant="danger" onClick={() => void flushAutosave()}>
                            Повторити
                        </Button>
                    </div>
                )}

                {state.saveStatus === 'Conflict' && state.saveError && (
                    <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-warning bg-warning-bg p-3 text-sm">
                        <span>{state.saveError}</span>
                        <div className="flex gap-2">
                            <Button size="sm" variant="outline" onClick={() => void loadResumeData()}>
                                Завантажити серверну версію
                            </Button>
                            <Button
                                size="sm"
                                onClick={() => void saveExplicit({ forceOverwrite: true })}
                            >
                                Перезаписати моїми змінами
                            </Button>
                        </div>
                    </div>
                )}
            </div>

            {/* Main Split Workspace: Left Form Panel + Right Live A4 Preview */}
            <div className="mx-auto grid w-full max-w-[1600px] flex-1 grid-cols-1 gap-6 p-4 lg:grid-cols-12">
                {/* Left Editor Panel */}
                <section
                    aria-label="Форма редагування резюме"
                    className="lg:col-span-5 xl:col-span-5 flex flex-col gap-4"
                >
                    {/* Tabs */}
                    <div
                        role="tablist"
                        aria-label="Розділи налаштувань резюме"
                        className="grid grid-cols-3 rounded-lg border border-border bg-surface p-1"
                    >
                        {(
                            [
                                { id: 'content', label: 'Контент' },
                                { id: 'design', label: 'Дизайн і блоки' },
                                { id: 'photo', label: 'Фото' },
                            ] as const
                        ).map((tab) => (
                            <button
                                key={tab.id}
                                role="tab"
                                type="button"
                                aria-selected={activeTab === tab.id}
                                onClick={() => setActiveTab(tab.id)}
                                className={`rounded-md py-2 text-sm font-medium transition-colors ${activeTab === tab.id
                                        ? 'bg-primary text-primary-foreground shadow-sm'
                                        : 'text-text-muted hover:text-text'
                                    }`}
                            >
                                {tab.label}
                            </button>
                        ))}
                    </div>

                    {activeTab === 'content' && (
                        <div className="flex flex-col gap-5">
                            {/* Personal Info */}
                            <Card>
                                <h2 className="mb-4 text-base font-semibold">Персональна інформація</h2>
                                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                                    <Input
                                        label="Ім’я та прізвище"
                                        placeholder="Олена Коваленко"
                                        value={state.content.personalInfo.fullName}
                                        onChange={(e) =>
                                            state.updatePersonalInfo({ fullName: e.target.value })
                                        }
                                    />
                                    <Input
                                        label="Бажана посада"
                                        placeholder="Frontend Developer"
                                        value={state.content.personalInfo.jobTitle}
                                        onChange={(e) =>
                                            state.updatePersonalInfo({ jobTitle: e.target.value })
                                        }
                                    />
                                    <Input
                                        label="Email"
                                        type="email"
                                        placeholder="olena@example.com"
                                        value={state.content.personalInfo.email}
                                        onChange={(e) =>
                                            state.updatePersonalInfo({ email: e.target.value })
                                        }
                                    />
                                    <Input
                                        label="Телефон"
                                        placeholder="+380 67 000 00 00"
                                        value={state.content.personalInfo.phone}
                                        onChange={(e) =>
                                            state.updatePersonalInfo({ phone: e.target.value })
                                        }
                                    />
                                    <div className="sm:col-span-2">
                                        <Input
                                            label="Місто / Локація"
                                            placeholder="Київ / Remote"
                                            value={state.content.personalInfo.location}
                                            onChange={(e) =>
                                                state.updatePersonalInfo({ location: e.target.value })
                                            }
                                        />
                                    </div>
                                    <div className="sm:col-span-2 flex flex-col gap-1.5">
                                        <label
                                            htmlFor="resume-summary"
                                            className="text-sm font-medium text-text"
                                        >
                                            Про себе (Summary)
                                        </label>
                                        <textarea
                                            id="resume-summary"
                                            rows={3}
                                            placeholder="Коротко опишіть ключовий досвід та спеціалізацію..."
                                            value={state.content.personalInfo.summary}
                                            onChange={(e) =>
                                                state.updatePersonalInfo({ summary: e.target.value })
                                            }
                                            className="w-full rounded-md border border-border-strong bg-surface p-3 text-sm text-text placeholder:text-text-muted"
                                        />
                                    </div>
                                </div>
                            </Card>

                            {/* Experience */}
                            <Card>
                                <div className="mb-4 flex items-center justify-between">
                                    <h2 className="text-base font-semibold">Досвід роботи</h2>
                                    <Button size="sm" variant="outline" onClick={state.addExperience}>
                                        + Додати місце роботи
                                    </Button>
                                </div>

                                {state.content.experience.length === 0 ? (
                                    <p className="text-xs text-text-muted">
                                        Додайте компанії та проєкти, над якими ви працювали.
                                    </p>
                                ) : (
                                    <div className="flex flex-col gap-4">
                                        {state.content.experience.map((exp, idx) => (
                                            <div
                                                key={exp.id}
                                                className="rounded-lg border border-border bg-surface-muted/40 p-4 flex flex-col gap-3"
                                            >
                                                <div className="flex items-center justify-between">
                                                    <span className="text-xs font-semibold text-text-muted">
                                                        Позиція #{idx + 1}
                                                    </span>
                                                    <button
                                                        type="button"
                                                        onClick={() => state.removeExperience(exp.id)}
                                                        className="text-xs text-error hover:underline"
                                                    >
                                                        Видалити
                                                    </button>
                                                </div>

                                                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                                                    <Input
                                                        label="Компанія"
                                                        value={exp.company}
                                                        onChange={(e) =>
                                                            state.updateExperience(exp.id, { company: e.target.value })
                                                        }
                                                    />
                                                    <Input
                                                        label="Посада"
                                                        value={exp.position}
                                                        onChange={(e) =>
                                                            state.updateExperience(exp.id, { position: e.target.value })
                                                        }
                                                    />
                                                    <Input
                                                        label="Початок"
                                                        placeholder="01.2023"
                                                        value={exp.startDate}
                                                        onChange={(e) =>
                                                            state.updateExperience(exp.id, { startDate: e.target.value })
                                                        }
                                                    />
                                                    <Input
                                                        label="Завершення"
                                                        placeholder="12.2025"
                                                        disabled={exp.isCurrent}
                                                        value={exp.isCurrent ? '' : exp.endDate}
                                                        onChange={(e) =>
                                                            state.updateExperience(exp.id, { endDate: e.target.value })
                                                        }
                                                    />
                                                </div>

                                                <label className="inline-flex items-center gap-2 text-xs text-text">
                                                    <input
                                                        type="checkbox"
                                                        checked={exp.isCurrent}
                                                        onChange={(e) =>
                                                            state.updateExperience(exp.id, {
                                                                isCurrent: e.target.checked,
                                                            })
                                                        }
                                                    />
                                                    Працюю тут зараз
                                                </label>

                                                <textarea
                                                    rows={3}
                                                    placeholder="Обов’язки та досягнення..."
                                                    value={exp.description}
                                                    onChange={(e) =>
                                                        state.updateExperience(exp.id, {
                                                            description: e.target.value,
                                                        })
                                                    }
                                                    className="w-full rounded-md border border-border-strong bg-surface p-2.5 text-sm text-text"
                                                />
                                            </div>
                                        ))}
                                    </div>
                                )}
                            </Card>

                            {/* Education */}
                            <Card>
                                <div className="mb-4 flex items-center justify-between">
                                    <h2 className="text-base font-semibold">Освіта</h2>
                                    <Button size="sm" variant="outline" onClick={state.addEducation}>
                                        + Додати освіту
                                    </Button>
                                </div>

                                {state.content.education.length === 0 ? (
                                    <p className="text-xs text-text-muted">
                                        Вкажіть навчальний заклад, ступінь та спеціальність.
                                    </p>
                                ) : (
                                    <div className="flex flex-col gap-4">
                                        {state.content.education.map((edu, idx) => (
                                            <div
                                                key={edu.id}
                                                className="rounded-lg border border-border bg-surface-muted/40 p-4 flex flex-col gap-3"
                                            >
                                                <div className="flex items-center justify-between">
                                                    <span className="text-xs font-semibold text-text-muted">
                                                        Освіта #{idx + 1}
                                                    </span>
                                                    <button
                                                        type="button"
                                                        onClick={() => state.removeEducation(edu.id)}
                                                        className="text-xs text-error hover:underline"
                                                    >
                                                        Видалити
                                                    </button>
                                                </div>

                                                <Input
                                                    label="Навчальний заклад"
                                                    value={edu.institution}
                                                    onChange={(e) =>
                                                        state.updateEducation(edu.id, {
                                                            institution: e.target.value,
                                                        })
                                                    }
                                                />
                                                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                                                    <Input
                                                        label="Ступінь"
                                                        placeholder="Бакалавр / Магістр"
                                                        value={edu.degree}
                                                        onChange={(e) =>
                                                            state.updateEducation(edu.id, { degree: e.target.value })
                                                        }
                                                    />
                                                    <Input
                                                        label="Спеціальність"
                                                        placeholder="Інженерія ПЗ"
                                                        value={edu.fieldOfStudy}
                                                        onChange={(e) =>
                                                            state.updateEducation(edu.id, {
                                                                fieldOfStudy: e.target.value,
                                                            })
                                                        }
                                                    />
                                                    <Input
                                                        label="Рік вступу"
                                                        placeholder="2020"
                                                        value={edu.startDate}
                                                        onChange={(e) =>
                                                            state.updateEducation(edu.id, { startDate: e.target.value })
                                                        }
                                                    />
                                                    <Input
                                                        label="Рік випуску"
                                                        placeholder="2024"
                                                        value={edu.endDate}
                                                        onChange={(e) =>
                                                            state.updateEducation(edu.id, { endDate: e.target.value })
                                                        }
                                                    />
                                                </div>
                                            </div>
                                        ))}
                                    </div>
                                )}
                            </Card>

                            {/* Skills */}
                            <Card>
                                <h2 className="mb-3 text-base font-semibold">Навички (Skills)</h2>
                                <form
                                    onSubmit={(e) => {
                                        e.preventDefault();
                                        const trimmed = newSkill.trim();
                                        if (!trimmed) return;
                                        if (!state.content.skills.includes(trimmed)) {
                                            state.setSkills([...state.content.skills, trimmed]);
                                        }
                                        setNewSkill('');
                                    }}
                                    className="flex gap-2"
                                >
                                    <Input
                                        aria-label="Нова навичка"
                                        placeholder="Наприклад: TypeScript, React, .NET"
                                        value={newSkill}
                                        onChange={(e) => setNewSkill(e.target.value)}
                                    />
                                    <Button type="submit" variant="secondary">
                                        Додати
                                    </Button>
                                </form>

                                {state.content.skills.length > 0 && (
                                    <div className="mt-3 flex flex-wrap gap-2">
                                        {state.content.skills.map((skill) => (
                                            <span
                                                key={skill}
                                                className="inline-flex items-center gap-1.5 rounded-full border border-border bg-surface-muted px-3 py-1 text-xs font-medium"
                                            >
                                                {skill}
                                                <button
                                                    type="button"
                                                    aria-label={`Видалити навичку ${skill}`}
                                                    onClick={() =>
                                                        state.setSkills(
                                                            state.content.skills.filter((s) => s !== skill)
                                                        )
                                                    }
                                                    className="text-text-muted hover:text-error"
                                                >
                                                    ×
                                                </button>
                                            </span>
                                        ))}
                                    </div>
                                )}
                            </Card>
                        </div>
                    )}

                    {activeTab === 'design' && (
                        <div className="flex flex-col gap-5">
                            <Card>
                                <h2 className="mb-4 text-base font-semibold">Оформлення та мова документа</h2>
                                <div className="flex flex-col gap-4">
                                    <Select
                                        label="Мова заголовків у резюме"
                                        value={state.language}
                                        options={[
                                            { value: 'uk', label: 'Українська (UK)' },
                                            { value: 'en', label: 'English (EN)' },
                                            { value: 'pl', label: 'Polski (PL)' },
                                        ]}
                                        onChange={(e) =>
                                            void handleLanguageChange(e.target.value as 'uk' | 'en' | 'pl')
                                        }
                                    />

                                    <Select
                                        label="Кольорова схема акценту"
                                        value={state.colorScheme}
                                        options={Object.entries(COLOR_SCHEMES).map(([key, val]) => ({
                                            value: key,
                                            label: `${val.label}${val.isPro ? ' (Pro)' : ''}`,
                                        }))}
                                        onChange={(e) => void handleColorChange(e.target.value)}
                                    />

                                    <Select
                                        label="Шрифт документа"
                                        value={state.fontFamily}
                                        options={Object.entries(FONT_FAMILIES).map(([key, val]) => ({
                                            value: key,
                                            label: `${val.label}${val.isPro ? ' (Pro)' : ''}`,
                                        }))}
                                        onChange={(e) => void handleFontChange(e.target.value)}
                                    />
                                </div>
                            </Card>

                            <Card>
                                <h2 className="mb-1 text-base font-semibold">Порядок секцій (Drag & Drop)</h2>
                                <p className="mb-4 text-xs text-text-muted">
                                    Перетягуйте блоки мишею або натисніть Space і використовуйте стрілки ↑ / ↓.
                                </p>
                                <SortableBlocksManager
                                    blocksOrder={state.blocksOrder}
                                    onChange={(nextOrder) => void handleBlocksOrderChange(nextOrder)}
                                />
                            </Card>
                        </div>
                    )}

                    {activeTab === 'photo' && (
                        <Card>
                            <h2 className="mb-2 text-base font-semibold">Фото профілю</h2>
                            <p className="mb-4 text-xs text-text-muted">
                                Завантажте портретне фото (JPG або PNG до 5 МБ) та обріжте його під формат резюме.
                            </p>

                            <FileUpload
                                label="Оберіть зображення"
                                accept="image/jpeg,image/png"
                                maxSizeBytes={5 * 1024 * 1024}
                                onFileSelect={handleFileSelected}
                                onClear={() => state.setPhoto(null, null)}
                                fileName={state.photoUrl ? 'Фото встановлено' : null}
                            />
                        </Card>
                    )}
                </section>

                {/* Right Live Preview Canvas */}
                <section
                    aria-label="Попередній перегляд резюме"
                    className="lg:col-span-7 xl:col-span-7 rounded-xl border border-border bg-surface-muted/60 p-4 sm:p-6 overflow-x-auto"
                >
                    <ResumePreview
                        content={state.content}
                        blocksOrder={state.blocksOrder}
                        colorScheme={state.colorScheme}
                        fontFamily={state.fontFamily}
                        language={state.language}
                        photoUrl={state.photoUrl}
                        templateId={state.templateId}
                    />
                </section>
            </div>

            {/* Crop Modal */}
            <PhotoCropModal
                open={Boolean(rawImageSrc)}
                imageSrc={rawImageSrc}
                uploading={uploadingPhoto}
                onClose={() => {
                    setRawImageSrc(null);
                    setSelectedFile(null);
                }}
                onConfirm={handleConfirmCrop}
            />

            {/* Published link Modal */}
            <Modal
                open={Boolean(publishedUrlModal)}
                onClose={() => setPublishedUrlModal(null)}
                title="Резюме опубліковано!"
                description="Ваше резюме доступне за публічним посиланням без необхідності входу."
                footer={
                    <>
                        <Button variant="ghost" onClick={() => setPublishedUrlModal(null)}>
                            Закрити
                        </Button>
                        {publishedUrlModal && (
                            <a href={publishedUrlModal} target="_blank" rel="noopener noreferrer">
                                <Button>Відкрити публічну сторінку ↗</Button>
                            </a>
                        )}
                    </>
                }
            >
                {publishedUrlModal && (
                    <div className="flex flex-col gap-2">
                        <Input
                            label="Публічне посилання"
                            readOnly
                            value={publishedUrlModal}
                            onFocus={(e) => e.currentTarget.select()}
                        />
                    </div>
                )}
            </Modal>
        </div>
    );
}
