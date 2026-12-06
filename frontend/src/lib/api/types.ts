export interface UserDto {
    id: string;
    email?: string | null;
    firstName?: string | null;
    lastName?: string | null;
    username?: string | null;
    telegramId?: number | null;
    role?: string;
    tariffPlan?: string | null;
}

export interface AdminUserDto {
    id: string;
    email: string;
    role: string;
    createdAt?: string;
}

export interface TelegramAuthResponse {
    requestId: string;
    telegramDeepLink: string;
    expiresInSeconds: number;
}

export type TelegramAuthStatus =
    | 'Idle'
    | 'Pending'
    | 'CodeIssued'
    | 'Verified'
    | 'Expired'
    | 'Error'
    | string;

export interface TelegramAuthStatusResponse {
    status: TelegramAuthStatus;
}

export interface VerifyTelegramAuthRequest {
    requestId: string;
    code: string;
}

export interface VerifyTelegramAuthResponse {
    accessToken: string;
    refreshToken: string;
    isNewUser: boolean;
    user: UserDto;
}

export interface RefreshTokenRequest {
    refreshToken: string;
}

export interface RefreshTokenResponse {
    accessToken: string;
    refreshToken: string;
}

export interface LogoutRequest {
    refreshToken: string;
}

export interface AdminLoginRequest {
    email: string;
    password: string;
}

export interface AdminLoginResponse {
    accessToken: string;
    refreshToken: string;
    user: AdminUserDto;
}

export interface ProblemDetailsError {
    title?: string;
    detail?: string;
    status?: number;
    message?: string;
    errors?: Record<string, string[]>;
}

export class ApiError extends Error {
    readonly status: number;
    readonly retryAfterSeconds?: number;
    readonly fieldErrors?: Record<string, string[]>;

    constructor(
        message: string,
        status: number,
        options?: {
            retryAfterSeconds?: number;
            fieldErrors?: Record<string, string[]>;
        }
    ) {
        super(message);
        this.name = 'ApiError';
        this.status = status;
        this.retryAfterSeconds = options?.retryAfterSeconds;
        this.fieldErrors = options?.fieldErrors;
    }
}

export interface LandingPageResponse {
    ctaText: string;
    ctaUrl: string;
    shortDescription: string;
}

export interface StaticPageSummaryResponse {
    slug: string;
    title: string;
    updatedAt: string;
}

export interface StaticPageDetailsResponse {
    slug: string;
    title: string;
    content: string;
    updatedAt: string;
}

export interface TemplateSummaryResponse {
    id: string;
    name: string;
    slug: string;
    category: string;
    previewImageUrl: string;
    previewUrl?: string;
    isPremium: boolean;
}

export interface TemplateDetailsResponse extends TemplateSummaryResponse {
    description: string;
    structureSchemaJson: string;
}

export interface TariffFeatureResponse {
    id: string;
    code: string;
    name: string;
}

export interface TariffPlanResponse {
    id: string;
    name: string;
    price: number;
    currency: string;
    durationDays: number;
    isActive: boolean;
    features: TariffFeatureResponse[];
    rowVersion: string;
}

export interface CreateGuestResumeRequest {
    templateId: string;
}

export interface CreateGuestResumeResponse {
    id: string;
    templateId: string;
    expiresAt: string;
}

export interface ClaimDraftRequest {
    draftId: string;
    guestSessionId?: string | null;
}

export interface ClaimDraftResponse {
    resumeId: string;
    claimed: boolean;
}