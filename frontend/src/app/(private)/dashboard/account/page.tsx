'use client';

import React, { useCallback, useEffect, useState } from 'react';
import {
    Badge,
    Button,
    Card,
    CardContent,
    CardDescription,
    CardHeader,
    CardTitle,
    Input,
    Modal,
    ToastBanner,
    useToast,
} from '@/components/UI';
import { useAuthStore } from '@/features/auth/authStore';
import { dashboardApi } from '@/lib/api/dashboardApi';
import {
    ApiError,
    type AccountDeletionStatusResponse,
    type UserDto,
} from '@/lib/api/types';

const DELETION_STORAGE_KEY = 'rm_account_deletion_req';
const CONFIRMATION_PHRASE = 'DELETE';

export default function DashboardAccountPage() {
    const { pushToast } = useToast();
    const user = useAuthStore((s) => s.user) as UserDto | null;

    const [deleteModalOpen, setDeleteModalOpen] = useState(false);
    const [confirmationPhrase, setConfirmationPhrase] = useState('');
    const [submittingDelete, setSubmittingDelete] = useState(false);
    const [deleteError, setDeleteError] = useState<string | null>(null);

    const [deletionRecord, setDeletionRecord] =
        useState<AccountDeletionStatusResponse | null>(null);
    const [refreshingStatus, setRefreshingStatus] = useState(false);

    const fetchActualDeletionStatus = useCallback(
        async (requestId: string, token?: string | null) => {
            setRefreshingStatus(true);
            try {
                const status = await dashboardApi.getAccountDeletionStatus(requestId, token);
                setDeletionRecord(status);
            } catch {
                // Залишаємо останній відомий стан
            } finally {
                setRefreshingStatus(false);
            }
        },
        []
    );

    useEffect(() => {
        if (typeof window === 'undefined') return;
        const raw = localStorage.getItem(DELETION_STORAGE_KEY);
        if (!raw) return;

        try {
            const saved = JSON.parse(raw) as {
                requestId: string;
                statusAccessToken?: string | null;
            };
            if (saved.requestId) {
                void fetchActualDeletionStatus(saved.requestId, saved.statusAccessToken);
            }
        } catch {
            // ignore
        }
    }, [fetchActualDeletionStatus]);

    const handleRequestAccountDeletion = async (e: React.FormEvent) => {
        e.preventDefault();
        if (submittingDelete) return;

        setSubmittingDelete(true);
        setDeleteError(null);

        try {
            const response = await dashboardApi.deleteAccount({
                confirmationPhrase: confirmationPhrase.trim(),
            });

            localStorage.setItem(
                DELETION_STORAGE_KEY,
                JSON.stringify({
                    requestId: response.requestId,
                    statusAccessToken: response.statusAccessToken ?? null,
                })
            );

            setDeletionRecord(response);
            setDeleteModalOpen(false);
            setConfirmationPhrase('');

            pushToast({
                variant: 'warning',
                title: 'Заявку на видалення акаунта прийнято',
                description: `Поточний статус: ${response.status}`,
            });

            // Запитуємо фактичний стан із GET /api/account/deletion-status/{requestId}
            await fetchActualDeletionStatus(
                response.requestId,
                response.statusAccessToken
            );
        } catch (err) {
            setDeleteError(
                err instanceof ApiError
                    ? err.message
                    : 'Не вдалося створити заявку на видалення акаунта.'
            );
        } finally {
            setSubmittingDelete(false);
        }
    };

    return (
        <div className="mx-auto max-w-3xl flex flex-col gap-6">
            <div>
                <h1 className="text-2xl font-bold tracking-tight sm:text-3xl">
                    Налаштування акаунта
                </h1>
                <p className="mt-1 text-sm text-text-muted">
                    Інформація про ваш профіль Telegram та керування обліковим записом.
                </p>
            </div>

            {/* Profile Summary */}
            <Card>
                <CardHeader>
                    <CardTitle>Профіль користувача</CardTitle>
                    <CardDescription>Авторизація виконана через Telegram Bot OTP.</CardDescription>
                </CardHeader>
                <CardContent className="grid grid-cols-1 gap-4 sm:grid-cols-2 text-sm">
                    <div>
                        <p className="text-xs text-text-muted">Ім’я</p>
                        <p className="font-medium mt-0.5">
                            {[user?.firstName, user?.lastName].filter(Boolean).join(' ') || '—'}
                        </p>
                    </div>
                    <div>
                        <p className="text-xs text-text-muted">Telegram Username</p>
                        <p className="font-medium mt-0.5">
                            {user?.username ? `@${user.username}` : '—'}
                        </p>
                    </div>
                    <div>
                        <p className="text-xs text-text-muted">ID акаунта</p>
                        <p className="font-mono text-xs mt-0.5">{user?.id ?? '—'}</p>
                    </div>
                    <div>
                        <p className="text-xs text-text-muted">Роль</p>
                        <p className="font-medium mt-0.5">{user?.role ?? 'User'}</p>
                    </div>
                </CardContent>
            </Card>

            {/* Account Deletion Status (Actual Epic 5 status, not optimistic "deleted") */}
            {deletionRecord && (
                <Card className="border-warning bg-warning-bg/40">
                    <CardHeader>
                        <div className="flex flex-wrap items-center justify-between gap-2">
                            <CardTitle>Статус видалення акаунта</CardTitle>
                            <Badge variant="warning" dot>
                                {deletionRecord.status}
                            </Badge>
                        </div>
                        <CardDescription>
                            ID заявки: <span className="font-mono">{deletionRecord.requestId}</span>
                        </CardDescription>
                    </CardHeader>
                    <CardContent className="flex flex-wrap items-center justify-between gap-4">
                        <div className="text-xs text-text-muted">
                            <p>
                                Під час обробки заявки створення та редагування резюме заблоковані системою.
                            </p>
                            {deletionRecord.completedAt && (
                                <p className="mt-1">
                                    Завершено:{' '}
                                    {new Date(deletionRecord.completedAt).toLocaleString('uk-UA')}
                                </p>
                            )}
                        </div>

                        <Button
                            size="sm"
                            variant="outline"
                            loading={refreshingStatus}
                            onClick={() =>
                                void fetchActualDeletionStatus(
                                    deletionRecord.requestId,
                                    deletionRecord.statusAccessToken
                                )
                            }
                        >
                            Оновити статус
                        </Button>
                    </CardContent>
                </Card>
            )}

            {/* Danger Zone */}
            <Card className="border-error/40">
                <CardHeader>
                    <CardTitle className="text-error">Небезпечна зона</CardTitle>
                    <CardDescription>
                        Видалення акаунта запланує остаточне очищення всіх ваших резюме, фотографій та історії платежів.
                    </CardDescription>
                </CardHeader>
                <CardContent>
                    <Button
                        variant="danger"
                        disabled={Boolean(deletionRecord)}
                        onClick={() => {
                            setDeleteError(null);
                            setDeleteModalOpen(true);
                        }}
                    >
                        {deletionRecord ? 'Видалення вже заплановано' : 'Видалити акаунт'}
                    </Button>
                </CardContent>
            </Card>

            {/* Confirmation Modal */}
            <Modal
                open={deleteModalOpen}
                onClose={() => !submittingDelete && setDeleteModalOpen(false)}
                title="Підтвердження видалення акаунта"
                description={`Введіть слово ${CONFIRMATION_PHRASE}, щоб підтвердити видалення профілю та всіх резюме.`}
                footer={
                    <>
                        <Button
                            variant="ghost"
                            disabled={submittingDelete}
                            onClick={() => setDeleteModalOpen(false)}
                        >
                            Скасувати
                        </Button>
                        <Button
                            type="submit"
                            form="delete-account-form"
                            variant="danger"
                            loading={submittingDelete}
                            disabled={confirmationPhrase.trim() !== CONFIRMATION_PHRASE}
                        >
                            Запланувати видалення
                        </Button>
                    </>
                }
            >
                <form
                    id="delete-account-form"
                    onSubmit={handleRequestAccountDeletion}
                    className="flex flex-col gap-4"
                >
                    {deleteError && (
                        <ToastBanner variant="error" title="Помилка" description={deleteError} />
                    )}

                    <Input
                        label={`Введіть "${CONFIRMATION_PHRASE}" для підтвердження`}
                        placeholder={CONFIRMATION_PHRASE}
                        value={confirmationPhrase}
                        disabled={submittingDelete}
                        onChange={(e) => setConfirmationPhrase(e.target.value)}
                    />
                </form>
            </Modal>
        </div>
    );
}