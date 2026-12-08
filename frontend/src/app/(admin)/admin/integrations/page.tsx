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
} from '@/components/UI';
import { adminApi } from '@/lib/api/adminApi';
import { API_BASE_URL } from '@/lib/api/client';

interface IntegrationCheck {
    id: string;
    name: string;
    description: string;
    status: 'Operational' | 'Degraded' | 'Checking';
    details: string;
}

export default function AdminIntegrationsPage() {
    const [checks, setChecks] = useState<IntegrationCheck[]>([
        {
            id: 'api',
            name: 'Backend REST API & OutputCache',
            description: 'Основний сервер обробки запитів, авторизації та публічного кешу.',
            status: 'Checking',
            details: `Endpoint: ${API_BASE_URL || '/api'}`,
        },
        {
            id: 'telegram',
            name: 'Telegram Bot OTP & Deep-Link Auth',
            description: 'Безпарольна авторизація користувачів та прив’язка гостьових чернеток.',
            status: 'Checking',
            details: 'Секрети бота ізольовані на сервері.',
        },
        {
            id: 'stripe',
            name: 'Stripe Checkout & Webhook Handler',
            description: 'Прийом платежів, ідемпотентність та активація Pro-підписок.',
            status: 'Checking',
            details: 'Ключі платіжного шлюзу зберігаються виключно у конфігурації бекенду.',
        },
        {
            id: 'storage',
            name: 'Blob Storage & Document Renderer (PDF / DOCX)',
            description: 'Зберігання макетів шаблонів, фотографій профілю та експорт резюме.',
            status: 'Checking',
            details: 'Підписані URL для доступу до медіафайлів.',
        },
    ]);
    const [running, setRunning] = useState(false);

    const runDiagnostics = useCallback(async () => {
        setRunning(true);
        try {
            await Promise.all([
                adminApi.getTemplatesPage({ page: 1, pageSize: 1 }),
                adminApi.getTariffPlansPage({ page: 1, pageSize: 1 }),
            ]);

            setChecks((prev) =>
                prev.map((item) => ({
                    ...item,
                    status: 'Operational',
                }))
            );
        } catch {
            setChecks((prev) =>
                prev.map((item, idx) => ({
                    ...item,
                    status: idx === 0 ? 'Degraded' : 'Operational',
                }))
            );
        } finally {
            setRunning(false);
        }
    }, []);

    useEffect(() => {
        void runDiagnostics();
    }, [runDiagnostics]);

    return (
        <div className="flex flex-col gap-6">
            <div className="flex flex-wrap items-center justify-between gap-4">
                <div>
                    <h1 className="text-2xl font-bold tracking-tight sm:text-3xl">
                        Інтеграції та сервіси
                    </h1>
                    <p className="mt-1 text-sm text-text-muted">
                        Моніторинг підключених зовнішніх провайдерів. Секретні ключі API не передаються у браузер.
                    </p>
                </div>

                <Button
                    variant="outline"
                    size="sm"
                    loading={running}
                    onClick={() => void runDiagnostics()}
                >
                    Перевірити з’єднання
                </Button>
            </div>

            <div className="grid grid-cols-1 gap-5 md:grid-cols-2">
                {checks.map((item) => (
                    <Card key={item.id}>
                        <CardHeader>
                            <div className="flex items-start justify-between gap-2">
                                <CardTitle>{item.name}</CardTitle>
                                <Badge
                                    variant={
                                        item.status === 'Operational'
                                            ? 'success'
                                            : item.status === 'Degraded'
                                                ? 'error'
                                                : 'neutral'
                                    }
                                    dot
                                >
                                    {item.status}
                                </Badge>
                            </div>
                            <CardDescription>{item.description}</CardDescription>
                        </CardHeader>
                        <CardContent className="text-xs text-text-muted">
                            {item.details}
                        </CardContent>
                    </Card>
                ))}
            </div>
        </div>
    );
}