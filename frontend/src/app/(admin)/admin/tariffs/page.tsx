'use client';

import React, { useCallback, useEffect, useState } from 'react';
import {
    Badge,
    Button,
    EmptyState,
    Input,
    Modal,
    Pagination,
    Table,
    ToastBanner,
    useToast,
} from '@/components/UI';
import { adminApi } from '@/lib/api/adminApi';
import { ApiError, type TariffPlanResponse } from '@/lib/api/types';

export default function AdminTariffsPage() {
    const { pushToast } = useToast();

    const [plans, setPlans] = useState<TariffPlanResponse[]>([]);
    const [totalCount, setTotalCount] = useState(0);
    const [page, setPage] = useState(1);
    const pageSize = 10;

    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);

    // Create modal
    const [createOpen, setCreateOpen] = useState(false);
    const [creating, setCreating] = useState(false);
    const [createForm, setCreateForm] = useState({
        name: '',
        price: '199',
        currency: 'UAH',
        durationDays: '30',
        featureIdsRaw: '',
        isActive: true,
    });

    // Edit modal
    const [editTarget, setEditTarget] = useState<TariffPlanResponse | null>(null);
    const [editFeatureIdsRaw, setEditFeatureIdsRaw] = useState('');
    const [savingEdit, setSavingEdit] = useState(false);

    // Delete modal
    const [deleteTarget, setDeleteTarget] = useState<TariffPlanResponse | null>(null);
    const [deleting, setDeleting] = useState(false);

    const loadPlans = useCallback(
        async (targetPage = page) => {
            setLoading(true);
            setError(null);

            try {
                const res = await adminApi.getTariffPlansPage({
                    page: targetPage,
                    pageSize,
                });
                setPlans(res.items);
                setTotalCount(res.totalCount);
                setPage(res.page);
            } catch (err) {
                setError(
                    err instanceof ApiError
                        ? err.message
                        : 'Не вдалося завантажити тарифні плани.'
                );
            } finally {
                setLoading(false);
            }
        },
        [page]
    );

    useEffect(() => {
        void loadPlans(1);
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, []);

    const parseGuidList = (raw: string): string[] =>
        raw
            .split(',')
            .map((s) => s.trim())
            .filter(Boolean);

    const handleCreateSubmit = async (e: React.FormEvent) => {
        e.preventDefault();
        if (creating) return;
        setCreating(true);

        try {
            await adminApi.createTariffPlan({
                name: createForm.name.trim(),
                price: Number(createForm.price),
                currency: createForm.currency.trim().toUpperCase(),
                durationDays: Number(createForm.durationDays),
                featureIds: parseGuidList(createForm.featureIdsRaw),
                isActive: createForm.isActive,
            });

            pushToast({ variant: 'success', title: 'Тарифний план створено' });
            setCreateOpen(false);
            setCreateForm({
                name: '',
                price: '199',
                currency: 'UAH',
                durationDays: '30',
                featureIdsRaw: '',
                isActive: true,
            });
            await loadPlans(1);
        } catch (err) {
            pushToast({
                variant: 'error',
                title: 'Помилка створення тарифу',
                description: err instanceof Error ? err.message : 'Перевірте введені поля.',
            });
        } finally {
            setCreating(false);
        }
    };

    const openEdit = (plan: TariffPlanResponse) => {
        setEditTarget(plan);
        setEditFeatureIdsRaw(plan.features.map((f) => f.id).join(', '));
    };

    const handleEditSubmit = async (e: React.FormEvent) => {
        e.preventDefault();
        if (!editTarget || savingEdit) return;
        setSavingEdit(true);

        try {
            await adminApi.updateTariffPlan(editTarget.id, {
                name: editTarget.name,
                price: Number(editTarget.price),
                currency: editTarget.currency,
                durationDays: Number(editTarget.durationDays),
                featureIds: parseGuidList(editFeatureIdsRaw),
                isActive: editTarget.isActive,
                rowVersion: editTarget.rowVersion,
            });

            pushToast({ variant: 'success', title: 'Тарифний план оновлено' });
            setEditTarget(null);
            await loadPlans(page);
        } catch (err) {
            pushToast({
                variant: 'error',
                title: 'Помилка оновлення тарифу',
                description:
                    err instanceof ApiError && err.status === 409
                        ? 'Конфлікт одночасного редагування. Оновіть сторінку.'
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
            await adminApi.deleteTariffPlan(deleteTarget.id);
            pushToast({
                variant: 'success',
                title: `Тариф «${deleteTarget.name}» видалено`,
            });
            setDeleteTarget(null);
            await loadPlans(page);
        } catch (err) {
            pushToast({
                variant: 'error',
                title: 'Неможливо видалити тариф',
                description:
                    err instanceof ApiError && err.status === 409
                        ? 'Цей тариф використовується активними підписками. Зробіть його неактивним замість видалення.'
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
                        Тарифні плани
                    </h1>
                    <p className="mt-1 text-sm text-text-muted">
                        Налаштовуйте вартість підписок, тривалість доступу та набір функцій.
                    </p>
                </div>

                <Button onClick={() => setCreateOpen(true)}>+ Новий тариф</Button>
            </div>

            {error && (
                <div className="flex items-center justify-between gap-4">
                    <ToastBanner variant="error" title="Помилка" description={error} />
                    <Button size="sm" variant="outline" onClick={() => void loadPlans(page)}>
                        Повторити
                    </Button>
                </div>
            )}

            <Table<TariffPlanResponse>
                loading={loading}
                data={plans}
                keyExtractor={(row) => row.id}
                ariaLabel="Таблиця тарифних планів"
                emptyState={
                    <EmptyState
                        title="Тарифні плани ще не створені"
                        description="Додайте перший тарифний план для підписок користувачів."
                        action={
                            <Button onClick={() => setCreateOpen(true)}>Створити тариф</Button>
                        }
                    />
                }
                columns={[
                    {
                        key: 'name',
                        header: 'Назва',
                        render: (r) => <span className="font-semibold">{r.name}</span>,
                    },
                    {
                        key: 'price',
                        header: 'Вартість',
                        render: (r) => `${r.price} ${r.currency}`,
                    },
                    {
                        key: 'durationDays',
                        header: 'Тривалість',
                        render: (r) => `${r.durationDays} дн.`,
                    },
                    {
                        key: 'features',
                        header: 'Функції',
                        render: (r) =>
                            r.features.length > 0 ? (
                                <div className="flex flex-wrap gap-1">
                                    {r.features.map((f) => (
                                        <Badge key={f.id} variant="neutral">
                                            {f.code}
                                        </Badge>
                                    ))}
                                </div>
                            ) : (
                                <span className="text-xs text-text-muted">—</span>
                            ),
                    },
                    {
                        key: 'isActive',
                        header: 'Статус',
                        render: (r) => (
                            <Badge variant={r.isActive ? 'success' : 'neutral'} dot>
                                {r.isActive ? 'Активний' : 'Неактивний'}
                            </Badge>
                        ),
                    },
                    {
                        key: 'actions',
                        header: 'Дії',
                        align: 'right',
                        render: (r) => (
                            <div className="inline-flex gap-2">
                                <Button size="sm" variant="outline" onClick={() => openEdit(r)}>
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
                    onPageChange={(nextPage) => void loadPlans(nextPage)}
                />
            </div>

            {/* Create Tariff Modal */}
            <Modal
                open={createOpen}
                onClose={() => !creating && setCreateOpen(false)}
                title="Створити тарифний план"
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
                            form="admin-create-tariff-form"
                            loading={creating}
                        >
                            Створити
                        </Button>
                    </>
                }
            >
                <form
                    id="admin-create-tariff-form"
                    onSubmit={handleCreateSubmit}
                    className="flex flex-col gap-3"
                >
                    <Input
                        label="Назва тарифу"
                        required
                        placeholder="Pro Monthly"
                        value={createForm.name}
                        onChange={(e) =>
                            setCreateForm((p) => ({ ...p, name: e.target.value }))
                        }
                    />
                    <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                        <Input
                            label="Ціна"
                            type="number"
                            min={0}
                            step="0.01"
                            required
                            value={createForm.price}
                            onChange={(e) =>
                                setCreateForm((p) => ({ ...p, price: e.target.value }))
                            }
                        />
                        <Input
                            label="Валюта"
                            required
                            value={createForm.currency}
                            onChange={(e) =>
                                setCreateForm((p) => ({ ...p, currency: e.target.value }))
                            }
                        />
                        <Input
                            label="Днів дії"
                            type="number"
                            min={1}
                            required
                            value={createForm.durationDays}
                            onChange={(e) =>
                                setCreateForm((p) => ({ ...p, durationDays: e.target.value }))
                            }
                        />
                    </div>

                    <Input
                        label="ID функцій (GUID через кому, опціонально)"
                        placeholder="xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx"
                        value={createForm.featureIdsRaw}
                        onChange={(e) =>
                            setCreateForm((p) => ({ ...p, featureIdsRaw: e.target.value }))
                        }
                    />

                    <label className="inline-flex items-center gap-2 text-sm">
                        <input
                            type="checkbox"
                            checked={createForm.isActive}
                            onChange={(e) =>
                                setCreateForm((p) => ({ ...p, isActive: e.target.checked }))
                            }
                        />
                        Тариф активний і доступний для покупки
                    </label>
                </form>
            </Modal>

            {/* Edit Tariff Modal */}
            <Modal
                open={Boolean(editTarget)}
                onClose={() => !savingEdit && setEditTarget(null)}
                title={`Редагування тарифу: ${editTarget?.name ?? ''}`}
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
                            form="admin-edit-tariff-form"
                            loading={savingEdit}
                        >
                            Зберегти
                        </Button>
                    </>
                }
            >
                {editTarget && (
                    <form
                        id="admin-edit-tariff-form"
                        onSubmit={handleEditSubmit}
                        className="flex flex-col gap-3"
                    >
                        <Input
                            label="Назва тарифу"
                            required
                            value={editTarget.name}
                            onChange={(e) =>
                                setEditTarget({ ...editTarget, name: e.target.value })
                            }
                        />
                        <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                            <Input
                                label="Ціна"
                                type="number"
                                min={0}
                                step="0.01"
                                required
                                value={editTarget.price}
                                onChange={(e) =>
                                    setEditTarget({
                                        ...editTarget,
                                        price: Number(e.target.value),
                                    })
                                }
                            />
                            <Input
                                label="Валюта"
                                required
                                value={editTarget.currency}
                                onChange={(e) =>
                                    setEditTarget({ ...editTarget, currency: e.target.value })
                                }
                            />
                            <Input
                                label="Днів дії"
                                type="number"
                                min={1}
                                required
                                value={editTarget.durationDays}
                                onChange={(e) =>
                                    setEditTarget({
                                        ...editTarget,
                                        durationDays: Number(e.target.value),
                                    })
                                }
                            />
                        </div>

                        <Input
                            label="ID функцій (GUID через кому)"
                            value={editFeatureIdsRaw}
                            onChange={(e) => setEditFeatureIdsRaw(e.target.value)}
                        />

                        <label className="inline-flex items-center gap-2 text-sm">
                            <input
                                type="checkbox"
                                checked={editTarget.isActive}
                                onChange={(e) =>
                                    setEditTarget({ ...editTarget, isActive: e.target.checked })
                                }
                            />
                            Активний
                        </label>
                    </form>
                )}
            </Modal>

            {/* Delete Tariff Modal */}
            <Modal
                open={Boolean(deleteTarget)}
                onClose={() => !deleting && setDeleteTarget(null)}
                title="Видалити тарифний план?"
                description={`Підтвердьте видалення тарифу «${deleteTarget?.name ?? ''}».`}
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
                    Якщо тариф використовується у платежах чи підписках, система відхилить видалення.
                </p>
            </Modal>
        </div>
    );
}