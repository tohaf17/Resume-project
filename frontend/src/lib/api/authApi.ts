import { apiFetch } from './client';
import type {
    AdminLoginRequest,
    AdminLoginResponse,
    AdminMagicLoginRequest,
    LogoutRequest,
    TelegramAuthResponse,
    TelegramAuthStatusResponse,
    VerifyTelegramAuthRequest,
    VerifyTelegramAuthResponse,
} from './types';

export const authApi = {
    initTelegramAuth: () =>
        apiFetch<TelegramAuthResponse>('/api/auth/telegram/init', {
            method: 'POST',
        }),

    getTelegramAuthStatus: (requestId: string) =>
        apiFetch<TelegramAuthStatusResponse>(`/api/auth/telegram/${requestId}/status`, {
            method: 'GET',
            cache: 'no-store',
        }),

    verifyTelegramAuth: (payload: VerifyTelegramAuthRequest) =>
        apiFetch<VerifyTelegramAuthResponse>('/api/auth/telegram/verify', {
            method: 'POST',
            body: JSON.stringify(payload),
        }),

    logout: (payload: LogoutRequest) =>
        apiFetch<{ message: string }>('/api/auth/logout', {
            method: 'POST',
            auth: true,
            body: JSON.stringify(payload),
        }),

    adminLogin: (payload: AdminLoginRequest) =>
        apiFetch<AdminLoginResponse>('/api/admin/auth/login', {
            method: 'POST',
            body: JSON.stringify(payload),
        }),

    adminMagicLogin: (payload: AdminMagicLoginRequest) =>
        apiFetch<AdminLoginResponse>('/api/admin/auth/magic-login', {
            method: 'POST',
            body: JSON.stringify(payload),
        }),
};