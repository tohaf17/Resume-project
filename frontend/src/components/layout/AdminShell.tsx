'use client';

import React, { useEffect, useState } from 'react';
import Link from 'next/link';
import { usePathname, useRouter } from 'next/navigation';
import { Badge, Button, Skeleton, useToast } from '@/components/UI';
import { useAuthStore } from '@/features/auth/authStore';
import { authApi } from '@/lib/api/authApi';
import type { AdminDto } from '@/lib/api/types';
import { cn } from '@/lib/cn';
import { ThemeToggle } from './ThemeToggle';

const ADMIN_NAV = [
    { href: '/admin/templates', label: 'Шаблони' },
    { href: '/admin/tariffs', label: 'Тарифні плани' },
    { href: '/admin/logs', label: 'Журнал активності' },
    { href: '/admin/integrations', label: 'Інтеграції' },
];

export function AdminShell({ children }: { children: React.ReactNode }) {
    const pathname = usePathname();
    const router = useRouter();
    const { pushToast } = useToast();

    const isInitialized = useAuthStore((s) => s.isInitialized);
    const refreshToken = useAuthStore((s) => s.refreshToken);
    const role = useAuthStore((s) => s.role);
    const user = useAuthStore((s) => s.user) as AdminDto | null;
    const hydrate = useAuthStore((s) => s.hydrateFromSessionStorage);
    const clearSession = useAuthStore((s) => s.clearSession);

    const [loggingOut, setLoggingOut] = useState(false);

    useEffect(() => {
        hydrate();
    }, [hydrate]);

    useEffect(() => {
        if (!isInitialized) return;
        if (pathname === '/admin/login') return;

        if (!refreshToken) {
            router.replace('/admin/login');
            return;
        }

        if (role !== 'Admin') {
            router.replace('/dashboard');
        }
    }, [isInitialized, refreshToken, role, pathname, router]);

    if (pathname === '/admin/login') {
        return <>{children}</>;
    }

    const handleLogout = async () => {
        if (loggingOut) return;
        setLoggingOut(true);

        try {
            if (refreshToken) {
                await authApi.logout({ refreshToken });
            }
        } catch {
            // Очищуємо локальний стан навіть при помилці
        } finally {
            clearSession();
            setLoggingOut(false);
            pushToast({ variant: 'info', title: 'Сесію адміністратора завершено' });
            router.replace('/admin/login');
        }
    };

    if (!isInitialized || !refreshToken || role !== 'Admin') {
        return (
            <div className="min-h-screen bg-surface p-6">
                <div className="mx-auto max-w-7xl flex flex-col gap-4">
                    <Skeleton className="h-12 w-full" />
                    <Skeleton className="h-72 w-full" />
                </div>
            </div>
        );
    }

    return (
        <div className="min-h-screen flex flex-col bg-surface-muted/30 text-text">
            <header className="sticky top-0 z-30 border-b border-border bg-surface">
                <div className="mx-auto flex h-16 max-w-7xl items-center justify-between px-4 sm:px-6 lg:px-8">
                    <div className="flex items-center gap-6">
                        <Link href="/admin/templates" className="flex items-center gap-2 font-bold">
                            <span className="inline-flex h-8 w-8 items-center justify-center rounded-md bg-slate-900 text-white dark:bg-primary dark:text-primary-foreground font-mono text-xs font-bold">
                                ADM
                            </span>
                            <span className="hidden sm:inline">Resume Builder Admin</span>
                        </Link>

                        <nav aria-label="Навігація адмін-панелі" className="hidden md:flex items-center gap-1">
                            {ADMIN_NAV.map((item) => {
                                const active =
                                    pathname === item.href || pathname.startsWith(`${item.href}/`);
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
                        <Badge variant="primary" className="hidden sm:inline-flex">
                            {user?.email || 'Admin'}
                        </Badge>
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

                {/* Mobile sub-nav */}
                <nav
                    aria-label="Мобільна навігація адмін-панелі"
                    className="flex md:hidden overflow-x-auto border-t border-border bg-surface px-4 py-2 gap-2"
                >
                    {ADMIN_NAV.map((item) => {
                        const active =
                            pathname === item.href || pathname.startsWith(`${item.href}/`);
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