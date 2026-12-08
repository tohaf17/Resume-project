import { API_BASE_URL, apiFetch } from './client';
import type {
    EnqueueExportResponse,
    ExportJobStatusResponse,
    GuestResumeDraftResponse,
    PhotoCroppingDto,
    PublicResumeResponse,
    PublishResumeResponse,
    ResumeBlockKey,
    ResumeContent,
    ResumeDetailsResponse,
    UpdateResumeRequest,
    UploadResumePhotoResponse,
} from './types';

export function resolveBackendAssetUrl(rawUrl: string | null | undefined): string | null {
    if (!rawUrl) return null;
    if (
        rawUrl.startsWith('http://') ||
        rawUrl.startsWith('https://') ||
        rawUrl.startsWith('blob:') ||
        rawUrl.startsWith('data:')
    ) {
        return rawUrl;
    }
    const normalized = rawUrl.startsWith('/') ? rawUrl : `/${rawUrl}`;
    if (normalized.startsWith('/api/')) {
        return normalized;
    }
    return `${API_BASE_URL}${normalized}`;
}

function toGuestPayload(content: ResumeContent) {
    return {
        content: {
            personalInfo: {
                fullName: content.personalInfo.fullName.trim() || 'Чернетка резюме',
                jobTitle: content.personalInfo.jobTitle || null,
                email: content.personalInfo.email.trim() || null,
                phone: content.personalInfo.phone || null,
                location: content.personalInfo.location || null,
                summary: content.personalInfo.summary || null,
            },
            experience: content.experience.map((item) => ({
                company: item.company.trim() || 'Компанія',
                position: item.position.trim() || 'Посада',
                startDate: item.startDate || null,
                endDate: item.isCurrent ? null : item.endDate || null,
                isCurrent: item.isCurrent,
                description: item.description || null,
            })),
            education: content.education.map((item) => ({
                institution: item.institution.trim() || 'Навчальний заклад',
                degree: item.degree || null,
                fieldOfStudy: item.fieldOfStudy || null,
                startDate: item.startDate || null,
                endDate: item.endDate || null,
            })),
            skills: (content.skills ?? []).map((item) => item.trim()).filter(Boolean),
        },
    };
}

export interface GuestPdfExportOptions {
    colorScheme?: string | null;
    fontFamily?: string | null;
    language?: string | null;
    blocksOrder?: string[];
    photoUrl?: string | null;
}

async function resolvePhotoDataUrl(photoUrl?: string | null): Promise<string | null> {
    if (!photoUrl) return null;
    if (photoUrl.startsWith('data:image/')) return photoUrl;

    if (photoUrl.startsWith('blob:')) {
        try {
            const res = await fetch(photoUrl);
            const blob = await res.blob();
            return await new Promise<string | null>((resolve) => {
                const reader = new FileReader();
                reader.onloadend = () =>
                    resolve(typeof reader.result === 'string' ? reader.result : null);
                reader.onerror = () => resolve(null);
                reader.readAsDataURL(blob);
            });
        } catch {
            return null;
        }
    }

    return null;
}

