import { apiFetch } from './client';
import type {
    AccountDeletionStatusResponse,
    CheckoutResponse,
    CreateCheckoutRequest,
    CreateResumeRequest,
    CreateResumeResponse,
    DeleteAccountRequest,
    PaymentHistoryResponse,
    PaymentStatusResponse,
    ResumeDetailsResponse,
    ResumeListItemResponse,
    ResumeVersionItemResponse,
    SubscriptionResponse,
    TariffPlanResponse,
    TemplateSummaryResponse,
    UpdateAccountProfileRequest,
    UserDto,
} from './types';

export const dashboardApi = {
    // === Resumes ===
    getResumes: () =>
        apiFetch<ResumeListItemResponse[]>('/api/resumes', {
            method: 'GET',
            auth: true,
            cache: 'no-store',
        }),

    createResume: (payload: CreateResumeRequest) =>
        apiFetch<CreateResumeResponse>('/api/resumes', {
            method: 'POST',
            auth: true,
            body: JSON.stringify(payload),
        }),

    deleteResume: (id: string) =>
        apiFetch<void>(`/api/resumes/${id}`, {
            method: 'DELETE',
            auth: true,
        }),

    getResumeVersions: (id: string) =>
        apiFetch<ResumeVersionItemResponse[]>(`/api/resumes/${id}/versions`, {
            method: 'GET',
            auth: true,
            cache: 'no-store',
        }),

    restoreResumeVersion: (id: string, versionNumber: number) =>
        apiFetch<ResumeDetailsResponse>(
            `/api/resumes/${id}/versions/${versionNumber}/restore`,
            {
                method: 'POST',
                auth: true,
            }
        ),

    getTemplatesCatalog: () =>
        apiFetch<TemplateSummaryResponse[]>('/api/templates', {
            method: 'GET',
        }),

    // === Subscription & Billing ===
    getSubscription: () =>
        apiFetch<SubscriptionResponse>('/api/account/subscription', {
            method: 'GET',
            auth: true,
            cache: 'no-store',
        }),

    getPaymentsHistory: (page = 1, pageSize = 10) =>
        apiFetch<PaymentHistoryResponse>(
            `/api/account/payments?page=${page}&pageSize=${pageSize}`,
            {
                method: 'GET',
                auth: true,
                cache: 'no-store',
            }
        ),

    getTariffPlans: () =>
        apiFetch<TariffPlanResponse[]>('/api/tariff-plans', {
            method: 'GET',
        }),

    createCheckout: (payload: CreateCheckoutRequest, idempotencyKey: string) =>
        apiFetch<CheckoutResponse>('/api/payments/checkout', {
            method: 'POST',
            auth: true,
            headers: {
                'Idempotency-Key': idempotencyKey,
            },
            body: JSON.stringify(payload),
        }),

    getPaymentStatus: (paymentId: string) =>
        apiFetch<PaymentStatusResponse>(`/api/payments/${paymentId}/status`, {
            method: 'GET',
            auth: true,
            cache: 'no-store',
        }),

    // === Account & Deletion ===
    getProfile: () =>
        apiFetch<UserDto>('/api/account/profile', {
            method: 'GET',
            auth: true,
            cache: 'no-store',
        }),

    updateProfile: (payload: UpdateAccountProfileRequest) =>
        apiFetch<UserDto>('/api/account/profile', {
            method: 'PUT',
            auth: true,
            body: JSON.stringify(payload),
        }),

    deleteAccount: (payload: DeleteAccountRequest) =>
        apiFetch<AccountDeletionStatusResponse>('/api/account', {
            method: 'DELETE',
            auth: true,
            body: JSON.stringify(payload),
        }),

    getAccountDeletionStatus: (requestId: string, statusAccessToken?: string | null) =>
        apiFetch<AccountDeletionStatusResponse>(
            `/api/account/deletion-status/${requestId}`,
            {
                method: 'GET',
                cache: 'no-store',
                headers: statusAccessToken
                    ? { 'X-Deletion-Status-Token': statusAccessToken }
                    : undefined,
            }
        ),
};