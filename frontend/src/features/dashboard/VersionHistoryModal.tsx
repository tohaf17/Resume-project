'use client';

import React, { useCallback, useEffect, useState } from 'react';
import {
    Badge,
    Button,
    EmptyState,
    Modal,
    Skeleton,
    ToastBanner,
    useToast,
} from '@/components/UI';
import { dashboardApi } from '@/lib/api/dashboardApi';
import { ApiError, type ResumeVersionItemResponse } from '@/lib/api/types';

export interface VersionHistoryModalProps {
    resumeId: string | null;
    resumeTitle: string;
    onClose: () => void;
    onRestored?: () => void;
}

export function VersionHistoryModal({
    resumeId,
    resumeTitle,
    onClose,
    onRestored,
}: VersionHistoryModalProps) {
    const { pushToast } = useToast();

    const [versions, setVersions] = useState<ResumeVersionItemResponse[]>([]);
    const [loading, setLoading] = useState(false);
    const [restoringVersion, setRestoringVersion] = useState<number | null>(null);
    const [error, setError] = useState<string | null>(null);

    const loadVersions = useCallback(async () => {
        if (!resumeId) return;
        setLoading(true);
        setError(null);

        try {
            const list = await dashboardApi.getResumeVersions(resumeId);
            setVersions(list);
        } catch (err) {
            setError(
                err instanceof ApiError
                    ? err.message
                    : 'Не вдалося завантажити історію версій.'
            );
        } finally {
            setLoading(false);
        }
    }, [resumeId]);

    useEffect(() => {
        if (resumeId) {
            void loadVersions();
        }
    }, [resumeId, loadVersions]);

    const handleRestore = async (versionNumber: number) => {
        if (!resumeId || restoringVersion !== null) return;
        setRestoringVersion(versionNumber);

        try {
            await dashboardApi.restoreResumeVersion(resumeId, versionNumber);
            pushToast({
                variant: 'success',
                title: `Відновлено версію #${versionNumber}`,
            });
            onRestored?.();
            onClose();
        } catch (err) {
            pushToast({
                variant: 'error',
                title: 'Помилка відновлення версії',
                description: err instanceof Error ? err.message : 'Спробуйте ще раз.',
            });
        } finally {
            setRestoringVersion(null);
        }
    };

    return (
        <Modal
            open={Boolean(resumeId)}
            onClose={onClose}
            title={`Історія версій: ${resumeTitle}`}
            description="Збережені знімки резюме. Ви можете відкотити чернетку до будь-якої попередньої версії."
            footer={
                <Button variant="ghost" onClick={onClose}>
                    Закрити
                </Button>
            }
        >
            <div className="flex flex-col gap-3">
                {error && <ToastBanner variant="error" title="Помилка" description={error} />}

                {loading ? (
                    <Skeleton variant="text" lines={4} />
                ) : versions.length === 0 ? (
                    <EmptyState
                        compact
                        title="Збережених версій ще немає"
                        description="Натисніть «Зберегти версію» у редакторі, щоб зафіксувати знімок документа."
                    />
                ) : (
                    <ul className="divide-y divide-border rounded-lg border border-border">
                        {versions.map((ver) => (
                            <li
                                key={ver.versionNumber}
                                className="flex items-center justify-between gap-4 px-4 py-3"
                            >
                                <div>
                                    <div className="flex items-center gap-2">
                                        <Badge variant="primary">Версія #{ver.versionNumber}</Badge>
                                    </div>
                                    <p className="mt-1 text-xs text-text-muted">
                                        Збережено: {new Date(ver.createdAt).toLocaleString('uk-UA')}
                                    </p>
                                </div>

                                <Button
                                    size="sm"
                                    variant="outline"
                                    loading={restoringVersion === ver.versionNumber}
                                    disabled={restoringVersion !== null}
                                    onClick={() => void handleRestore(ver.versionNumber)}
                                >
                                    Відновити
                                </Button>
                            </li>
                        ))}
                    </ul>
                )}
            </div>
        </Modal>
    );
}