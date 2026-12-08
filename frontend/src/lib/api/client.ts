import { useAuthStore } from '@/features/auth/authStore';
import { ApiError, type ProblemDetailsError, type RefreshTokenResponse } from './types';

const RAW_SERVER_API_URL =
    (typeof window === 'undefined' ? process.env.BACKEND_URL : undefined) ||
    process.env.NEXT_PUBLIC_API_URL ||
    'http://localhost:5210';

export const SERVER_API_BASE_URL = RAW_SERVER_API_URL.trim().replace(/\/$/, '');

export const API_BASE_URL =
    typeof window === 'undefined' ? SERVER_API_BASE_URL : '';

let refreshInFlight: Promise<string | null> | null = null;

function parseRetryAfter(response: Response): number | undefined {
    const header = response.headers.get('Retry-After');
    if (!header) return response.status === 429 ? 60 : undefined;

    const seconds = Number(header);
    if (!Number.isNaN(seconds) && seconds > 0) {
        return Math.ceil(seconds);
    }

    const targetDate = Date.parse(header);
    if (!Number.isNaN(targetDate)) {
        const diff = Math.ceil((targetDate - Date.now()) / 1000);
        return diff > 0 ? diff : 60;
    }

    return 60;
}

async function parseErrorMessage(response: Response): Promise<{
    message: string;
    fieldErrors?: Record<string, string[]>;
}> {
    try {
        const data = (await response.json()) as ProblemDetailsError;
        const message =
            data.message ||
            data.detail ||
            data.title ||
            `Помилка сервера (${response.status})`;
        return { message, fieldErrors: data.errors };
    } catch {
        return { message: `Помилка запиту (${response.status})` };
    }
}

export async function refreshAccessTokenSingleFlight(): Promise<string | null> {
    if (refreshInFlight) {
        return refreshInFlight;
    }

    refreshInFlight = (async () => {
        const store = useAuthStore.getState();
        if (!store.refreshToken) {
            store.clearSession();
            return null;
        }

        try {
            const response = await fetch(`${API_BASE_URL}/api/auth/refresh`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ refreshToken: store.refreshToken }),
            });

            if (!response.ok) {
                store.clearSession();
                return null;
            }

            const data = (await response.json()) as RefreshTokenResponse;
            store.updateTokens(data.accessToken, data.refreshToken);
            return data.accessToken;
        } catch {
            return null;
        } finally {
            refreshInFlight = null;
        }
    })();

    return refreshInFlight;
}

export interface ApiFetchOptions extends RequestInit {
    auth?: boolean;
    _retried?: boolean;
}

export async function apiFetch<T>(
    path: string,
    options: ApiFetchOptions = {}
): Promise<T> {
    const { auth = false, _retried = false, headers, body, credentials, ...rest } = options;
    const store = useAuthStore.getState();

    const requestHeaders = new Headers(headers);
    if (body && !(body instanceof FormData) && !requestHeaders.has('Content-Type')) {
        requestHeaders.set('Content-Type', 'application/json');
    }

    if (auth) {
        let token = store.accessToken;
        if (!token && store.refreshToken) {
            token = await refreshAccessTokenSingleFlight();
        }
        if (token) {
            requestHeaders.set('Authorization', `Bearer ${token}`);
        }
    }

    const response = await fetch(`${API_BASE_URL}${path}`, {
        ...rest,
        credentials: credentials ?? 'include',
        headers: requestHeaders,
        body,
    });

    if (response.status === 401 && auth && !_retried) {
        const newAccessToken = await refreshAccessTokenSingleFlight();
        if (newAccessToken) {
            return apiFetch<T>(path, {
                ...options,
                _retried: true,
            });
        }
    }

    if (!response.ok) {
        const { message, fieldErrors } = await parseErrorMessage(response);
        const retryAfterSeconds =
            response.status === 429 ? parseRetryAfter(response) : undefined;

        throw new ApiError(message, response.status, {
            retryAfterSeconds,
            fieldErrors,
        });
    }

    if (response.status === 204) {
        return undefined as T;
    }

    const text = await response.text();
    return (text ? JSON.parse(text) : undefined) as T;
}