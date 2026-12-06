'use client';

import React, { useEffect, useState } from 'react';
import Link from 'next/link';
import { usePathname } from 'next/navigation';
import { Button } from '@/components/UI';
import { useAuthStore } from '@/features/auth/authStore';
import { cn } from '@/lib/cn';
import { ThemeToggle } from './ThemeToggle';

const NAV_ITEMS = [
    { href: '/templates', label: 'Шаблони' },
    { href: '/pricing', label: 'Тарифи' },
    { href: '/about', label: 'Про сервіс' },
    { href: '/faq', label: 'FAQ' },
    { href: '/blog', label: 'Блог' },
];

export function PublicHeader() {
    const pathname = usePathname();
    const [mobileMenuOpen, setMobileMenuOpen] = useState(false);

    const refreshToken = useAuthStore((s) => s.refreshToken);
    const role = useAuthStore((s) => s.role);
    const hydrate = useAuthStore((s) => s.hydrateFromSessionStorage);

    useEffect(() => {
        hydrate();
    }, [hydrate]);

    useEffect(() => {
        setMobileMenuOpen(false);
    }, [pathname]);

    const isAuthenticated = Boolean(refreshToken);
    const cabinetHref = role === 'Admin' ? '/admin/templates' : '/dashboard';

    return (
        <header className="sticky top-0 z-40 border-b border-border bg-surface/95 backdrop-blur">
            <div className="mx-auto flex h-16 max-w-7xl items-center justify-between px-4 sm:px-6 lg:px-8">
                <div className="flex items-center gap-8">
                    <Link
                        href="/"
                        className="flex items-center gap-2 text-lg font-bold tracking-tight text-text"
                    >
                        <span className="inline-flex h-8 w-8 items-center justify-center rounded-md bg-primary text-primary-foreground font-mono text-sm font-bold">
                            CV
                        </span>
                        <span>Resume Builder</span>
                    </Link>

                    <nav aria-label="Головна навігація" className="hidden md:flex items-center gap-1">
                        {NAV_ITEMS.map((item) => {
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
                                            ? 'bg-surface-muted text-text'
                                            : 'text-text-muted hover:bg-surface-muted hover:text-text'
                                    )}
                                >
                                    {item.label}
                                </Link>
                            );
                        })}
                    </nav>
                </div>

                <div className="hidden md:flex items-center gap-3">
                    <ThemeToggle />

                    {isAuthenticated ? (
                        <Link href={cabinetHref}>
                            <Button size="sm">Перейти в кабінет</Button>
                        </Link>
                    ) : (
                        <>
                            <Link href="/auth/login">
                                <Button variant="ghost" size="sm">
                                    Увійти
                                </Button>
                            </Link>
                            <Link href="/templates">
                                <Button size="sm">Створити резюме</Button>
                            </Link>
                        </>
                    )}
                </div>

                {/* Mobile controls */}
                <div className="flex items-center gap-2 md:hidden">
                    <ThemeToggle />
                    <button
                        type="button"
                        aria-expanded={mobileMenuOpen}
                        aria-controls="mobile-public-nav"
                        aria-label={mobileMenuOpen ? 'Закрити меню' : 'Відкрити меню'}
                        onClick={() => setMobileMenuOpen((prev) => !prev)}
                        className="inline-flex h-9 w-9 items-center justify-center rounded-md border border-border bg-surface text-text hover:bg-surface-muted"
                    >
                        <svg className="h-5 w-5" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={2}>
                            {mobileMenuOpen ? (
                                <path strokeLinecap="round" strokeLinejoin="round" d="M6 18L18 6M6 6l12 12" />
                            ) : (
                                <path strokeLinecap="round" strokeLinejoin="round" d="M4 6h16M4 12h16M4 18h16" />
                            )}
                        </svg>
                    </button>
                </div>
            </div>

            {mobileMenuOpen && (
                <div
                    id="mobile-public-nav"
                    className="border-t border-border bg-surface px-4 py-4 md:hidden"
                >
                    <nav aria-label="Мобільна навігація" className="flex flex-col gap-1">
                        {NAV_ITEMS.map((item) => {
                            const active =
                                pathname === item.href || pathname.startsWith(`${item.href}/`);
                            return (
                                <Link
                                    key={item.href}
                                    href={item.href}
                                    aria-current={active ? 'page' : undefined}
                                    className={cn(
                                        'rounded-md px-3 py-2.5 text-sm font-medium',
                                        active
                                            ? 'bg-surface-muted text-text'
                                            : 'text-text-muted hover:bg-surface-muted hover:text-text'
                                    )}
                                >
                                    {item.label}
                                </Link>
                            );
                        })}
                    </nav>

                    <div className="mt-4 flex flex-col gap-2 border-t border-border pt-4">
                        {isAuthenticated ? (
                            <Link href={cabinetHref}>
                                <Button fullWidth>Перейти в кабінет</Button>
                            </Link>
                        ) : (
                            <>
                                <Link href="/templates">
                                    <Button fullWidth>Створити резюме безкоштовно</Button>
                                </Link>
                                <Link href="/auth/login">
                                    <Button variant="outline" fullWidth>
                                        Увійти через Telegram
                                    </Button>
                                </Link>
                            </>
                        )}
                    </div>
                </div>
            )}
        </header>
    );
}