'use client';

import React, { useCallback, useEffect, useRef, useState } from 'react';
import Link from 'next/link';
import { useRouter, useSearchParams } from 'next/navigation';
import {
    Badge,
    Button,
    Card,
    CardContent,
    CardDescription,
    CardHeader,
    CardTitle,
    Input,
    ToastBanner,
    useToast,
} from '@/components/UI';
import { authApi } from '@/lib/api/authApi';
import { ApiError } from '@/lib/api/types';
import { useAuthStore } from './authStore';

type AdminLoginMode = 'telegram' | 'password';

export function AdminLoginForm() {
    const router = useRouter();
    const searchParams = useSearchParams();
    const { pushToast } = useToast();
    const setSession = useAuthStore((s) => s.setSession);

    const [mode, setMode] = useState<AdminLoginMode>('telegram');
    const [magicTokenInput, setMagicTokenInput] = useState('');
    const [email, setEmail] = useState('');
    const [password, setPassword] = useState('');
    const [submitting, setSubmitting] = useState(false);
    const [errorMessage, setErrorMessage] = useState<string | null>(null);
    const [retryAfterSeconds, setRetryAfterSeconds] = useState<number>(0);

    const redeemedQueryTokenRef = useRef<string | null>(null);

    useEffect(() => {
        if (retryAfterSeconds <= 0) return;
        const id = window.setInterval(() => {
            setRetryAfterSeconds((prev) => (prev > 1 ? prev - 1 : 0));
        }, 1000);
        return () => window.clearInterval(id);
    }, [retryAfterSeconds]);

    const redeemMagicToken = useCallback(
        async (rawToken: string) => {
            const token = rawToken.trim();
            if (!token) return;

            setSubmitting(true);
            setErrorMessage(null);

            try {
                const response = await authApi.adminMagicLogin({ token });
                setSession({
                    accessToken: response.accessToken,
                    refreshToken: response.refreshToken,
                    user: response.user,
                    role: 'Admin',
                });

                pushToast({
                    variant: 'success',
                    title: 'Вхід адміністратора виконано',
                });

                router.replace('/admin/templates');
            } catch (err) {
                if (err instanceof ApiError) {
                    if (err.status === 429) {
                        setRetryAfterSeconds(err.retryAfterSeconds ?? 60);
                    }
                    setErrorMessage(err.message);
                } else {
                    setErrorMessage('Не вдалося виконати вхід за тимчасовим посиланням.');
                }
            } finally {
                setSubmitting(false);
            }
        },
        [pushToast, router, setSession]
    );

    useEffect(() => {
        const queryToken = searchParams.get('magicToken');
        if (!queryToken || redeemedQueryTokenRef.current === queryToken) {
            return;
        }
        redeemedQueryTokenRef.current = queryToken;
        void redeemMagicToken(queryToken);
    }, [searchParams, redeemMagicToken]);

    const handleMagicSubmit = async (e: React.FormEvent) => {
        e.preventDefault();
        if (submitting || retryAfterSeconds > 0) return;
        await redeemMagicToken(magicTokenInput);
    };

    const handlePasswordSubmit = async (e: React.FormEvent) => {
        e.preventDefault();
        if (submitting || retryAfterSeconds > 0) return;

        setSubmitting(true);
        setErrorMessage(null);

        try {
            const response = await authApi.adminLogin({
                email: email.trim(),
                password,
            });

            setPassword('');
            setSession({
                accessToken: response.accessToken,
                refreshToken: response.refreshToken,
                user: response.user,
                role: 'Admin',
            });

            pushToast({
                variant: 'success',
                title: 'Вхід адміністратора виконано',
            });

            router.replace('/admin/templates');
        } catch (err) {
            setPassword('');
            if (err instanceof ApiError) {
                if (err.status === 429) {
                    setRetryAfterSeconds(err.retryAfterSeconds ?? 60);
                }
                setErrorMessage(err.message);
            } else {
                setErrorMessage('Не вдалося виконати вхід. Перевірте з’єднання з сервером.');
            }
        } finally {
            setSubmitting(false);
        }
    };

    return (
        <Card className="w-full max-w-md mx-auto">
            <CardHeader>
                <div className="flex items-center justify-between gap-2">
                    <CardTitle className="text-xl">Панель адміністратора</CardTitle>
                    <Badge variant="neutral">Admin Access</Badge>
                </div>
                <CardDescription>
                    Окремий вхід для керування шаблонами, тарифами, інтеграціями та системними логами.
                </CardDescription>
            </CardHeader>

            <CardContent className="flex flex-col gap-4">
                <div className="grid grid-cols-2 gap-2 rounded-lg bg-surface-muted p-1">
                    <button
                        type="button"
                        onClick={() => {
                            setMode('telegram');
                            setErrorMessage(null);
                        }}
                        className={`rounded-md px-3 py-1.5 text-xs font-medium transition-colors ${
                            mode === 'telegram'
                                ? 'bg-surface text-text shadow-sm'
                                : 'text-text-muted hover:text-text'
                        }`}
                    >
                        Telegram /admin
                    </button>
                    <button
                        type="button"
                        onClick={() => {
                            setMode('password');
                            setErrorMessage(null);
                        }}
                        className={`rounded-md px-3 py-1.5 text-xs font-medium transition-colors ${
                            mode === 'password'
                                ? 'bg-surface text-text shadow-sm'
                                : 'text-text-muted hover:text-text'
                        }`}
                    >
                        Email та пароль
                    </button>
                </div>

                {retryAfterSeconds > 0 && (
                    <ToastBanner
                        variant="warning"
                        title="Тимчасове обмеження входу"
                        description={`Спробуйте знову через ${retryAfterSeconds} с.`}
                    />
                )}

                {errorMessage && (
                    <ToastBanner variant="error" title="Помилка входу" description={errorMessage} />
                )}

                {mode === 'telegram' ? (
                    <form onSubmit={handleMagicSubmit} className="flex flex-col gap-4">
                        <div className="rounded-lg border border-border bg-surface-muted/60 p-3.5 text-xs text-text-muted space-y-1.5">
                            <p className="font-medium text-text">Як увійти через Telegram-бота:</p>
                            <p>
                                1. Відкрийте Telegram-бота та надішліть команду{' '}
                                <code className="rounded bg-surface px-1.5 py-0.5 font-mono text-text">
                                    /admin &lt;сід&gt;
                                </code>
                                .
                            </p>
                            <p>
                                2. Перейдіть за отриманим тимчасовим посиланням або вставте одноразовий
                                токен нижче.
                            </p>
                        </div>

                        <Input
                            label="Одноразовий токен з Telegram"
                            placeholder="Вставте токен або перейдіть за посиланням із бота"
                            value={magicTokenInput}
                            disabled={submitting || retryAfterSeconds > 0}
                            onChange={(e) => setMagicTokenInput(e.target.value)}
                        />

                        <Button
                            type="submit"
                            fullWidth
                            size="lg"
                            loading={submitting}
                            disabled={!magicTokenInput.trim() || retryAfterSeconds > 0}
                        >
                            Увійти за токеном
                        </Button>
                    </form>
                ) : (
                    <form onSubmit={handlePasswordSubmit} className="flex flex-col gap-4">
                        <Input
                            label="Email адміністратора"
                            type="email"
                            autoComplete="username"
                            required
                            placeholder="admin@resumemaker.local"
                            value={email}
                            disabled={submitting || retryAfterSeconds > 0}
                            onChange={(e) => setEmail(e.target.value)}
                        />

                        <Input
                            label="Пароль"
                            type="password"
                            autoComplete="current-password"
                            required
                            placeholder="••••••••"
                            value={password}
                            disabled={submitting || retryAfterSeconds > 0}
                            onChange={(e) => setPassword(e.target.value)}
                        />

                        <Button
                            type="submit"
                            fullWidth
                            size="lg"
                            loading={submitting}
                            disabled={!email.trim() || !password || retryAfterSeconds > 0}
                        >
                            Увійти в адмін-панель
                        </Button>
                    </form>
                )}

                <div className="border-t border-border pt-3 text-center text-xs text-text-muted">
                    Звичайний користувач?{' '}
                    <Link href="/auth/login" className="font-medium text-primary hover:underline">
                        Увійти через Telegram OTP
                    </Link>
                </div>
            </CardContent>
        </Card>
    );
}
