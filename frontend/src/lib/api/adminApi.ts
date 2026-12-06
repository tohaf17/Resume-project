import { useAuthStore } from '@/features/auth/authStore';
import {
    API_BASE_URL,
    apiFetch,
    refreshAccessTokenSingleFlight,
} from './client';
import {
    ApiError,
    type ActivityLogPageResponse,
    type ActivityLogQueryParams,
    type AdminTemplateListResponse,
    type AdminTemplateResponse,
    type CreateAdminTemplateRequest,
    type CreateTariffPlanRequest,
    type TariffPlanListResponse,
    type TariffPlanResponse,
    type UpdateAdminTemplateRequest,
    type UpdateTariffPlanRequest,
} from './types';

function buildLogsQueryString(params: ActivityLogQueryParams): string {
    const qs = new URLSearchParams();
    if (params.from) qs.set('from', new Date(params.from).toISOString());
    if (params.to) qs.set('to', new Date(params.to).toISOString());
    if (params.eventType?.trim()) qs.set('eventType', params.eventType.trim());
    if (params.page) qs.set('page', String(params.page));
    if (params.pageSize) qs.set('pageSize', String(params.pageSize));
    const str = qs.toString();
    return str ? `?${str}` : '';
}

async function downloadAuthorizedFile(
    path: string,
    fallbackFilename: string,
    retried = false
): Promise<void> {
    const store = useAuthStore.getState();
    let token = store.accessToken;
    if (!token && store.refreshToken) {
        token = await refreshAccessTokenSingleFlight();
    }

    const response = await fetch(`${API_BASE_URL}${path}`, {
        method: 'GET',
        credentials: 'include',
        headers: token ? { Authorization: `Bearer ${token}` } : undefined,
    });

    if (response.status === 401 && !retried) {
        const newToken = await refreshAccessTokenSingleFlight();
        if (newToken) {
            return downloadAuthorizedFile(path, fallbackFilename, true);
        }
    }

    if (!response.ok) {
        let message = `Помилка експорту (${response.status})`;
        try {
            const data = await response.json();
            if (data?.message) message = data.message;
        } catch {
            // ignore json parse errors
        }
        throw new ApiError(message, response.status);
    }

    const blob = await response.blob();
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = fallbackFilename;
    document.body.appendChild(a);
    a.click();
    a.remove();
    window.setTimeout(() => URL.revokeObjectURL(url), 5000);
}

export const adminApi = {
    // === Templates ===
    getTemplatesPage: (params: {
        page?: number;
        pageSize?: number;
        isPublished?: boolean;
        category?: string;
    }) => {
        const qs = new URLSearchParams();
        qs.set('page', String(params.page ?? 1));
        qs.set('pageSize', String(params.pageSize ?? 20));
        if (typeof params.isPublished === 'boolean') {
            qs.set('isPublished', String(params.isPublished));
        }
        if (params.category?.trim()) {
            qs.set('category', params.category.trim());
        }
        return apiFetch<AdminTemplateListResponse>(
            `/api/admin/templates?${qs.toString()}`,
            {
                method: 'GET',
                auth: true,
                cache: 'no-store',
            }
        );
    },

    getTemplateById: (id: string) =>
        apiFetch<AdminTemplateResponse>(`/api/admin/templates/${id}`, {
            method: 'GET',
            auth: true,
            cache: 'no-store',
        }),

    createTemplate: (
        metadata: CreateAdminTemplateRequest,
        layoutFile: File,
        previewFile: File
    ) => {
        const formData = new FormData();
        formData.append('layout', layoutFile);
        formData.append('preview', previewFile);
        formData.append('metadata', JSON.stringify(metadata));

        return apiFetch<AdminTemplateResponse>('/api/admin/templates', {
            method: 'POST',
            auth: true,
            body: formData,
        });
    },

    updateTemplate: (id: string, payload: UpdateAdminTemplateRequest) =>
        apiFetch<AdminTemplateResponse>(`/api/admin/templates/${id}`, {
            method: 'PUT',
            auth: true,
            body: JSON.stringify(payload),
        }),

    deleteTemplate: (id: string) =>
        apiFetch<void>(`/api/admin/templates/${id}`, {
            method: 'DELETE',
            auth: true,
        }),

    // === Tariff Plans ===
    getTariffPlansPage: (params: {
        page?: number;
        pageSize?: number;
        isActive?: boolean;
    }) => {
        const qs = new URLSearchParams();
        qs.set('page', String(params.page ?? 1));
        qs.set('pageSize', String(params.pageSize ?? 20));
        if (typeof params.isActive === 'boolean') {
            qs.set('isActive', String(params.isActive));
        }
        return apiFetch<TariffPlanListResponse>(
            `/api/admin/tariff-plans?${qs.toString()}`,
            {
                method: 'GET',
                auth: true,
                cache: 'no-store',
            }
        );
    },

    createTariffPlan: (payload: CreateTariffPlanRequest) =>
        apiFetch<TariffPlanResponse>('/api/admin/tariff-plans', {
            method: 'POST',
            auth: true,
            body: JSON.stringify(payload),
        }),

    updateTariffPlan: (id: string, payload: UpdateTariffPlanRequest) =>
        apiFetch<TariffPlanResponse>(`/api/admin/tariff-plans/${id}`, {
            method: 'PUT',
            auth: true,
            body: JSON.stringify(payload),
        }),

    deleteTariffPlan: (id: string) =>
        apiFetch<void>(`/api/admin/tariff-plans/${id}`, {
            method: 'DELETE',
            auth: true,
        }),

    // === Activity Logs ===
    getLogsPage: (params: ActivityLogQueryParams) =>
        apiFetch<ActivityLogPageResponse>(
            `/api/admin/logs${buildLogsQueryString(params)}`,
            {
                method: 'GET',
                auth: true,
                cache: 'no-store',
            }
        ),

    exportLogsCsv: (params: ActivityLogQueryParams) =>
        downloadAuthorizedFile(
            `/api/admin/logs/export/csv${buildLogsQueryString(params)}`,
            'activity-logs.csv'
        ),

    exportLogsPdf: (params: ActivityLogQueryParams) =>
        downloadAuthorizedFile(
            `/api/admin/logs/export/pdf${buildLogsQueryString(params)}`,
            'activity-logs.pdf'
        ),
};