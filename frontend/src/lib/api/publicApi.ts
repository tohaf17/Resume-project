import { API_BASE_URL, apiFetch } from './client';
import type {
    CreateGuestResumeRequest,
    CreateGuestResumeResponse,
    LandingPageResponse,
    StaticPageDetailsResponse,
    TariffPlanResponse,
    TemplateSummaryResponse,
} from './types';

const PUBLIC_REVALIDATE_SECONDS = 300;

async function fetchPublicServer<T>(path: string): Promise<T | null> {
    try {
        const res = await fetch(`${API_BASE_URL}${path}`, {
            next: { revalidate: PUBLIC_REVALIDATE_SECONDS },
        });
        if (!res.ok) return null;
        return (await res.json()) as T;
    } catch {
        return null;
    }
}

export const publicServerApi = {
    getLanding: () => fetchPublicServer<LandingPageResponse>('/api/landing'),

    getStaticPage: (slug: 'about' | 'pricing' | 'faq') =>
        fetchPublicServer<StaticPageDetailsResponse>(`/api/pages/${slug}`),

    getTemplates: () =>
        fetchPublicServer<TemplateSummaryResponse[]>('/api/templates'),

    getTariffPlans: () =>
        fetchPublicServer<TariffPlanResponse[]>('/api/tariff-plans'),
};

export const publicClientApi = {
    getTemplates: (params?: { category?: string; isPremium?: boolean }) => {
        const query = new URLSearchParams();
        if (params?.category) query.set('category', params.category);
        if (typeof params?.isPremium === 'boolean') {
            query.set('isPremium', String(params.isPremium));
        }
        const qs = query.toString();
        return apiFetch<TemplateSummaryResponse[]>(
            `/api/templates${qs ? `?${qs}` : ''}`,
            { method: 'GET' }
        );
    },

    createGuestResume: (payload: CreateGuestResumeRequest) =>
        apiFetch<CreateGuestResumeResponse>('/api/guest/resumes', {
            method: 'POST',
            credentials: 'include',
            body: JSON.stringify(payload),
        }),
};

export function resolveTemplatePreviewUrl(rawUrl: string | null | undefined): string {
    if (!rawUrl) return '';
    if (rawUrl.startsWith('http://') || rawUrl.startsWith('https://')) {
        return rawUrl;
    }
    const normalized = rawUrl.startsWith('/') ? rawUrl : `/${rawUrl}`;
    if (normalized.startsWith('/images/templates/') || normalized.startsWith('/templates/')) {
        return normalized;
    }
    return `${API_BASE_URL}${normalized}`;
}