export const resumeEditorApi = {
    // === Authenticated User endpoints ===
    getResumeById: (id: string) =>
        apiFetch<ResumeDetailsResponse>(`/api/resumes/${id}`, {
            method: 'GET',
            auth: true,
            cache: 'no-store',
        }),

    autosaveResume: (id: string, content: ResumeContent) =>
        apiFetch<void>(`/api/resumes/${id}/autosave`, {
            method: 'PATCH',
            auth: true,
            body: JSON.stringify({ content }),
        }),

    updateResume: (id: string, payload: UpdateResumeRequest) =>
        apiFetch<ResumeDetailsResponse>(`/api/resumes/${id}`, {
            method: 'PUT',
            auth: true,
            body: JSON.stringify(payload),
        }),

    updateColor: (id: string, colorScheme: string) =>
        apiFetch<ResumeDetailsResponse>(`/api/resumes/${id}/customization/color`, {
            method: 'PATCH',
            auth: true,
            body: JSON.stringify({ colorScheme }),
        }),

    updateFont: (id: string, fontFamily: string) =>
        apiFetch<ResumeDetailsResponse>(`/api/resumes/${id}/customization/font`, {
            method: 'PATCH',
            auth: true,
            body: JSON.stringify({ fontFamily }),
        }),

    updateBlocksOrder: (id: string, blocksOrder: ResumeBlockKey[]) =>
        apiFetch<ResumeDetailsResponse>(`/api/resumes/${id}/customization/blocks-order`, {
            method: 'PATCH',
            auth: true,
            body: JSON.stringify({ blocksOrder }),
        }),

    updateLanguage: (id: string, language: string) =>
        apiFetch<ResumeDetailsResponse>(`/api/resumes/${id}/customization/language`, {
            method: 'PATCH',
            auth: true,
            body: JSON.stringify({ language }),
        }),

    uploadPhoto: (id: string, file: File, crop: PhotoCroppingDto) => {
        const formData = new FormData();
        formData.append('file', file);
        formData.append('x', String(crop.x));
        formData.append('y', String(crop.y));
        formData.append('width', String(crop.width));
        formData.append('height', String(crop.height));
        formData.append('zoom', String(crop.zoom));
        formData.append('cropping', JSON.stringify(crop));

        return apiFetch<UploadResumePhotoResponse>(`/api/resumes/${id}/photo`, {
            method: 'POST',
            auth: true,
            body: formData,
        });
    },

    publishResume: (id: string) =>
        apiFetch<PublishResumeResponse>(`/api/resumes/${id}/publish`, {
            method: 'POST',
            auth: true,
        }),

    enqueueExport: (id: string, format: 'pdf' | 'docx') =>
        apiFetch<EnqueueExportResponse>(`/api/resumes/${id}/export/${format}`, {
            method: 'POST',
            auth: true,
        }),

    getExportStatus: (id: string, jobId: string) =>
        apiFetch<ExportJobStatusResponse>(`/api/resumes/${id}/export/${jobId}/status`, {
            method: 'GET',
            auth: true,
            cache: 'no-store',
        }),

    // === Guest endpoints ===
    updateGuestResume: (id: string, content: ResumeContent) =>
        apiFetch<GuestResumeDraftResponse>(`/api/guest/resumes/${id}`, {
            method: 'PUT',
            credentials: 'include',
            body: JSON.stringify(toGuestPayload(content)),
        }),

    downloadGuestPdf: async (
        id: string,
        options?: GuestPdfExportOptions
    ): Promise<Blob> => {
        const photoDataUrl = await resolvePhotoDataUrl(options?.photoUrl);

        const response = await fetch(`${API_BASE_URL}/api/guest/resumes/${id}/export/pdf`, {
            method: 'POST',
            credentials: 'include',
            headers: {
                'Content-Type': 'application/json',
            },
            body: JSON.stringify({
                colorScheme: options?.colorScheme ?? null,
                fontFamily: options?.fontFamily ?? null,
                language: options?.language ?? null,
                blocksOrder: options?.blocksOrder ?? null,
                photoDataUrl,
            }),
        });

        if (!response.ok) {
            let message = `Не вдалося сформувати PDF (${response.status})`;
            try {
                const data = await response.json();
                if (data?.message) message = data.message;
            } catch {
                // ignore parse error
            }
            throw new Error(message);
        }

        return response.blob();
    },
};

// === SSR Public Resume Viewer (US6E11) ===
export async function fetchPublicResumeServer(
    slug: string
): Promise<{ status: 'ok'; data: PublicResumeResponse } | { status: 'not_found' } | { status: 'error' }> {
    try {
        const response = await fetch(
            `${API_BASE_URL}/api/public/resumes/${encodeURIComponent(slug)}`,
            {
                cache: 'no-store',
            }
        );

        if (response.status === 404) {
            return { status: 'not_found' };
        }

        if (!response.ok) {
            return { status: 'error' };
        }

        const data = (await response.json()) as PublicResumeResponse;
        return { status: 'ok', data };
    } catch {
        return { status: 'error' };
    }
}