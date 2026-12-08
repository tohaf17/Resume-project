export interface UserDto {
    id: string;
    email?: string | null;
    firstName?: string | null;
    lastName?: string | null;
    phoneNumber?: string | null;
    username?: string | null;
    telegramUsername?: string | null;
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

export interface AdminMagicLoginRequest {
    token: string;
}

export interface UpdateAccountProfileRequest {
    firstName?: string | null;
    lastName?: string | null;
    phoneNumber?: string | null;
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

export type ResumeBlockKey = 'personalInfo' | 'experience' | 'education' | 'skills';

export interface ResumePersonalInfo {
    fullName: string;
    jobTitle: string;
    email: string;
    phone: string;
    location: string;
    summary: string;
}

export interface ResumeExperienceItem {
    id: string;
    company: string;
    position: string;
    startDate: string;
    endDate: string;
    isCurrent: boolean;
    description: string;
}

export interface ResumeEducationItem {
    id: string;
    institution: string;
    degree: string;
    fieldOfStudy: string;
    startDate: string;
    endDate: string;
}

export interface ResumeContent {
    personalInfo: ResumePersonalInfo;
    experience: ResumeExperienceItem[];
    education: ResumeEducationItem[];
    skills: string[];
}

export interface PhotoCroppingDto {
    x: number;
    y: number;
    width: number;
    height: number;
    zoom: number;
}

export interface UploadResumePhotoResponse {
    photoId: string;
    blobUrl: string;
    cropping: PhotoCroppingDto;
}

export interface ResumeDetailsResponse {
    id: string;
    title: string;
    templateId: string;
    status: string;
    content: unknown;
    colorScheme?: string | null;
    fontFamily?: string | null;
    language?: string | null;
    blocksOrder?: string | string[] | null;
    photoUrl?: string | null;
    updatedAt: string;
    savedVersionNumber?: number | null;
}

export interface GuestResumeDraftResponse {
    id: string;
    templateId: string;
    content: unknown;
    updatedAt: string;
    expiresAt: string;
}

export interface UpdateResumeRequest {
    title: string;
    templateId: string;
    content: ResumeContent;
    saveVersion: boolean;
    expectedUpdatedAt?: string | null;
}

export interface PublishResumeResponse {
    slug?: string;
    publicUrl?: string;
    publishedAt?: string;
}

export interface EnqueueExportResponse {
    jobId: string;
    status: string;
}

export interface ExportJobStatusResponse {
    jobId: string;
    format: string;
    status: string;
    downloadUrl?: string | null;
    errorCode?: string | null;
    errorMessage?: string | null;
    createdAt: string;
    completedAt?: string | null;
}

export interface PublicResumeResponse {
    slug: string;
    title: string;
    templateId?: string | null;
    content: unknown;
    colorScheme?: string | null;
    fontFamily?: string | null;
    language?: string | null;
    blocksOrder?: string | string[] | null;
    photoUrl?: string | null;
    publishedAt: string;
}

export interface ResumeListItemResponse {
    id: string;
    title: string;
    status: string;
    updatedAt: string;
}

export interface CreateResumeRequest {
    title: string;
    templateId: string;
}

export interface CreateResumeResponse {
    id: string;
    title: string;
    templateId: string;
    status: string;
    createdAt: string;
}

export interface ResumeVersionItemResponse {
    versionNumber: number;
    createdAt: string;
}

export interface SubscriptionResponse {
    tariffPlan: string;
    status: string;
    expiresAt?: string | null;
    features: string[];
}

export interface CreateCheckoutRequest {
    tariffPlanId: string;
    successUrl?: string;
    cancelUrl?: string;
}

export interface CheckoutResponse {
    paymentId: string;
    status: string;
    paymentUrl?: string | null;
}

export interface PaymentStatusResponse {
    paymentId: string;
    status: string;
    subscriptionStatus?: string | null;
    subscriptionExpiresAt?: string | null;
}

export interface PaymentHistoryItemResponse {
    id: string;
    tariffPlan: string;
    amount: number;
    currency: string;
    status: string;
    createdAt: string;
    paidAt?: string | null;
}

export interface PaymentHistoryResponse {
    items: PaymentHistoryItemResponse[];
    totalCount: number;
    page: number;
    pageSize: number;
}

export interface DeleteAccountRequest {
    confirmationPhrase?: string | null;
}

export interface AccountDeletionStatusResponse {
    requestId: string;
    status: string;
    requestedAt?: string;
    completedAt?: string | null;
    statusAccessToken?: string | null;
}

export interface CreateAdminTemplateRequest {
    name: string;
    slug: string;
    description: string;
    category: string;
    isPremium: boolean;
    rendererKey: string;
}

export interface UpdateAdminTemplateRequest {
    name: string;
    description: string;
    category: string;
    isPremium: boolean;
    isActive: boolean;
    isPublished: boolean;
    rendererKey: string;
    rowVersion: string;
}

export interface AdminTemplateListItemResponse {
    id: string;
    name: string;
    slug: string;
    category: string;
    isPremium: boolean;
    isActive: boolean;
    isPublished: boolean;
    rendererKey: string;
    rendererReady: boolean;
    previewUrl: string;
    updatedAt: string;
    rowVersion: string;
}

export interface AdminTemplateResponse extends AdminTemplateListItemResponse {
    description: string;
    layoutUrl?: string | null;
    structureSchemaJson: string;
    createdAt: string;
}

export interface AdminTemplateListResponse {
    items: AdminTemplateListItemResponse[];
    totalCount: number;
    page: number;
    pageSize: number;
}

export interface CreateTariffPlanRequest {
    name: string;
    price: number;
    currency: string;
    durationDays: number;
    featureIds?: string[];
    isActive: boolean;
}

export interface UpdateTariffPlanRequest {
    name: string;
    price: number;
    currency: string;
    durationDays: number;
    featureIds?: string[];
    isActive: boolean;
    rowVersion: string;
}

export interface TariffPlanListResponse {
    items: TariffPlanResponse[];
    totalCount: number;
    page: number;
    pageSize: number;
}

export interface ActivityLogQueryParams {
    from?: string;
    to?: string;
    eventType?: string;
    page?: number;
    pageSize?: number;
}

export interface ActivityLogItemResponse {
    id: string;
    userId?: string | null;
    actorRole?: string | null;
    eventType: string;
    eventData: Record<string, string | null>;
    createdAt: string;
    correlationId?: string | null;
}

export interface ActivityLogPageResponse {
    items: ActivityLogItemResponse[];
    totalCount: number;
    page: number;
    pageSize: number;
}

export interface AdminDto {
    id: string;
    email?: string;
    role?: string;
}
