'use client';

import { useCallback, useEffect, useRef } from 'react';
import { ApiError } from '@/lib/api/types';
import { resolveBackendAssetUrl, resumeEditorApi } from '@/lib/api/resumeApi';
import { useResumeEditorStore } from './editorStore';

const GUEST_FULL_DRAFT_PREFIX = 'rm_guest_draft_full_';

export function getGuestDraftLocalKey(resumeId: string): string {
    return `${GUEST_FULL_DRAFT_PREFIX}${resumeId}`;
}

export function useAutosaveAndExport() {
    const resumeId = useResumeEditorStore((s) => s.resumeId);
    const mode = useResumeEditorStore((s) => s.mode);
    const isDirty = useResumeEditorStore((s) => s.isDirty);
    const revision = useResumeEditorStore((s) => s.revision);
    // const setSaveStatus = useResumeEditorStore((s) => s.setSaveStatus);

    const inFlightRef = useRef<Promise<boolean> | null>(null);

    const flushAutosave = useCallback(async (): Promise<boolean> => {
        if (inFlightRef.current) {
            await inFlightRef.current;
        }

        const state = useResumeEditorStore.getState();
        if (!state.resumeId || !state.isDirty) {
            return true;
        }

        const targetRevision = state.revision;
        state.setSaveStatus('Saving', { error: null });

        const task = (async (): Promise<boolean> => {
            try {
                if (state.mode === 'Guest') {
                    if (typeof window !== 'undefined') {
                        localStorage.setItem(
                            getGuestDraftLocalKey(state.resumeId),
                            JSON.stringify({
                                id: state.resumeId,
                                templateId: state.templateId,
                                title: state.title,
                                content: state.content,
                                colorScheme: state.colorScheme,
                                fontFamily: state.fontFamily,
                                language: state.language,
                                blocksOrder: state.blocksOrder,
                                expiresAt: state.guestExpiresAt,
                                updatedAt: new Date().toISOString(),
                            })
                        );
                    }

                    const res = await resumeEditorApi.updateGuestResume(
                        state.resumeId,
                        state.content
                    );

                    useResumeEditorStore.getState().setSaveStatus('Saved', {
                        lastSavedAt: res.updatedAt || new Date().toISOString(),
                        markCleanIfRevision: targetRevision,
                    });
                    return true;
                }

                // User mode: PATCH /api/resumes/{id}/autosave (does not create ResumeVersion)
                await resumeEditorApi.autosaveResume(state.resumeId, state.content);

                useResumeEditorStore.getState().setSaveStatus('Saved', {
                    lastSavedAt: new Date().toISOString(),
                    markCleanIfRevision: targetRevision,
                });
                return true;
            } catch (err) {
                if (err instanceof ApiError && err.status === 409) {
                    useResumeEditorStore.getState().setSaveStatus('Conflict', {
                        error:
                            'Виявлено конфлікт версій: документ було змінено в іншій вкладці. Оновіть дані або перезапишіть.',
                    });
                    return false;
                }

                const message =
                    err instanceof Error
                        ? err.message
                        : 'Не вдалося зберегти зміни. Перевірте з’єднання.';
                useResumeEditorStore.getState().setSaveStatus('Error', { error: message });
                return false;
            } finally {
                inFlightRef.current = null;
            }
        })();

        inFlightRef.current = task;
        return task;
    }, []);

    // Debounced autosave (2.5s after edit)
    useEffect(() => {
        if (!resumeId || !isDirty) return;

        const timer = window.setTimeout(() => {
            void flushAutosave();
        }, 2500);

        return () => window.clearTimeout(timer);
    }, [resumeId, isDirty, revision, flushAutosave]);

    // Guaranteed max 30s interval autosave (AC3 US4E11)
    useEffect(() => {
        if (!resumeId) return;

        const interval = window.setInterval(() => {
            if (useResumeEditorStore.getState().isDirty) {
                void flushAutosave();
            }
        }, 30000);

        return () => window.clearInterval(interval);
    }, [resumeId, flushAutosave]);

    // Browser tab close / refresh dirty guard (AC4 US4E11)
    useEffect(() => {
        const handleBeforeUnload = (e: BeforeUnloadEvent) => {
            if (useResumeEditorStore.getState().isDirty) {
                e.preventDefault();
                e.returnValue = '';
            }
        };

        window.addEventListener('beforeunload', handleBeforeUnload);
        return () => window.removeEventListener('beforeunload', handleBeforeUnload);
    }, []);

    // Explicit Save (with optional ResumeVersion creation)
    const saveExplicit = useCallback(
        async (options?: { saveVersion?: boolean; forceOverwrite?: boolean }) => {
            const state = useResumeEditorStore.getState();
            if (!state.resumeId) return false;

            if (state.mode === 'Guest') {
                return flushAutosave();
            }

            const targetRevision = state.revision;
            state.setSaveStatus('Saving', { error: null });

            try {
                const updated = await resumeEditorApi.updateResume(state.resumeId, {
                    title: state.title.trim() || 'Моє резюме',
                    templateId: state.templateId,
                    content: state.content,
                    saveVersion: Boolean(options?.saveVersion),
                    expectedUpdatedAt: options?.forceOverwrite ? null : state.expectedUpdatedAt,
                });

                useResumeEditorStore.getState().setSaveStatus('Saved', {
                    lastSavedAt: updated.updatedAt,
                    expectedUpdatedAt: updated.updatedAt,
                    markCleanIfRevision: targetRevision,
                });
                return true;
            } catch (err) {
                if (err instanceof ApiError && err.status === 409) {
                    useResumeEditorStore.getState().setSaveStatus('Conflict', {
                        error:
                            'Документ було змінено на сервері. Перезавантажте актуальну версію або збережіть примусово.',
                    });
                    return false;
                }

                const message =
                    err instanceof Error ? err.message : 'Помилка збереження резюме.';
                useResumeEditorStore.getState().setSaveStatus('Error', { error: message });
                return false;
            }
        },
        [flushAutosave]
    );

    // Export PDF / DOCX after ensuring latest snapshot is saved (AC5 US4E11)
    const exportDocument = useCallback(
        async (format: 'pdf' | 'docx'): Promise<string | null> => {
            const saved = await flushAutosave();
            if (!saved) {
                throw new Error('Збережіть останні зміни перед експортом документа.');
            }

            const state = useResumeEditorStore.getState();

            if (state.mode === 'Guest') {
                if (format !== 'pdf') {
                    throw new Error('Експорт у DOCX доступний після входу в акаунт.');
                }
                const blob = await resumeEditorApi.downloadGuestPdf(state.resumeId, {
                    colorScheme: state.colorScheme,
                    fontFamily: state.fontFamily,
                    language: state.language,
                    blocksOrder: state.blocksOrder,
                    photoUrl: state.photoUrl,
                });
                const url = URL.createObjectURL(blob);
                const a = document.createElement('a');
                a.href = url;
                a.download = `${state.title || 'resume'}.pdf`;
                document.body.appendChild(a);
                a.click();
                a.remove();
                window.setTimeout(() => URL.revokeObjectURL(url), 5000);
                return url;
            }

            // User mode: enqueue async export job and poll status
            const job = await resumeEditorApi.enqueueExport(state.resumeId, format);

            for (let attempt = 0; attempt < 25; attempt++) {
                await new Promise((r) => window.setTimeout(r, 1200));
                const statusRes = await resumeEditorApi.getExportStatus(
                    state.resumeId,
                    job.jobId
                );

                const normalized = statusRes.status.toLowerCase();
                if (normalized === 'completed' || normalized === 'succeeded') {
                    const finalUrl = resolveBackendAssetUrl(statusRes.downloadUrl);
                    if (finalUrl) {
                        try {
                            const fileResponse = await fetch(finalUrl, { credentials: 'include' });
                            if (!fileResponse.ok) {
                                throw new Error(`Помилка завантаження файлу (${fileResponse.status})`);
                            }
                            const blob = await fileResponse.blob();
                            const objectUrl = URL.createObjectURL(blob);
                            const link = document.createElement('a');
                            link.href = objectUrl;
                            link.download = `${state.title || 'resume'}.${format}`;
                            document.body.appendChild(link);
                            link.click();
                            link.remove();
                            window.setTimeout(() => URL.revokeObjectURL(objectUrl), 5000);
                        } catch {
                            window.location.assign(finalUrl);
                        }
                    }
                    return finalUrl;
                }

                if (normalized === 'failed' || normalized === 'error') {
                    throw new Error(
                        statusRes.errorMessage || 'Помилка генерації файлу на сервері.'
                    );
                }
            }

            throw new Error('Час очікування генерації файлу вичерпано. Спробуйте ще раз.');
        },
        [flushAutosave]
    );

    return {
        mode,
        flushAutosave,
        saveExplicit,
        exportDocument,
    };
}