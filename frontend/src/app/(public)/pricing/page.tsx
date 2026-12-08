import React from 'react';
import type { Metadata } from 'next';
import { publicServerApi } from '@/lib/api/publicApi';
import { PricingPlans } from './PricingPlans';

export const dynamic = 'force-dynamic';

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

            <PricingPlans plans={activePlans} />
        </div>
    );
}
