'use client';

import React, { useCallback, useEffect, useState } from 'react';
import {
    Badge,
    Button,
    EmptyState,
    FileUpload,
    Input,
    Modal,
    Pagination,
    Select,
    Table,
    ToastBanner,
    useToast,
} from '@/components/UI';
import { adminApi } from '@/lib/api/adminApi';
import {
    ApiError,
    type AdminTemplateListItemResponse,
    type AdminTemplateResponse,
} from '@/lib/api/types';

export default function AdminTemplatesPage() {
    const { pushToast } = useToast();

    const [items, setItems] = useState<AdminTemplateListItemResponse[]>([]);
    const [totalCount, setTotalCount] = useState(0);
    const [page, setPage] = useState(1);
    const pageSize = 10;

    const [publishedFilter, setPublishedFilter] = useState<'all' | 'true' | 'false'>('all');
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);

    // Create modal state
    const [createOpen, setCreateOpen] = useState(false);
    const [creating, setCreating] = useState(false);
    const [createForm, setCreateForm] = useState({
        name: '',
        slug: '',
        description: '',
        category: 'Modern',
        isPremium: false,
        rendererKey: 'default-v1',
    });
    const [layoutFile, setLayoutFile] = useState<File | null>(null);
    const [previewFile, setPreviewFile] = useState<File | null>(null);

    // Edit modal state
    const [editTarget, setEditTarget] = useState<AdminTemplateResponse | null>(null);
    const [loadingEdit, setLoadingEdit] = useState(false);
    const [savingEdit, setSavingEdit] = useState(false);

    // Delete modal state
    const [deleteTarget, setDeleteTarget] =
        useState<AdminTemplateListItemResponse | null>(null);
    const [deleting, setDeleting] = useState(false);

    const loadTemplates = useCallback(
        async (targetPage = page) => {
            setLoading(true);
            setError(null);

            try {
                const res = await adminApi.getTemplatesPage({
                    page: targetPage,
                    pageSize,
                    isPublished:
                        publishedFilter === 'all' ? undefined : publishedFilter === 'true',
                });
                setItems(res.items);
                setTotalCount(res.totalCount);
                setPage(res.page);
            } catch (err) {
                setError(
                    err instanceof ApiError
                        ? err.message
                        : 'Не вдалося завантажити список шаблонів.'
                );
            } finally {
                setLoading(false);
            }
        },
        [page, publishedFilter]
    );

    useEffect(() => {
        void loadTemplates(1);
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [publishedFilter]);

    const handleCreateSubmit = async (e: React.FormEvent) => {
        e.preventDefault();
        if (!layoutFile || !previewFile || creating) return;

        setCreating(true);
        try {
            await adminApi.createTemplate(createForm, layoutFile, previewFile);
            pushToast({ variant: 'success', title: 'Шаблон успішно створено' });
            setCreateOpen(false);
            setLayoutFile(null);
            setPreviewFile(null);
            setCreateForm({
                name: '',
                slug: '',
                description: '',
                category: 'Modern',
                isPremium: false,
                rendererKey: 'default-v1',
            });
            await loadTemplates(1);
        } catch (err) {
            pushToast({
                variant: 'error',
                title: 'Помилка створення шаблону',
                description: err instanceof Error ? err.message : 'Перевірте дані та файли.',
            });
        } finally {
            setCreating(false);
        }
    };

    const openEditModal = async (id: string) => {
        setLoadingEdit(true);
        try {
            const full = await adminApi.getTemplateById(id);
            setEditTarget(full);
        } catch (err) {
            pushToast({
                variant: 'error',
                title: 'Не вдалося відкрити шаблон',
                description: err instanceof Error ? err.message : undefined,
            });
        } finally {
            setLoadingEdit(false);
        }
    };

    const handleEditSubmit = async (e: React.FormEvent) => {
        e.preventDefault();
        if (!editTarget || savingEdit) return;

        setSavingEdit(true);
        try {
            await adminApi.updateTemplate(editTarget.id, {
                name: editTarget.name,
                description: editTarget.description,
                category: editTarget.category,
                isPremium: editTarget.isPremium,
                isActive: editTarget.isActive,
                isPublished: editTarget.isPublished,
                rendererKey: editTarget.rendererKey,
                rowVersion: editTarget.rowVersion,
            });

            pushToast({ variant: 'success', title: 'Зміни шаблону збережено' });
            setEditTarget(null);
            await loadTemplates(page);
        } catch (err) {
            pushToast({
                variant: 'error',
                title: 'Не вдалося оновити шаблон',
                description:
                    err instanceof ApiError && err.status === 409
                        ? 'Конфлікт версій або рендерер шаблону ще не готовий до публікації.'
                        : err instanceof Error
                            ? err.message
                            : 'Спробуйте ще раз.',
            });
        } finally {
            setSavingEdit(false);
        }
    };

    const handleDeleteConfirm = async () => {
        if (!deleteTarget || deleting) return;
        setDeleting(true);

        try {
            await adminApi.deleteTemplate(deleteTarget.id);
            pushToast({
                variant: 'success',
                title: `Шаблон «${deleteTarget.name}» видалено`,
            });
            setDeleteTarget(null);
            await loadTemplates(page);
        } catch (err) {
            pushToast({
                variant: 'error',
                title: 'Неможливо видалити шаблон',
                description:
                    err instanceof ApiError && err.status === 409
                        ? 'Шаблон використовується у наявних резюме. Спочатку зніміть його з публікації.'
                        : err instanceof Error
                            ? err.message
                            : 'Помилка видалення.',
            });
        } finally {
            setDeleting(false);
        }
    };

    const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

    return (
        <div className="flex flex-col gap-6">
            <div className="flex flex-wrap items-center justify-between gap-4">
                <div>
                    <h1 className="text-2xl font-bold tracking-tight sm:text-3xl">
                        Керування шаблонами
                    </h1>
                    <p className="mt-1 text-sm text-text-muted">
                        Завантажуйте макети резюме, керуйте статусом публікації та рівнем доступу Free / Pro.
                    </p>
                </div>

                <Button onClick={() => setCreateOpen(true)}>+ Додати шаблон</Button>
            </div>

            {/* Filters */}
            <div className="max-w-xs">
                <Select
                    label="Статус публікації"
                    value={publishedFilter}
                    options={[
                        { value: 'all', label: 'Усі шаблони' },
                        { value: 'true', label: 'Опубліковані' },
                        { value: 'false', label: 'Неопубліковані (Чернетки)' },
                    ]}
                    onChange={(e) =>
                        setPublishedFilter(e.target.value as 'all' | 'true' | 'false')
                    }
                />
            </div>

            {error && (
                <div className="flex items-center justify-between gap-4">
                    <ToastBanner variant="error" title="Помилка" description={error} />
                    <Button size="sm" variant="outline" onClick={() => void loadTemplates(page)}>
                        Повторити
                    </Button>
                </div>
            )}

            <Table<AdminTemplateListItemResponse>
                loading={loading}
                data={items}
                keyExtractor={(row) => row.id}
                ariaLabel="Таблиця шаблонів резюме"
                emptyState={
                    <EmptyState
                        title="Шаблонів не знайдено"
                        description="Додайте перший шаблон із JSON-макетом та прев’ю зображенням."
                        action={
                            <Button onClick={() => setCreateOpen(true)}>Додати шаблон</Button>
                        }
                    />
                }
                columns={[
                    {
                        key: 'name',
                        header: 'Назва / Slug',
                        render: (r) => (
                            <div>
                                <p className="font-semibold text-text">{r.name}</p>
                                <p className="font-mono text-xs text-text-muted">{r.slug}</p>
                            </div>
                        ),
                    },
                    { key: 'category', header: 'Категорія' },
                    {
                        key: 'isPremium',
                        header: 'Доступ',
                        render: (r) => (
                            <Badge variant={r.isPremium ? 'primary' : 'success'}>
                                {r.isPremium ? 'Pro' : 'Free'}
                            </Badge>
                        ),
                    },
                    {
                        key: 'isPublished',
                        header: 'Статус',
                        render: (r) => (
                            <div className="flex flex-wrap gap-1.5">
                                <Badge variant={r.isPublished ? 'success' : 'neutral'} dot>
                                    {r.isPublished ? 'Published' : 'Hidden'}
                                </Badge>
                                {!r.rendererReady && (
                                    <Badge variant="warning">Renderer Not Ready</Badge>
                                )}
                            </div>
                        ),
                    },
                    {
                        key: 'updatedAt',
                        header: 'Оновлено',
                        render: (r) => new Date(r.updatedAt).toLocaleDateString('uk-UA'),
                    },
                    {
                        key: 'actions',
                        header: 'Дії',
                        align: 'right',
                        render: (r) => (
                            <div className="inline-flex gap-2">
                                <Button
                                    size="sm"
                                    variant="outline"
                                    disabled={loadingEdit}
                                    onClick={() => void openEditModal(r.id)}
                                >
                                    Редагувати
                                </Button>
                                <Button
                                    size="sm"
                                    variant="danger"
                                    onClick={() => setDeleteTarget(r)}
                                >
                                    Видалити
                                </Button>
                            </div>
                        ),
                    },
                ]}
            />

            <div className="flex justify-center">
                <Pagination
                    page={page}
                    totalPages={totalPages}
                    onPageChange={(nextPage) => void loadTemplates(nextPage)}
                />
            </div>

            {/* Create Template Modal */}
            <Modal
                open={createOpen}
                onClose={() => !creating && setCreateOpen(false)}
                title="Новий шаблон резюме"
                description="Завантажте JSON-схему верстки та прев’ю зображення."
                footer={
                    <>
                        <Button
                            variant="ghost"
                            disabled={creating}
                            onClick={() => setCreateOpen(false)}
                        >
                            Скасувати
                        </Button>
                        <Button
                            type="submit"
                            form="admin-create-template-form"
                            loading={creating}
                            disabled={!layoutFile || !previewFile}
                        >
                            Створити шаблон
                        </Button>
                    </>
                }
            >
                <form
                    id="admin-create-template-form"
                    onSubmit={handleCreateSubmit}
                    className="flex flex-col gap-3"
                >
                    <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                        <Input
                            label="Назва"
                            required
                            value={createForm.name}
                            onChange={(e) =>
                                setCreateForm((p) => ({ ...p, name: e.target.value }))
                            }
                        />
                        <Input
                            label="Slug (латиницею)"
                            required
                            placeholder="modern-minimal"
                            value={createForm.slug}
                            onChange={(e) =>
                                setCreateForm((p) => ({ ...p, slug: e.target.value }))
                            }
                        />
                        <Input
                            label="Категорія"
                            required
                            value={createForm.category}
                            onChange={(e) =>
                                setCreateForm((p) => ({ ...p, category: e.target.value }))
                            }
                        />
                        <Input
                            label="Renderer Key"
                            required
                            value={createForm.rendererKey}
                            onChange={(e) =>
                                setCreateForm((p) => ({ ...p, rendererKey: e.target.value }))
                            }
                        />
                    </div>

                    <Input
                        label="Опис"
                        value={createForm.description}
                        onChange={(e) =>
                            setCreateForm((p) => ({ ...p, description: e.target.value }))
                        }
                    />

                    <label className="inline-flex items-center gap-2 text-sm">
                        <input
                            type="checkbox"
                            checked={createForm.isPremium}
                            onChange={(e) =>
                                setCreateForm((p) => ({ ...p, isPremium: e.target.checked }))
                            }
                        />
                        Преміум-шаблон (тільки для Pro-підписки)
                    </label>

                    <FileUpload
                        label="Файл макета (layout.json)"
                        accept="application/json,.json"
                        maxSizeBytes={2 * 1024 * 1024}
                        fileName={layoutFile?.name ?? null}
                        onFileSelect={setLayoutFile}
                        onClear={() => setLayoutFile(null)}
                    />

                    <FileUpload
                        label="Зображення прев’ю (PNG / JPG / WebP)"
                        accept="image/png,image/jpeg,image/webp"
                        maxSizeBytes={5 * 1024 * 1024}
                        fileName={previewFile?.name ?? null}
                        onFileSelect={setPreviewFile}
                        onClear={() => setPreviewFile(null)}
                    />
                </form>
            </Modal>

            {/* Edit Template Modal */}
            <Modal
                open={Boolean(editTarget)}
                onClose={() => !savingEdit && setEditTarget(null)}
                title={`Редагування: ${editTarget?.name ?? ''}`}
                footer={
                    <>
                        <Button
                            variant="ghost"
                            disabled={savingEdit}
                            onClick={() => setEditTarget(null)}
                        >
                            Скасувати
                        </Button>
                        <Button
                            type="submit"
                            form="admin-edit-template-form"
                            loading={savingEdit}
                        >
                            Зберегти
                        </Button>
                    </>
                }
            >
                {editTarget && (
                    <form
                        id="admin-edit-template-form"
                        onSubmit={handleEditSubmit}
                        className="flex flex-col gap-3"
                    >
                        <Input
                            label="Назва"
                            required
                            value={editTarget.name}
                            onChange={(e) =>
                                setEditTarget({ ...editTarget, name: e.target.value })
                            }
                        />
                        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                            <Input
                                label="Категорія"
                                required
                                value={editTarget.category}
                                onChange={(e) =>
                                    setEditTarget({ ...editTarget, category: e.target.value })
                                }
                            />
                            <Input
                                label="Renderer Key"
                                required
                                value={editTarget.rendererKey}
                                onChange={(e) =>
                                    setEditTarget({ ...editTarget, rendererKey: e.target.value })
                                }
                            />
                        </div>
                        <Input
                            label="Опис"
                            value={editTarget.description}
                            onChange={(e) =>
                                setEditTarget({ ...editTarget, description: e.target.value })
                            }
                        />

                        <div className="flex flex-col gap-2 pt-1 text-sm">
                            <label className="inline-flex items-center gap-2">
                                <input
                                    type="checkbox"
                                    checked={editTarget.isPremium}
                                    onChange={(e) =>
                                        setEditTarget({ ...editTarget, isPremium: e.target.checked })
                                    }
                                />
                                Преміум-шаблон (Pro)
                            </label>

                            <label className="inline-flex items-center gap-2">
                                <input
                                    type="checkbox"
                                    checked={editTarget.isActive}
                                    onChange={(e) =>
                                        setEditTarget({ ...editTarget, isActive: e.target.checked })
                                    }
                                />
                                Активний у системі
                            </label>

                            <label className="inline-flex items-center gap-2">
                                <input
                                    type="checkbox"
                                    checked={editTarget.isPublished}
                                    onChange={(e) =>
                                        setEditTarget({ ...editTarget, isPublished: e.target.checked })
                                    }
                                />
                                Опублікований у публічному каталозі
                            </label>
                        </div>
                    </form>
                )}
            </Modal>

            {/* Delete Confirmation Modal */}
            <Modal
                open={Boolean(deleteTarget)}
                onClose={() => !deleting && setDeleteTarget(null)}
                title="Видалити шаблон?"
                description={`Ви впевнені, що хочете видалити шаблон «${deleteTarget?.name ?? ''}»?`}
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
                            Видалити
                        </Button>
                    </>
                }
            >
                <p className="text-text-muted">
                    Якщо хоча б одне резюме створено на основі цього шаблону, система заблокує видалення.
                </p>
            </Modal>
        </div>
    );
}