'use client';

import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useRouter, useSearchParams } from 'next/navigation';
import {
    Badge,
    Button,
    Card,
    CardContent,
    CardDescription,
    CardHeader,
    CardTitle,
    ToastBanner,
    useToast,
} from '@/components/UI';
import { authApi } from '@/lib/api/authApi';
import { ApiError } from '@/lib/api/types';
import { useAuthStore } from './authStore';
import { claimGuestDraftIfExists } from './guestClaim';
import { OtpInput } from './OtpInput';
import { resolveSafeReturnPath } from './redirectAllowlist';

type FlowState = 'Idle' | 'Pending' | 'CodeIssued' | 'Verified' | 'Expired' | 'Error';

const MAX_ATTEMPTS = 5;

function formatTimer(totalSeconds: number): string {
    const mins = Math.floor(totalSeconds / 60);
    const secs = totalSeconds % 60;
    return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`;
}

export function TelegramLoginForm() {
    const router = useRouter();
    const searchParams = useSearchParams();
    const { pushToast } = useToast();
    const setSession = useAuthStore((s) => s.setSession);

    const [flowState, setFlowState] = useState<FlowState>('Idle');
    const [requestId, setRequestId] = useState<string | null>(null);
    const [deepLink, setDeepLink] = useState<string | null>(null);
    const [secondsLeft, setSecondsLeft] = useState<number>(0);
    const [code, setCode] = useState<string>('');
    const [attemptsLeft, setAttemptsLeft] = useState<number>(MAX_ATTEMPTS);

    const [isInitializing, setIsInitializing] = useState(false);
    const [isVerifying, setIsVerifying] = useState(false);
    const [errorMessage, setErrorMessage] = useState<string | null>(null);
    const [retryAfterSeconds, setRetryAfterSeconds] = useState<number>(0);

    const pollAttemptRef = useRef(0);

    // Cooldown timer for 429 Too Many Requests
    useEffect(() => {
        if (retryAfterSeconds <= 0) return;
        const id = window.setInterval(() => {
            setRetryAfterSeconds((prev) => (prev > 1 ? prev - 1 : 0));
        }, 1000);
        return () => window.clearInterval(id);
    }, [retryAfterSeconds]);

    // Expiration countdown timer from expiresInSeconds
    useEffect(() => {
        if ((flowState !== 'Pending' && flowState !== 'CodeIssued') || secondsLeft <= 0) {
            return;
        }

        const id = window.setInterval(() => {
            setSecondsLeft((prev) => {
                if (prev <= 1) {
                    setFlowState('Expired');
                    return 0;
                }
                return prev - 1;
            });
        }, 1000);

        return () => window.clearInterval(id);
    }, [flowState, secondsLeft]);

    // Status polling with exponential backoff and unmount cleanup
    useEffect(() => {
        if (!requestId || (flowState !== 'Pending' && flowState !== 'CodeIssued')) {
            return;
        }

        let cancelled = false;
        let timeoutId: number | undefined;

        const schedulePoll = () => {
            const delay = Math.min(2000 + pollAttemptRef.current * 500, 5000);
            timeoutId = window.setTimeout(async () => {
                if (cancelled) return;
                try {
                    const res = await authApi.getTelegramAuthStatus(requestId);
                    if (cancelled) return;

                    pollAttemptRef.current += 1;
                    const normalized = res.status.toLowerCase();

                    if (normalized === 'codeissued' || normalized === 'code_issued') {
                        setFlowState('CodeIssued');
                    } else if (normalized === 'expired') {
                        setFlowState('Expired');
                        return;
                    } else if (normalized === 'verified') {
                        setFlowState('Verified');
                        return;
                    }
                } catch (err) {
                    if (cancelled) return;
                    if (err instanceof ApiError && err.status === 404) {
                        setFlowState('Expired');
                        return;
                    }
                    pollAttemptRef.current += 2;
                }

                if (!cancelled) {
                    schedulePoll();
                }
            }, delay);
        };

        schedulePoll();

        return () => {
            cancelled = true;
            if (timeoutId) window.clearTimeout(timeoutId);
        };
    }, [requestId, flowState]);

    const handleInitRequest = useCallback(async () => {
        if (isInitializing || retryAfterSeconds > 0) return;

        setIsInitializing(true);
        setErrorMessage(null);
        setCode('');
        setAttemptsLeft(MAX_ATTEMPTS);
        pollAttemptRef.current = 0;

        try {
            const data = await authApi.initTelegramAuth();
            setRequestId(data.requestId);
            setDeepLink(data.telegramDeepLink);
            setSecondsLeft(data.expiresInSeconds);
            setFlowState('Pending');
        } catch (err) {
            if (err instanceof ApiError) {
                if (err.status === 429) {
                    setRetryAfterSeconds(err.retryAfterSeconds ?? 60);
                }
                setErrorMessage(err.message);
            } else {
                setErrorMessage('Не вдалося створити запит авторизації. Спробуйте ще раз.');
            }
            setFlowState('Error');
        } finally {
            setIsInitializing(false);
        }
    }, [isInitializing, retryAfterSeconds]);

    const handleVerify = useCallback(
        async (e: React.FormEvent) => {
            e.preventDefault();
            if (!requestId || code.length !== 6 || isVerifying || retryAfterSeconds > 0) {
                return;
            }

            setIsVerifying(true);
            setErrorMessage(null);

            try {
                // Ніколи не логуємо OTP код у консоль
                const authResponse = await authApi.verifyTelegramAuth({
                    requestId,
                    code,
                });

                setFlowState('Verified');
                setSession({
                    accessToken: authResponse.accessToken,
                    refreshToken: authResponse.refreshToken,
                    user: authResponse.user,
                    role: 'User',
                });

                const claimResult = await claimGuestDraftIfExists();
                if (claimResult.failed) {
                    pushToast({
                        variant: 'warning',
                        title: 'Вхід виконано, але чернетку не перенесено',
                        description: 'Локальна чернетка збережена — ви зможете повторити перенос пізніше.',
                    });
                } else {
                    pushToast({
                        variant: 'success',
                        title: authResponse.isNewUser
                            ? 'Акаунт створено! Ласкаво просимо'
                            : 'Ви успішно увійшли в кабінет',
                    });
                }

                const returnUrl = searchParams.get('returnUrl');
                const target = claimResult.claimedResumeId
                    ? `/editor/${claimResult.claimedResumeId}`
                    : resolveSafeReturnPath(returnUrl, '/dashboard');

                router.replace(target);
            } catch (err) {
                setCode('');
                if (err instanceof ApiError) {
                    if (err.status === 429) {
                        setRetryAfterSeconds(err.retryAfterSeconds ?? 60);
                        setErrorMessage(err.message);
                    } else {
                        const remaining = Math.max(0, attemptsLeft - 1);
                        setAttemptsLeft(remaining);
                        setErrorMessage(
                            remaining > 0
                                ? `${err.message} Залишилось спроб: ${remaining}.`
                                : 'Вичерпано кількість спроб. Створіть нову заявку входу.'
                        );
                        if (remaining === 0) {
                            setFlowState('Expired');
                        }
                    }
                } else {
                    setErrorMessage('Помилка перевірки коду. Спробуйте ще раз.');
                }
            } finally {
                setIsVerifying(false);
            }
        },
        [
            requestId,
            code,
            isVerifying,
            retryAfterSeconds,
            setSession,
            pushToast,
            searchParams,
            router,
            attemptsLeft,
        ]
    );

    const isSessionActive = flowState === 'Pending' || flowState === 'CodeIssued';

    return (
        <Card className="w-full max-w-md mx-auto">
            <CardHeader>
                <div className="flex items-center justify-between gap-2">
                    <CardTitle className="text-xl">Вхід через Telegram</CardTitle>
                    {isSessionActive && (
                        <Badge variant={flowState === 'CodeIssued' ? 'success' : 'primary'} dot>
                            {flowState === 'CodeIssued' ? 'Код надіслано' : 'Очікування бота'}
                        </Badge>
                    )}
                    {flowState === 'Expired' && <Badge variant="warning">Час вийшов</Badge>}
                </div>
                <CardDescription>
                    Без паролів — підтвердіть вхід одноразовим 6-значним кодом у нашому Telegram-боті.
                </CardDescription>
            </CardHeader>

            <CardContent className="flex flex-col gap-5">
                {retryAfterSeconds > 0 && (
                    <ToastBanner
                        variant="warning"
                        title="Забагато запитів"
                        description={`Повторити спробу можна через ${retryAfterSeconds} с.`}
                    />
                )}

                {errorMessage && (
                    <ToastBanner variant="error" title="Помилка авторизації" description={errorMessage} />
                )}

                {(flowState === 'Idle' || flowState === 'Error') && (
                    <div className="flex flex-col gap-4">
                        <p className="text-sm text-text-muted">
                            Натисніть кнопку нижче, щоб сформувати персональне посилання для Telegram-бота.
                        </p>
                        <Button
                            fullWidth
                            size="lg"
                            loading={isInitializing}
                            disabled={retryAfterSeconds > 0}
                            onClick={handleInitRequest}
                        >
                            Отримати код у Telegram
                        </Button>
                    </div>
                )}

                {isSessionActive && deepLink && (
                    <form onSubmit={handleVerify} className="flex flex-col gap-5">
                        <div className="rounded-lg border border-border bg-surface-muted p-4 flex flex-col gap-3">
                            <div className="flex items-center justify-between text-xs text-text-muted">
                                <span>1. Відкрийте бота та натисніть Start</span>
                                <span className="font-mono font-semibold text-text">
                                    {formatTimer(secondsLeft)}
                                </span>
                            </div>

                            <a
                                href={deepLink}
                                target="_blank"
                                rel="noopener noreferrer"
                                className="inline-flex h-10 w-full items-center justify-center rounded-md bg-primary px-4 text-sm font-medium text-primary-foreground hover:bg-primary-hover transition-colors"
                            >
                                Відкрити Telegram-бота ↗
                            </a>
                        </div>

                        <div className="flex flex-col gap-2">
                            <label className="text-sm font-medium text-text text-center">
                                2. Введіть 6-значний код із Telegram
                            </label>
                            <OtpInput
                                value={code}
                                onChange={setCode}
                                disabled={isVerifying || retryAfterSeconds > 0}
                                error={Boolean(errorMessage)}
                            />
                            <p className="text-xs text-center text-text-muted">
                                Можна вставити скопійований код комбінацією Ctrl+V
                            </p>
                        </div>

                        <Button
                            type="submit"
                            fullWidth
                            size="lg"
                            loading={isVerifying}
                            disabled={code.length !== 6 || retryAfterSeconds > 0}
                        >
                            Підтвердити вхід
                        </Button>
                    </form>
                )}

                {flowState === 'Expired' && (
                    <div className="flex flex-col gap-4">
                        <p className="text-sm text-text-muted">
                            Термін дії заявки минув або вичерпано кількість спроб введення коду.
                        </p>
                        <Button
                            fullWidth
                            loading={isInitializing}
                            disabled={retryAfterSeconds > 0}
                            onClick={handleInitRequest}
                        >
                            Створити нову заявку
                        </Button>
                    </div>
                )}

                {flowState === 'Verified' && (
                    <p role="status" aria-live="polite" className="text-sm text-center text-success font-medium">
                        Авторизацію підтверджено. Перенаправляємо у робочий простір...
                    </p>
                )}
            </CardContent>
        </Card>
    );
}