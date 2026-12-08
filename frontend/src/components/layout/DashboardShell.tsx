'use client';

import React, { useEffect, useState } from 'react';
import Link from 'next/link';
import { usePathname, useRouter } from 'next/navigation';
import { Button, Skeleton, useToast } from '@/components/UI';
import { useAuthStore } from '@/features/auth/authStore';
import { authApi } from '@/lib/api/authApi';
import type { UserDto } from '@/lib/api/types';
import { cn } from '@/lib/cn';
import { ThemeToggle } from './ThemeToggle';

const DASHBOARD_NAV = [
    { href: '/dashboard', label: 'Огляд' },
    { href: '/dashboard/resumes', label: 'Мої резюме' },
    { href: '/dashboard/billing', label: 'Підписка та оплати' },
    { href: '/dashboard/account', label: 'Акаунт' },
];

export function DashboardShell({ children }: { children: React.ReactNode }) {
    const pathname = usePathname();
    const router = useRouter();
    const { pushToast } = useToast();

    const isInitialized = useAuthStore((s) => s.isInitialized);
    const refreshToken = useAuthStore((s) => s.refreshToken);
    const role = useAuthStore((s) => s.role);
    const user = useAuthStore((s) => s.user) as UserDto | null;
    const hydrate = useAuthStore((s) => s.hydrateFromSessionStorage);
    const clearSession = useAuthStore((s) => s.clearSession);

    const [loggingOut, setLoggingOut] = useState(false);

    useEffect(() => {
        hydrate();
    }, [hydrate]);

    useEffect(() => {
        if (!isInitialized) return;

        if (!refreshToken) {
            router.replace(`/auth/login?returnUrl=${encodeURIComponent(pathname || '/dashboard')}`);
            return;
        }

        if (role === 'Admin') {
            router.replace('/admin/templates');
        }
    }, [isInitialized, refreshToken, role, pathname, router]);

    const handleLogout = async () => {
        if (loggingOut) return;
        setLoggingOut(true);

        try {
            if (refreshToken) {
                await authApi.logout({ refreshToken });
            }
        } catch {
        } finally {
            clearSession();
            setLoggingOut(false);
            pushToast({ variant: 'info', title: 'Ви вийшли з акаунта' });
            router.replace('/');
        }
    };

    if (!isInitialized || !refreshToken || role === 'Admin') {
        return (
            <div className="min-h-screen bg-surface p-6">
                <div className="mx-auto max-w-6xl flex flex-col gap-4">
                    <Skeleton className="h-12 w-full" />
                    <Skeleton className="h-64 w-full" />
                </div>
            </div>
        );
    }

    const displayName =
        [user?.firstName, user?.lastName].filter(Boolean).join(' ') ||
        user?.username ||
        user?.telegramUsername ||
        user?.email ||
        'Користувач';

    return (
        <div className="min-h-screen flex flex-col bg-surface-muted/30 text-text">
            {/* Top Bar */}
            <header className="sticky top-0 z-30 border-b border-border bg-surface">
                <div className="mx-auto flex h-16 max-w-7xl items-center justify-between px-4 sm:px-6 lg:px-8">
                    <div className="flex items-center gap-6">
                        <Link href="/" className="flex items-center gap-2 font-bold text-text">
                            <span className="inline-flex h-8 w-8 items-center justify-center rounded-md bg-primary text-primary-foreground font-mono text-sm font-bold">
                                CV
                            </span>
                            <span className="hidden sm:inline">Resume Builder</span>
                        </Link>

                        <nav aria-label="Навігація кабінету" className="hidden md:flex items-center gap-1">
                            {DASHBOARD_NAV.map((item) => {
                                const active =
                                    item.href === '/dashboard'
                                        ? pathname === '/dashboard'
                                        : pathname === item.href || pathname.startsWith(`${item.href}/`);

                                return (
                                    <Link
                                        key={item.href}
                                        href={item.href}
                                        aria-current={active ? 'page' : undefined}
                                        className={cn(
                                            'rounded-md px-3 py-2 text-sm font-medium transition-colors',
                                            active
                                                ? 'bg-primary/15 text-text font-semibold'
                                                : 'text-text-muted hover:bg-surface-muted hover:text-text'
                                        )}
                                    >
                                        {item.label}
                                    </Link>
                                );
                            })}
                        </nav>
                    </div>

                    <div className="flex items-center gap-3">
                        <span className="hidden sm:inline text-xs font-medium text-text-muted">
                            {displayName}
                        </span>
                        <ThemeToggle />
                        <Button
                            variant="outline"
                            size="sm"
                            loading={loggingOut}
                            onClick={handleLogout}
                        >
                            Вийти
                        </Button>
                    </div>
                </div>

                {/* Mobile sub-navigation */}
                <nav
                    aria-label="Мобільна навігація кабінету"
                    className="flex md:hidden overflow-x-auto border-t border-border bg-surface px-4 py-2 gap-2"
                >
                    {DASHBOARD_NAV.map((item) => {
                        const active =
                            item.href === '/dashboard'
                                ? pathname === '/dashboard'
                                : pathname === item.href || pathname.startsWith(`${item.href}/`);

                        return (
                            <Link
                                key={item.href}
                                href={item.href}
                                aria-current={active ? 'page' : undefined}
                                className={cn(
                                    'whitespace-nowrap rounded-md px-3 py-1.5 text-xs font-medium',
                                    active
                                        ? 'bg-primary text-primary-foreground'
                                        : 'bg-surface-muted text-text-muted'
                                )}
                            >
                                {item.label}
                            </Link>
                        );
                    })}
                </nav>
            </header>

            <main className="mx-auto w-full max-w-7xl flex-1 px-4 py-8 sm:px-6 lg:px-8">
                {children}
            </main>
        </div>
    );
}