'use client';

import React, { useCallback, useEffect, useMemo, useState } from 'react';
import Link from 'next/link';
import {
    Badge,
    Button,
    Card,
    CardDescription,
    CardFooter,
    CardHeader,
    CardTitle,
    EmptyState,
    Input,
    Modal,
    Pagination,
    Skeleton,
    ToastBanner,
    useToast,
} from '@/components/UI';
import { CreateResumeModal } from '@/features/dashboard/CreateResumeModal';
import { VersionHistoryModal } from '@/features/dashboard/VersionHistoryModal';
import { dashboardApi } from '@/lib/api/dashboardApi';
import { resumeEditorApi } from '@/lib/api/resumeApi';
import { ApiError, type ResumeListItemResponse } from '@/lib/api/types';

const PAGE_SIZE = 6;

export default function DashboardResumesPage() {
    const { pushToast } = useToast();

    const [resumes, setResumes] = useState<ResumeListItemResponse[]>([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);
    const [search, setSearch] = useState('');
    const [page, setPage] = useState(1);

    const [createOpen, setCreateOpen] = useState(false);
    const [versionsTarget, setVersionsTarget] = useState<ResumeListItemResponse | null>(null);
    const [deleteTarget, setDeleteTarget] = useState<ResumeListItemResponse | null>(null);
    const [deleting, setDeleting] = useState(false);
    const [publishingId, setPublishingId] = useState<string | null>(null);

    const loadResumes = useCallback(async () => {
        setLoading(true);
        setError(null);

        try {
            const list = await dashboardApi.getResumes();
            setResumes(list);
        } catch (err) {
            setError(
                err instanceof ApiError
                    ? err.message
                    : 'Не вдалося завантажити список резюме.'
            );
        } finally {
            setLoading(false);
        }
    }, []);

    useEffect(() => {
        void loadResumes();
    }, [loadResumes]);

    const filtered = useMemo(() => {
        if (!search.trim()) return resumes;
        const q = search.trim().toLowerCase();
        return resumes.filter((r) => r.title.toLowerCase().includes(q));
    }, [resumes, search]);

    const totalPages = Math.max(1, Math.ceil(filtered.length / PAGE_SIZE));
    const currentPage = Math.min(page, totalPages);
    const paginated = filtered.slice(
        (currentPage - 1) * PAGE_SIZE,
        currentPage * PAGE_SIZE
    );

    const handleDeleteConfirm = async () => {
        if (!deleteTarget || deleting) return;
        setDeleting(true);

        try {
            await dashboardApi.deleteResume(deleteTarget.id);
            setResumes((prev) => prev.filter((r) => r.id !== deleteTarget.id));
            pushToast({
                variant: 'success',
                title: `Резюме «${deleteTarget.title}» видалено`,
            });
            setDeleteTarget(null);
        } catch (err) {
            pushToast({
                variant: 'error',
                title: 'Не вдалося видалити резюме',
                description: err instanceof Error ? err.message : 'Спробуйте ще раз.',
            });
        } finally {
            setDeleting(false);
        }
    };

    const handlePublish = async (item: ResumeListItemResponse) => {
        if (publishingId) return;
        setPublishingId(item.id);

        try {
            const res = await resumeEditorApi.publishResume(item.id);
            await loadResumes();
            const slug = res.slug || res.publicUrl?.split('/').pop();
            pushToast({
                variant: 'success',
                title: 'Резюме опубліковано',
                description: slug ? `Доступне за посиланням /r/${slug}` : undefined,
            });
        } catch (err) {
            pushToast({
                variant: 'error',
                title: 'Помилка публікації',
                description: err instanceof Error ? err.message : 'Спробуйте ще раз.',
            });
        } finally {
            setPublishingId(null);
        }
    };

    return (
        <div className="flex flex-col gap-6">
            <div className="flex flex-wrap items-center justify-between gap-4">
                <div>
                    <h1 className="text-2xl font-bold tracking-tight sm:text-3xl">Мої резюме</h1>
                    <p className="mt-1 text-sm text-text-muted">
                        Редагуйте чернетки, керуйте версіями та публікуйте актуальні резюме.
                    </p>
                </div>

                <Button onClick={() => setCreateOpen(true)}>+ Створити резюме</Button>
            </div>

            {resumes.length > 0 && (
                <div className="max-w-sm">
                    <Input
                        aria-label="Пошук серед моїх резюме"
                        placeholder="Пошук за назвою..."
                        value={search}
                        onChange={(e) => {
                            setSearch(e.target.value);
                            setPage(1);
                        }}
                    />
                </div>
            )}

            {error && (
                <div className="flex items-center justify-between gap-4">
                    <ToastBanner variant="error" title="Помилка" description={error} />
                    <Button variant="outline" size="sm" onClick={() => void loadResumes()}>
                        Повторити
                    </Button>
                </div>
            )}

            {loading ? (
                <div className="grid grid-cols-1 gap-4 md:grid-cols-2 lg:grid-cols-3">
                    {[1, 2, 3].map((i) => (
                        <Card key={i}>
                            <Skeleton variant="text" lines={4} />
                        </Card>
                    ))}
                </div>
            ) : paginated.length === 0 ? (
                <EmptyState
                    title={search ? 'Нічого не знайдено' : 'Список резюме порожній'}
                    description={
                        search
                            ? 'Спробуйте змінити пошуковий запит.'
                            : 'Створіть своє перше резюме, обравши один із шаблонів.'
                    }
                    action={
                        !search ? (
                            <Button onClick={() => setCreateOpen(true)}>Створити резюме</Button>
                        ) : undefined
                    }
                />
            ) : (
                <>
                    <div className="grid grid-cols-1 gap-5 md:grid-cols-2 lg:grid-cols-3">
                        {paginated.map((item) => {
                            const isPublished = item.status.toLowerCase() === 'published';
                            return (
                                <Card key={item.id} interactive className="flex flex-col justify-between">
                                    <CardHeader>
                                        <div className="flex items-start justify-between gap-2">
                                            <CardTitle className="line-clamp-1">{item.title}</CardTitle>
                                            <Badge variant={isPublished ? 'success' : 'neutral'} dot>
                                                {isPublished ? 'Published' : 'Draft'}
                                            </Badge>
                                        </div>
                                        <CardDescription>
                                            Оновлено: {new Date(item.updatedAt).toLocaleString('uk-UA')}
                                        </CardDescription>
                                    </CardHeader>

                                    <div className="flex flex-wrap gap-2">
                                        <Button
                                            size="sm"
                                            variant="ghost"
                                            onClick={() => setVersionsTarget(item)}
                                        >
                                            Історія версій
                                        </Button>
                                        <Button
                                            size="sm"
                                            variant="ghost"
                                            loading={publishingId === item.id}
                                            onClick={() => void handlePublish(item)}
                                        >
                                            Опублікувати
                                        </Button>
                                    </div>

                                    <CardFooter>
                                        <Button
                                            size="sm"
                                            variant="danger"
                                            onClick={() => setDeleteTarget(item)}
                                        >
                                            Видалити
                                        </Button>
                                        <Link href={`/editor/${item.id}`}>
                                            <Button size="sm">Редагувати</Button>
                                        </Link>
                                    </CardFooter>
                                </Card>
                            );
                        })}
                    </div>

                    <div className="flex justify-center pt-2">
                        <Pagination
                            page={currentPage}
                            totalPages={totalPages}
                            onPageChange={setPage}
                        />
                    </div>
                </>
            )}

            {/* Create Modal */}
            <CreateResumeModal open={createOpen} onClose={() => setCreateOpen(false)} />

            {/* Version History Modal */}
            <VersionHistoryModal
                resumeId={versionsTarget?.id ?? null}
                resumeTitle={versionsTarget?.title ?? ''}
                onClose={() => setVersionsTarget(null)}
                onRestored={() => void loadResumes()}
            />

            {/* Destructive Delete Confirmation Modal (AC1 US3E11) */}
            <Modal
                open={Boolean(deleteTarget)}
                onClose={() => !deleting && setDeleteTarget(null)}
                title="Видалити резюме?"
                description={`Ви дійсно хочете остаточно видалити резюме «${deleteTarget?.title ?? ''}»? Цю дію неможливо скасувати.`}
                footer={
                    <>
                        <Button
                            variant="ghost"
                            disabled={deleting}
                            onClick={() => setDeleteTarget(null)}
                        >
                            Скасувати
                        </Button>
                        <Button
                            variant="danger"
                            loading={deleting}
                            onClick={() => void handleDeleteConfirm()}
                        >
                            Так, видалити
                        </Button>
                    </>
                }
            >
                <p className="text-text-muted">
                    Усі версії та публічне посилання цього резюме також стануть недоступними.
                </p>
            </Modal>
        </div>
    );
}