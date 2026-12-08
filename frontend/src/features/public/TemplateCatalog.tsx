'use client';

import React, { useEffect, useMemo, useState } from 'react';
import Link from 'next/link';
import { useRouter } from 'next/navigation';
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
    Input,
    Modal,
    Select,
    useToast,
} from '@/components/UI';
import { useAuthStore } from '@/features/auth/authStore';
import { saveGuestDraftMeta } from '@/features/auth/guestClaim';
import { dashboardApi } from '@/lib/api/dashboardApi';
import { publicClientApi, resolveTemplatePreviewUrl } from '@/lib/api/publicApi';
import { ApiError, type TemplateSummaryResponse } from '@/lib/api/types';

export interface TemplateCatalogProps {
    initialTemplates: TemplateSummaryResponse[];
}

type AccessFilter = 'all' | 'free' | 'premium';

export function TemplateCatalog({ initialTemplates }: TemplateCatalogProps) {
    const router = useRouter();
    const { pushToast } = useToast();

    const refreshToken = useAuthStore((s) => s.refreshToken);
    const user = useAuthStore((s) => s.user);
    const isInitialized = useAuthStore((s) => s.isInitialized);
    const hydrateFromSessionStorage = useAuthStore((s) => s.hydrateFromSessionStorage);

    const [templates, setTemplates] = useState<TemplateSummaryResponse[]>(initialTemplates);
    const [loadingTemplates, setLoadingTemplates] = useState(initialTemplates.length === 0);
    const [hasPro, setHasPro] = useState(false);
    const [categoryFilter, setCategoryFilter] = useState<string>('all');
    const [accessFilter, setAccessFilter] = useState<AccessFilter>('all');
    const [searchQuery, setSearchQuery] = useState<string>('');
    const [creatingTemplateId, setCreatingTemplateId] = useState<string | null>(null);
    const [premiumModalTemplate, setPremiumModalTemplate] =
        useState<TemplateSummaryResponse | null>(null);

    useEffect(() => {
        if (!isInitialized) {
            hydrateFromSessionStorage();
        }
    }, [isInitialized, hydrateFromSessionStorage]);

    const isAuthenticated = Boolean(refreshToken || user);

    useEffect(() => {
        if (!isInitialized) return;

        if (!isAuthenticated) {
            setHasPro(false);
            return;
        }

        let cancelled = false;

        dashboardApi
            .getSubscription()
            .then((sub) => {
                if (cancelled) return;
                const isActivePro =
                    sub.status.toLowerCase() === 'active' &&
                    sub.tariffPlan.toLowerCase().includes('pro');
                setHasPro(isActivePro);
            })
            .catch(() => {
                if (!cancelled) {
                    setHasPro(false);
                }
            });

        return () => {
            cancelled = true;
        };
    }, [isInitialized, isAuthenticated]);

    useEffect(() => {
        if (initialTemplates.length > 0) {
            setTemplates(initialTemplates);
            setLoadingTemplates(false);
            return;
        }

        let cancelled = false;
        setLoadingTemplates(true);

        publicClientApi
            .getTemplates()
            .then((items) => {
                if (!cancelled && Array.isArray(items)) {
                    setTemplates(items);
                }
            })
            .catch(() => {
                // Залишаємо порожній стан, якщо API недоступний
            })
            .finally(() => {
                if (!cancelled) {
                    setLoadingTemplates(false);
                }
            });

        return () => {
            cancelled = true;
        };
    }, [initialTemplates]);

    const categories = useMemo(() => {
        const unique = Array.from(
            new Set(templates.map((t) => t.category).filter(Boolean))
        );
        return [
            { value: 'all', label: 'Усі категорії' },
            ...unique.map((c) => ({ value: c, label: c })),
        ];
    }, [templates]);

    const filteredTemplates = useMemo(() => {
        return templates.filter((tpl) => {
            if (categoryFilter !== 'all' && tpl.category !== categoryFilter) {
                return false;
            }
            if (accessFilter === 'free' && tpl.isPremium) {
                return false;
            }
            if (accessFilter === 'premium' && !tpl.isPremium) {
                return false;
            }
            if (searchQuery.trim()) {
                const q = searchQuery.trim().toLowerCase();
                const matchName = tpl.name.toLowerCase().includes(q);
                const matchCat = tpl.category.toLowerCase().includes(q);
                if (!matchName && !matchCat) return false;
            }
            return true;
        });
    }, [templates, categoryFilter, accessFilter, searchQuery]);

    const handleUseTemplate = async (template: TemplateSummaryResponse) => {
        if (creatingTemplateId) return;
        setCreatingTemplateId(template.id);

        try {
            if (isAuthenticated) {
                const created = await dashboardApi.createResume({
                    templateId: template.id,
                    title: template.name,
                });

                router.push(`/editor/${created.id}`);
                return;
            }

            const draft = await publicClientApi.createGuestResume({
                templateId: template.id,
            });

            saveGuestDraftMeta({
                resumeId: draft.id,
                templateId: draft.templateId,
                expiresAt: draft.expiresAt,
            });

            router.push(`/editor/guest/${draft.id}`);
        } catch (err) {
            const message =
                err instanceof ApiError
                    ? err.message
                    : 'Не вдалося створити резюме з обраного шаблону. Спробуйте ще раз.';

            pushToast({
                variant: 'error',
                title: 'Помилка створення резюме',
                description: message,
            });
        } finally {
            setCreatingTemplateId(null);
        }
    };

    return (
        <div className="flex flex-col gap-6">
            {/* Filter bar */}
            <div className="grid grid-cols-1 gap-4 rounded-xl border border-border bg-surface-muted/40 p-4 sm:grid-cols-3">
                <Input
                    label="Пошук шаблону"
                    placeholder="Наприклад: Minimal, Classic..."
                    value={searchQuery}
                    onChange={(e) => setSearchQuery(e.target.value)}
                />

                <Select
                    label="Категорія"
                    value={categoryFilter}
                    options={categories}
                    onChange={(e) => setCategoryFilter(e.target.value)}
                />

                <Select
                    label="Доступ"
                    value={accessFilter}
                    options={[
                        { value: 'all', label: 'Усі шаблони' },
                        { value: 'free', label: 'Безкоштовні (Free)' },
                        { value: 'premium', label: 'Преміум (Pro)' },
                    ]}
                    onChange={(e) => setAccessFilter(e.target.value as AccessFilter)}
                />
            </div>

            {/* Results grid */}
            {loadingTemplates ? (
                <div className="grid grid-cols-1 gap-6 sm:grid-cols-2 lg:grid-cols-3">
                    <div className="h-96 animate-pulse rounded-xl border border-border bg-surface-muted/40" />
                    <div className="h-96 animate-pulse rounded-xl border border-border bg-surface-muted/40" />
                </div>
            ) : filteredTemplates.length === 0 ? (
                <EmptyState
                    title="Шаблонів за вашим запитом не знайдено"
                    description="Спробуйте скинути фільтри категорії або змінити пошуковий запит."
                    action={
                        <Button
                            variant="outline"
                            onClick={() => {
                                setCategoryFilter('all');
                                setAccessFilter('all');
                                setSearchQuery('');
                            }}
                        >
                            Скинути фільтри
                        </Button>
                    }
                />
            ) : (
                <div className="grid grid-cols-1 gap-6 sm:grid-cols-2 lg:grid-cols-3">
                    {filteredTemplates.map((tpl) => {
                        const previewSrc = resolveTemplatePreviewUrl(
                            tpl.previewImageUrl || tpl.previewUrl
                        );
                        const isLoadingThis = creatingTemplateId === tpl.id;
                        const isLocked = tpl.isPremium && !hasPro;

                        return (
                            <Card key={tpl.id} interactive padding="none" className="flex flex-col overflow-hidden">
                                {/* Preview thumbnail */}
                                <div className="relative aspect-[3/4] w-full overflow-hidden border-b border-border bg-surface-muted">
                                    {previewSrc ? (
                                        // eslint-disable-next-line @next/next/no-img-element
                                        <img
                                            src={previewSrc}
                                            alt={`Прев’ю шаблону ${tpl.name}`}
                                            className="h-full w-full object-cover object-top"
                                            loading="lazy"
                                        />
                                    ) : (
                                        <div className="flex h-full w-full flex-col items-center justify-center p-6 text-center text-text-muted">
                                            <span className="font-mono text-xs uppercase tracking-wider">
                                                {tpl.category}
                                            </span>
                                            <span className="mt-1 text-sm font-medium">{tpl.name}</span>
                                        </div>
                                    )}

                                    <div className="absolute top-3 right-3">
                                        {tpl.isPremium ? (
                                            <Badge variant="primary" className="shadow-sm">
                                                {isLocked && (
                                                    <svg
                                                        className="h-3.5 w-3.5"
                                                        viewBox="0 0 20 20"
                                                        fill="currentColor"
                                                        aria-hidden="true"
                                                    >
                                                        <path
                                                            fillRule="evenodd"
                                                            d="M10 1a4.5 4.5 0 00-4.5 4.5V9H5a2 2 0 00-2 2v6a2 2 0 002 2h10a2 2 0 002-2v-6a2 2 0 00-2-2h-.5V5.5A4.5 4.5 0 0010 1zm3 8V5.5a3 3 0 10-6 0V9h6z"
                                                            clipRule="evenodd"
                                                        />
                                                    </svg>
                                                )}
                                                Pro
                                            </Badge>
                                        ) : (
                                            <Badge variant="success" className="shadow-sm">
                                                Free
                                            </Badge>
                                        )}
                                    </div>
                                </div>

                                <div className="flex flex-1 flex-col justify-between p-5">
                                    <CardHeader className="pb-2">
                                        <CardTitle>{tpl.name}</CardTitle>
                                        <CardDescription>{tpl.category}</CardDescription>
                                    </CardHeader>

                                    <CardContent className="text-xs text-text-muted">
                                        {isLocked
                                            ? 'Доступно для користувачів із активною Pro-підпискою.'
                                            : tpl.isPremium
                                                ? 'Доступно за вашою Pro-підпискою.'
                                                : 'Можна заповнити та завантажити PDF одразу без реєстрації.'}
                                    </CardContent>

                                    <CardFooter>
                                        {isLocked ? (
                                            <Button
                                                fullWidth
                                                variant="outline"
                                                onClick={() => setPremiumModalTemplate(tpl)}
                                            >
                                                Відкрити з Pro
                                            </Button>
                                        ) : (
                                            <Button
                                                fullWidth
                                                loading={isLoadingThis}
                                                disabled={Boolean(creatingTemplateId)}
                                                onClick={() => void handleUseTemplate(tpl)}
                                            >
                                                Використати шаблон
                                            </Button>
                                        )}
                                    </CardFooter>
                                </div>
                            </Card>
                        );
                    })}
                </div>
            )}

            {/* Premium lock modal (NFR-U-5) */}
            <Modal
                open={Boolean(premiumModalTemplate)}
                onClose={() => setPremiumModalTemplate(null)}
                title={`Шаблон «${premiumModalTemplate?.name ?? ''}» доступний у Pro`}
                description="Преміум-шаблони відкриваються після входу в акаунт та активації підписки."
                footer={
                    <>
                        <Button variant="ghost" onClick={() => setPremiumModalTemplate(null)}>
                            Закрити
                        </Button>
                        <Link href="/pricing">
                            <Button variant="outline">Переглянути тарифи</Button>
                        </Link>
                        <Link
                            href={
                                isAuthenticated
                                    ? '/dashboard/billing'
                                    : '/auth/login?returnUrl=/dashboard/billing'
                            }
                        >
                            <Button>{isAuthenticated ? 'Оформити Pro' : 'Увійти через Telegram'}</Button>
                        </Link>
                    </>
                }
            >
                <p className="text-text-muted">
                    Ви можете почати роботу з будь-яким безкоштовним шаблоном прямо зараз без входу, або
                    авторизуватися через Telegram, щоб підключити Pro-тариф.
                </p>
            </Modal>
        </div>
    );
}