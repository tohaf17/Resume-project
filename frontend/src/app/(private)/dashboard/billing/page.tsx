'use client';

import React, { Suspense, useCallback, useEffect, useState } from 'react';
import { useSearchParams } from 'next/navigation';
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
    Pagination,
    Skeleton,
    Table,
    ToastBanner,
    useToast,
} from '@/components/UI';
import { dashboardApi } from '@/lib/api/dashboardApi';
import {
    ApiError,
    type PaymentHistoryItemResponse,
    type PaymentStatusResponse,
    type SubscriptionResponse,
    type TariffPlanResponse,
} from '@/lib/api/types';

const PENDING_PAYMENT_KEY = 'rm_pending_payment_id';

function BillingContent() {
    const searchParams = useSearchParams();
    const { pushToast } = useToast();

    const [subscription, setSubscription] = useState<SubscriptionResponse | null>(null);
    const [plans, setPlans] = useState<TariffPlanResponse[]>([]);
    const [payments, setPayments] = useState<PaymentHistoryItemResponse[]>([]);
    const [paymentsPage, setPaymentsPage] = useState(1);
    const [paymentsTotal, setPaymentsTotal] = useState(0);
    const pageSize = 10;

    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);
    const [checkoutPlanId, setCheckoutPlanId] = useState<string | null>(null);

    // Payment status verification state (AC2 US3E11)
    const [verifyingPaymentId, setVerifyingPaymentId] = useState<string | null>(null);
    const [paymentStatusResult, setPaymentStatusResult] =
        useState<PaymentStatusResponse | null>(null);
    const [checkingPayment, setCheckingPayment] = useState(false);

    const loadBillingData = useCallback(async (pageToLoad = 1) => {
        setLoading(true);
        setError(null);

        try {
            const [subRes, plansRes, historyRes] = await Promise.all([
                dashboardApi.getSubscription(),
                dashboardApi.getTariffPlans(),
                dashboardApi.getPaymentsHistory(pageToLoad, pageSize),
            ]);

            setSubscription(subRes);
            setPlans(plansRes.filter((p) => p.isActive && p.price > 0));
            setPayments(historyRes.items);
            setPaymentsTotal(historyRes.totalCount);
            setPaymentsPage(historyRes.page);
        } catch (err) {
            setError(
                err instanceof ApiError
                    ? err.message
                    : 'Не вдалося завантажити дані підписки та платежів.'
            );
        } finally {
            setLoading(false);
        }
    }, []);

    const verifyPaymentStatus = useCallback(
        async (paymentId: string) => {
            setCheckingPayment(true);
            try {
                const statusRes = await dashboardApi.getPaymentStatus(paymentId);
                setPaymentStatusResult(statusRes);

                const normalized = statusRes.status.toLowerCase();
                if (normalized === 'paid' || normalized === 'succeeded' || normalized === 'completed') {
                    sessionStorage.removeItem(PENDING_PAYMENT_KEY);
                    await loadBillingData(1);
                    pushToast({
                        variant: 'success',
                        title: 'Оплату підтверджено! Підписку активовано.',
                    });
                } else if (normalized === 'failed' || normalized === 'canceled') {
                    sessionStorage.removeItem(PENDING_PAYMENT_KEY);
                }
            } catch {
                // Не ламаємо dashboard при помилці перевірки (AC2 US3E11)
            } finally {
                setCheckingPayment(false);
            }
        },
        [loadBillingData, pushToast]
    );

    useEffect(() => {
        void loadBillingData(1);
    }, [loadBillingData]);

    // Перевіряємо paymentId із query (?paymentId=...) або sessionStorage після повернення зі Stripe
    useEffect(() => {
        const fromQuery = searchParams.get('paymentId');
        const fromStorage =
            typeof window !== 'undefined'
                ? sessionStorage.getItem(PENDING_PAYMENT_KEY)
                : null;

        const targetPaymentId = fromQuery || fromStorage;
        if (targetPaymentId) {
            setVerifyingPaymentId(targetPaymentId);
            void verifyPaymentStatus(targetPaymentId);
        }
    }, [searchParams, verifyPaymentStatus]);

    const handleCheckout = async (plan: TariffPlanResponse) => {
        if (checkoutPlanId) return;
        setCheckoutPlanId(plan.id);

        try {
            const idempotencyKey =
                typeof crypto !== 'undefined' && crypto.randomUUID
                    ? crypto.randomUUID()
                    : `${Date.now()}-${Math.random().toString(36).slice(2)}`;

            const returnBase = `${window.location.origin}/dashboard/billing`;
            const res = await dashboardApi.createCheckout(
                {
                    tariffPlanId: plan.id,
                    successUrl: returnBase,
                    cancelUrl: returnBase,
                },
                idempotencyKey
            );

            sessionStorage.setItem(PENDING_PAYMENT_KEY, res.paymentId);
            setVerifyingPaymentId(res.paymentId);

            if (res.paymentUrl) {
                window.location.href = res.paymentUrl;
                return;
            }

            // Якщо платіж оброблений без зовнішнього редіректу — перевіряємо GET /status
            await verifyPaymentStatus(res.paymentId);
        } catch (err) {
            pushToast({
                variant: 'error',
                title: 'Помилка ініціалізації оплати',
                description:
                    err instanceof ApiError
                        ? err.message
                        : 'Платіжний провайдер тимчасово недоступний.',
            });
        } finally {
            setCheckoutPlanId(null);
        }
    };

    const totalPages = Math.max(1, Math.ceil(paymentsTotal / pageSize));

    return (
        <div className="flex flex-col gap-8">
            <div>
                <h1 className="text-2xl font-bold tracking-tight sm:text-3xl">
                    Підписка та платежі
                </h1>
                <p className="mt-1 text-sm text-text-muted">
                    Перевіряйте статус активного плану, підключайте Pro-доступ та переглядайте квитанції.
                </p>
            </div>

            {/* Explicit Payment Verification Banner (AC2 US3E11) */}
            {verifyingPaymentId && (
                <Card className="border-primary/50 bg-primary/5">
                    <div className="flex flex-wrap items-center justify-between gap-4">
                        <div>
                            <p className="text-sm font-semibold text-text">
                                Статус платежу #{verifyingPaymentId.slice(0, 8)}…:{' '}
                                <span className="font-mono">
                                    {paymentStatusResult?.status ?? 'Перевірка...'}
                                </span>
                            </p>
                            <p className="mt-1 text-xs text-text-muted">
                                Оплата вважається завершеною лише після підтвердження статусу від платіжного шлюзу.
                            </p>
                        </div>
                        <Button
                            size="sm"
                            variant="outline"
                            loading={checkingPayment}
                            onClick={() => void verifyPaymentStatus(verifyingPaymentId)}
                        >
                            Оновити статус оплати
                        </Button>
                    </div>
                </Card>
            )}

            {error && (
                <div className="flex items-center justify-between gap-4">
                    <ToastBanner variant="error" title="Помилка завантаження" description={error} />
                    <Button variant="outline" size="sm" onClick={() => void loadBillingData(1)}>
                        Повторити
                    </Button>
                </div>
            )}

            {/* Current Subscription */}
            <Card>
                <CardHeader>
                    <div className="flex flex-wrap items-center justify-between gap-2">
                        <div>
                            <CardDescription>Активна підписка</CardDescription>
                            <CardTitle className="text-2xl mt-1">
                                {loading ? (
                                    <Skeleton className="h-7 w-32" />
                                ) : (
                                    subscription?.tariffPlan || 'Free Plan'
                                )}
                            </CardTitle>
                        </div>

                        {!loading && subscription && (
                            <Badge
                                variant={
                                    subscription.status.toLowerCase() === 'active'
                                        ? 'success'
                                        : 'neutral'
                                }
                                dot
                            >
                                {subscription.status}
                            </Badge>
                        )}
                    </div>
                </CardHeader>

                <CardContent>
                    {loading ? (
                        <Skeleton variant="text" lines={3} />
                    ) : (
                        <div className="flex flex-col gap-3">
                            {subscription?.expiresAt && (
                                <p className="text-xs text-text-muted">
                                    Діє до:{' '}
                                    <strong className="text-text">
                                        {new Date(subscription.expiresAt).toLocaleDateString('uk-UA')}
                                    </strong>
                                </p>
                            )}

                            {subscription?.features && subscription.features.length > 0 ? (
                                <ul className="grid grid-cols-1 gap-2 sm:grid-cols-2">
                                    {subscription.features.map((feat, idx) => (
                                        <li key={idx} className="flex items-center gap-2 text-sm">
                                            <span className="text-success font-bold">✓</span>
                                            <span>{feat}</span>
                                        </li>
                                    ))}
                                </ul>
                            ) : (
                                <p className="text-xs text-text-muted">
                                    Базові можливості створення та PDF-експорту резюме.
                                </p>
                            )}
                        </div>
                    )}
                </CardContent>
            </Card>

            {/* Upgrade Plans */}
            {plans.length > 0 && (
                <section aria-label="Доступні тарифи" className="flex flex-col gap-4">
                    <h2 className="text-lg font-semibold">Оновити тарифний план</h2>
                    <div className="grid grid-cols-1 gap-5 md:grid-cols-2 lg:grid-cols-3">
                        {plans.map((plan) => (
                            <Card key={plan.id} className="flex flex-col justify-between">
                                <div>
                                    <CardHeader>
                                        <CardTitle>{plan.name}</CardTitle>
                                        <CardDescription>Тривалість: {plan.durationDays} днів</CardDescription>
                                    </CardHeader>
                                    <p className="text-2xl font-bold">
                                        {plan.price} <span className="text-sm font-normal text-text-muted">{plan.currency}</span>
                                    </p>
                                    <ul className="mt-4 flex flex-col gap-1.5 text-xs text-text-muted">
                                        {plan.features.map((f) => (
                                            <li key={f.id}>✓ {f.name}</li>
                                        ))}
                                    </ul>
                                </div>

                                <CardFooter>
                                    <Button
                                        fullWidth
                                        loading={checkoutPlanId === plan.id}
                                        disabled={Boolean(checkoutPlanId)}
                                        onClick={() => void handleCheckout(plan)}
                                    >
                                        Оформити підписку
                                    </Button>
                                </CardFooter>
                            </Card>
                        ))}
                    </div>
                </section>
            )}

            {/* Payment History Table */}
            <section aria-label="Історія платежів" className="flex flex-col gap-4">
                <h2 className="text-lg font-semibold">Історія платежів</h2>

                <Table<PaymentHistoryItemResponse>
                    loading={loading}
                    data={payments}
                    keyExtractor={(row) => row.id}
                    ariaLabel="Історія платежів користувача"
                    emptyState={
                        <EmptyState
                            compact
                            title="Платежів ще не було"
                            description="Тут відображатимуться ваші оплати за тарифні плани."
                        />
                    }
                    columns={[
                        { key: 'tariffPlan', header: 'Тариф' },
                        {
                            key: 'amount',
                            header: 'Сума',
                            render: (r) => `${r.amount} ${r.currency}`,
                        },
                        {
                            key: 'status',
                            header: 'Статус',
                            render: (r) => {
                                const st = r.status.toLowerCase();
                                const variant =
                                    st === 'paid' || st === 'succeeded'
                                        ? 'success'
                                        : st === 'failed'
                                            ? 'error'
                                            : 'warning';
                                return <Badge variant={variant}>{r.status}</Badge>;
                            },
                        },
                        {
                            key: 'createdAt',
                            header: 'Дата створення',
                            align: 'right',
                            render: (r) => new Date(r.createdAt).toLocaleString('uk-UA'),
                        },
                    ]}
                />

                <div className="flex justify-center">
                    <Pagination
                        page={paymentsPage}
                        totalPages={totalPages}
                        onPageChange={(nextPage) => void loadBillingData(nextPage)}
                    />
                </div>
            </section>
        </div>
    );
}

export default function DashboardBillingPage() {
    return (
        <Suspense fallback={<Skeleton variant="text" lines={5} />}>
            <BillingContent />
        </Suspense>
    );
}