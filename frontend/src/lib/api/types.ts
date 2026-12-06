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