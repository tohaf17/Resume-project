import React from 'react';
import type { Metadata } from 'next';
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
} from '@/components/UI';
import { publicServerApi } from '@/lib/api/publicApi';

export const revalidate = 300;

export const metadata: Metadata = {
    title: 'Тарифи та підписки — Resume Builder',
    description: 'Порівняйте можливості безкоштовного доступу та Pro-тарифів Resume Builder.',
    alternates: { canonical: '/pricing' },
};

export default async function PricingPage() {
    const [plans, staticIntro] = await Promise.all([
        publicServerApi.getTariffPlans(),
        publicServerApi.getStaticPage('pricing'),
    ]);

    const activePlans = (plans ?? []).filter((p) => p.isActive);

    return (
        <div className="mx-auto max-w-7xl px-4 py-12 sm:px-6 lg:px-8">
            <div className="mx-auto mb-12 max-w-2xl text-center">
                <h1 className="text-3xl font-bold tracking-tight text-text sm:text-4xl">
                    {staticIntro?.title || 'Тарифні плани'}
                </h1>
                <p className="mt-3 text-base text-text-muted">
                    {staticIntro?.content ||
                        'Почніть створювати резюме безкоштовно або розблокуйте преміум-шаблони й розширені можливості експорту.'}
                </p>
            </div>

            {activePlans.length === 0 ? (
                <EmptyState
                    title="Тарифні плани зараз оновлюються"
                    description="Ви вже можете безкоштовно створити резюме з відкритих шаблонів."
                    action={
                        <Link href="/templates">
                            <Button>Перейти до шаблонів</Button>
                        </Link>
                    }
                />
            ) : (
                <div className="grid grid-cols-1 gap-6 md:grid-cols-2 lg:grid-cols-3">
                    {activePlans.map((plan) => {
                        const isFree = plan.price === 0;
                        return (
                            <Card key={plan.id} className="flex flex-col justify-between">
                                <div>
                                    <CardHeader>
                                        <div className="flex items-center justify-between gap-2">
                                            <CardTitle className="text-xl">{plan.name}</CardTitle>
                                            {!isFree && <Badge variant="primary">Pro</Badge>}
                                        </div>
                                        <CardDescription>
                                            {plan.durationDays > 0
                                                ? `Термін дії: ${plan.durationDays} днів`
                                                : 'Базовий доступ'}
                                        </CardDescription>
                                    </CardHeader>

                                    <div className="my-4 flex items-baseline gap-1">
                                        <span className="text-3xl font-bold text-text">
                                            {isFree ? '0' : plan.price}
                                        </span>
                                        <span className="text-sm text-text-muted">
                                            {isFree ? 'UAH / безкоштовно' : plan.currency}
                                        </span>
                                    </div>

                                    <CardContent>
                                        <ul className="flex flex-col gap-2.5 text-sm">
                                            {plan.features.map((feat) => (
                                                <li key={feat.id} className="flex items-start gap-2">
                                                    <span className="mt-0.5 text-success font-bold" aria-hidden="true">
                                                        ✓
                                                    </span>
                                                    <span>{feat.name}</span>
                                                </li>
                                            ))}
                                        </ul>
                                    </CardContent>
                                </div>

                                <CardFooter>
                                    <Link
                                        href={isFree ? '/templates' : '/auth/login?returnUrl=/dashboard/billing'}
                                        className="w-full"
                                    >
                                        <Button fullWidth variant={isFree ? 'outline' : 'primary'}>
                                            {isFree ? 'Почати безкоштовно' : 'Обрати план'}
                                        </Button>
                                    </Link>
                                </CardFooter>
                            </Card>
                        );
                    })}
                </div>
            )}
        </div>
    );
}