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
const CONFIRMATION_PHRASE = 'ВИДАЛИТИ АКАУНТ';

export default function DashboardAccountPage() {
    const { pushToast } = useToast();
    const user = useAuthStore((s) => s.user) as UserDto | null;
    const updateUser = useAuthStore((s) => s.updateUser);

    const [firstName, setFirstName] = useState(user?.firstName ?? '');
    const [lastName, setLastName] = useState(user?.lastName ?? '');
    const [phoneNumber, setPhoneNumber] = useState(user?.phoneNumber ?? '');
    const [savingProfile, setSavingProfile] = useState(false);
    const [profileError, setProfileError] = useState<string | null>(null);

    const [deleteModalOpen, setDeleteModalOpen] = useState(false);
    const [confirmationPhrase, setConfirmationPhrase] = useState('');
    const [submittingDelete, setSubmittingDelete] = useState(false);
    const [deleteError, setDeleteError] = useState<string | null>(null);

    const [deletionRecord, setDeletionRecord] =
        useState<AccountDeletionStatusResponse | null>(null);
    const [refreshingStatus, setRefreshingStatus] = useState(false);

    useEffect(() => {
        let cancelled = false;
        dashboardApi
            .getProfile()
            .then((profile) => {
                if (cancelled) return;
                updateUser(profile);
                setFirstName(profile.firstName ?? '');
                setLastName(profile.lastName ?? '');
                setPhoneNumber(profile.phoneNumber ?? '');
            })
            .catch(() => {
                // Використовуємо дані з поточного стану
            });

        return () => {
            cancelled = true;
        };
    }, [updateUser]);

    const handleSaveProfile = async (e: React.FormEvent) => {
        e.preventDefault();
        if (savingProfile) return;

        setSavingProfile(true);
        setProfileError(null);

        try {
            const updated = await dashboardApi.updateProfile({
                firstName: firstName.trim() || null,
                lastName: lastName.trim() || null,
                phoneNumber: phoneNumber.trim() || null,
            });
            updateUser(updated);
            setFirstName(updated.firstName ?? '');
            setLastName(updated.lastName ?? '');
            setPhoneNumber(updated.phoneNumber ?? '');

            pushToast({
                variant: 'success',
                title: 'Профіль оновлено',
                description: 'Контактні дані успішно збережено.',
            });
        } catch (err) {
            setProfileError(
                err instanceof ApiError
                    ? err.message
                    : 'Не вдалося оновити дані профілю.'
            );
        } finally {
            setSavingProfile(false);
        }
    };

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

    const telegramHandle = user?.telegramUsername || user?.username;

    return (
        <div className="mx-auto max-w-3xl flex flex-col gap-6">
            <div>
                <h1 className="text-2xl font-bold tracking-tight sm:text-3xl">
                    Налаштування акаунта
                </h1>
                <p className="mt-1 text-sm text-text-muted">
                    Редагування контактних даних профілю та керування обліковим записом.
                </p>
            </div>

            {/* Editable Profile Form */}
            <Card>
                <CardHeader>
                    <CardTitle>Профіль користувача</CardTitle>
                    <CardDescription>
                        Змініть ім’я, прізвище та контактний номер телефону.
                    </CardDescription>
                </CardHeader>
                <CardContent className="flex flex-col gap-5">
                    <form onSubmit={handleSaveProfile} className="flex flex-col gap-4">
                        {profileError && (
                            <ToastBanner variant="error" title="Помилка" description={profileError} />
                        )}

                        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                            <Input
                                label="Ім’я"
                                placeholder="Наприклад: Іван"
                                maxLength={100}
                                value={firstName}
                                disabled={savingProfile}
                                onChange={(e) => setFirstName(e.target.value)}
                            />
                            <Input
                                label="Прізвище"
                                placeholder="Наприклад: Петренко"
                                maxLength={100}
                                value={lastName}
                                disabled={savingProfile}
                                onChange={(e) => setLastName(e.target.value)}
                            />
                        </div>

                        <Input
                            label="Номер телефону"
                            placeholder="+380671234567"
                            maxLength={32}
                            value={phoneNumber}
                            disabled={savingProfile}
                            onChange={(e) => setPhoneNumber(e.target.value)}
                        />

                        <div className="flex justify-end">
                            <Button type="submit" loading={savingProfile}>
                                Зберегти зміни
                            </Button>
                        </div>
                    </form>

                    <div className="grid grid-cols-1 gap-4 border-t border-border pt-4 sm:grid-cols-3 text-sm">
                        <div>
                            <p className="text-xs text-text-muted">Telegram Username</p>
                            <p className="font-medium mt-0.5">
                                {telegramHandle ? `@${telegramHandle}` : '—'}
                            </p>
                        </div>
                        <div>
                            <p className="text-xs text-text-muted">ID акаунта</p>
                            <p className="font-mono text-xs mt-0.5 break-all">{user?.id ?? '—'}</p>
                        </div>
                        <div>
                            <p className="text-xs text-text-muted">Роль</p>
                            <Badge className="mt-1" variant="neutral">
                                {user?.role ?? 'User'}
                            </Badge>
                        </div>
                    </div>
                </CardContent>
            </Card>

            {/* Deletion Status (US4E5) */}
            {deletionRecord && (
                <Card className="border-warning/50 bg-warning/5">
                    <CardHeader>
                        <div className="flex items-center justify-between">
                            <CardTitle className="text-base">
                                Статус видалення акаунта:{' '}
                                <span className="font-mono">{deletionRecord.status}</span>
                            </CardTitle>
                            <Badge variant="warning">{deletionRecord.status}</Badge>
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
                description={`Введіть фразу ${CONFIRMATION_PHRASE}, щоб підтвердити видалення профілю та всіх резюме.`}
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
