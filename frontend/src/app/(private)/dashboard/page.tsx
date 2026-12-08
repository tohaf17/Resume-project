'use client';

import React, { useCallback, useEffect, useState } from 'react';
import Link from 'next/link';
import {
    Badge,
    Button,
    Card,
    CardContent,
    CardDescription,
    CardFooter,
    CardHeader,
    CardTitle,
    EmptyState,
    Skeleton,
    ToastBanner,
} from '@/components/UI';
import { CreateResumeModal } from '@/features/dashboard/CreateResumeModal';
import { dashboardApi } from '@/lib/api/dashboardApi';
import type {
    ResumeListItemResponse,
    SubscriptionResponse,
} from '@/lib/api/types';

export default function DashboardOverviewPage() {
    const [resumes, setResumes] = useState<ResumeListItemResponse[]>([]);
    const [subscription, setSubscription] = useState<SubscriptionResponse | null>(null);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);
    const [createModalOpen, setCreateModalOpen] = useState(false);

    const loadData = useCallback(async () => {
        setLoading(true);
        setError(null);

        try {
            const [resumesData, subData] = await Promise.all([
                dashboardApi.getResumes(),
                dashboardApi.getSubscription().catch(() => null),
            ]);
            setResumes(resumesData);
            setSubscription(subData);
        } catch (err) {
            setError(
                err instanceof Error ? err.message : 'Не вдалося завантажити дані кабінету.'
            );
        } finally {
            setLoading(false);
        }
    }, []);

    useEffect(() => {
        void loadData();
    }, [loadData]);

    const recentResumes = resumes.slice(0, 3);

    return (
        <div className="flex flex-col gap-8">
            <div className="flex flex-wrap items-center justify-between gap-4">
                <div>
                    <h1 className="text-2xl font-bold tracking-tight sm:text-3xl">
                        Робочий простір
                    </h1>
                    <p className="mt-1 text-sm text-text-muted">
                        Керуйте своїми резюме, публічними посиланнями та тарифним планом.
                    </p>
                </div>

                <Button onClick={() => setCreateModalOpen(true)}>+ Створити резюме</Button>
            </div>

            {error && (
                <div className="flex items-center justify-between gap-4">
                    <ToastBanner variant="error" title="Помилка завантаження" description={error} />
                    <Button variant="outline" size="sm" onClick={() => void loadData()}>
                        Повторити
                    </Button>
                </div>
            )}

            {/* Summary Cards */}
            <div className="grid grid-cols-1 gap-6 md:grid-cols-3">
                <Card>
                    <CardHeader>
                        <CardDescription>Усього резюме</CardDescription>
                        <CardTitle className="text-3xl">
                            {loading ? <Skeleton className="h-8 w-16" /> : resumes.length}
                        </CardTitle>
                    </CardHeader>
                    <CardFooter>
                        <Link href="/dashboard/resumes" className="text-xs font-medium text-primary-hover hover:underline">
                            Переглянути всі резюме →
                        </Link>
                    </CardFooter>
                </Card>

                <Card>
                    <CardHeader>
                        <CardDescription>Поточний тариф</CardDescription>
                        <div className="flex items-center gap-2">
                            <CardTitle className="text-2xl">
                                {loading ? (
                                    <Skeleton className="h-8 w-28" />
                                ) : (
                                    subscription?.tariffPlan || 'Free'
                                )}
                            </CardTitle>
                            {!loading && subscription?.status && (
                                <Badge
                                    variant={
                                        subscription.status.toLowerCase() === 'active'
                                            ? 'success'
                                            : 'neutral'
                                    }
                                >
                                    {subscription.status}
                                </Badge>
                            )}
                        </div>
                    </CardHeader>
                    <CardFooter>
                        <Link href="/dashboard/billing" className="text-xs font-medium text-primary-hover hover:underline">
                            Керувати підпискою →
                        </Link>
                    </CardFooter>
                </Card>

                <Card>
                    <CardHeader>
                        <CardDescription>Опубліковані CV</CardDescription>
                        <CardTitle className="text-3xl">
                            {loading ? (
                                <Skeleton className="h-8 w-16" />
                            ) : (
                                resumes.filter((r) => r.status.toLowerCase() === 'published').length
                            )}
                        </CardTitle>
                    </CardHeader>
                    <CardFooter>
                        <Link href="/templates" className="text-xs font-medium text-primary-hover hover:underline">
                            Каталог шаблонів →
                        </Link>
                    </CardFooter>
                </Card>
            </div>

            {/* Recent Resumes */}
            <section aria-label="Останні резюме" className="flex flex-col gap-4">
                <div className="flex items-center justify-between">
                    <h2 className="text-lg font-semibold">Нещодавні резюме</h2>
                    {resumes.length > 3 && (
                        <Link href="/dashboard/resumes">
                            <Button variant="ghost" size="sm">
                                Усі ({resumes.length}) →
                            </Button>
                        </Link>
                    )}
                </div>

                {loading ? (
                    <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
                        {[1, 2, 3].map((i) => (
                            <Card key={i}>
                                <Skeleton variant="text" lines={3} />
                            </Card>
                        ))}
                    </div>
                ) : recentResumes.length === 0 ? (
                    <EmptyState
                        title="У вас ще немає збережених резюме"
                        description="Створіть перше резюме з шаблону та відредагуйте його в конструкторі."
                        action={
                            <Button onClick={() => setCreateModalOpen(true)}>
                                Створити перше резюме
                            </Button>
                        }
                    />
                ) : (
                    <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
                        {recentResumes.map((item) => {
                            const isPublished = item.status.toLowerCase() === 'published';
                            return (
                                <Card key={item.id} interactive className="flex flex-col justify-between">
                                    <CardHeader>
                                        <div className="flex items-start justify-between gap-2">
                                            <CardTitle className="line-clamp-1">{item.title}</CardTitle>
                                            <Badge variant={isPublished ? 'success' : 'neutral'} dot>
                                                {isPublished ? 'Опубліковано' : 'Чернетка'}
                                            </Badge>
                                        </div>
                                        <CardDescription>
                                            Оновлено: {new Date(item.updatedAt).toLocaleString('uk-UA')}
                                        </CardDescription>
                                    </CardHeader>

                                    <CardContent />

                                    <CardFooter>
                                        <Link href={`/editor/${item.id}`} className="w-full">
                                            <Button fullWidth size="sm">
                                                Відкрити редактор
                                            </Button>
                                        </Link>
                                    </CardFooter>
                                </Card>
                            );
                        })}
                    </div>
                )}
            </section>

            <CreateResumeModal
                open={createModalOpen}
                onClose={() => setCreateModalOpen(false)}
            />
        </div>
    );
}