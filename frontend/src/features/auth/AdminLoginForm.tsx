'use client';

import React, { useEffect, useState } from 'react';
import { useRouter } from 'next/navigation';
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

export function AdminLoginForm() {
    const router = useRouter();
    const { pushToast } = useToast();
    const setSession = useAuthStore((s) => s.setSession);

    const [email, setEmail] = useState('');
    const [password, setPassword] = useState('');
    const [submitting, setSubmitting] = useState(false);
    const [errorMessage, setErrorMessage] = useState<string | null>(null);
    const [retryAfterSeconds, setRetryAfterSeconds] = useState<number>(0);

    useEffect(() => {
        if (retryAfterSeconds <= 0) return;
        const id = window.setInterval(() => {
            setRetryAfterSeconds((prev) => (prev > 1 ? prev - 1 : 0));
        }, 1000);
        return () => window.clearInterval(id);
    }, [retryAfterSeconds]);

    const handleSubmit = async (e: React.FormEvent) => {
        e.preventDefault();
        if (submitting || retryAfterSeconds > 0) return;

        setSubmitting(true);
        setErrorMessage(null);

        try {
            // Не логуємо пароль чи токени у консоль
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
                    Окремий вхід для керування шаблонами, тарифами та системними логами.
                </CardDescription>
            </CardHeader>

            <CardContent>
                <form onSubmit={handleSubmit} className="flex flex-col gap-4">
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
            </CardContent>
        </Card>
    );
}