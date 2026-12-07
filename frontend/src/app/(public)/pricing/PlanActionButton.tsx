'use client';

import Link from 'next/link';
import { Button } from '@/components/UI';
import { useAuthStore } from '@/features/auth/authStore';

interface PlanActionButtonProps {
    isFree: boolean;
}

export function PlanActionButton({ isFree }: PlanActionButtonProps) {
    const isAuthenticated = useAuthStore((s) => Boolean(s.user));

    if (isFree) {
        return (
            <Link href="/templates" className="w-full">
                <Button fullWidth variant="outline">
                    Почати безкоштовно
                </Button>
            </Link>
        );
    }

    const href = isAuthenticated
        ? '/dashboard/billing'
        : '/auth/login?returnUrl=/dashboard/billing';

    return (
        <Link href={href} className="w-full">
            <Button fullWidth variant="primary">
                Оформити Pro
            </Button>
        </Link>
    );
}