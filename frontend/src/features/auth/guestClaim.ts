import { apiFetch } from '@/lib/api/client';

export const GUEST_DRAFT_STORAGE_KEY = 'rm_guest_draft';

export interface StoredGuestDraft {
    resumeId: string;
    claimToken?: string;
    expiresAt?: string;
}

export function getStoredGuestDraft(): StoredGuestDraft | null {
    if (typeof window === 'undefined') return null;

    const raw = localStorage.getItem(GUEST_DRAFT_STORAGE_KEY);
    if (!raw) return null;

    try {
        const parsed = JSON.parse(raw) as StoredGuestDraft;
        if (parsed.expiresAt && Date.parse(parsed.expiresAt) < Date.now()) {
            localStorage.removeItem(GUEST_DRAFT_STORAGE_KEY);
            return null;
        }
        return parsed.resumeId ? parsed : null;
    } catch {
        return null;
    }
}

export async function claimGuestDraftIfExists(): Promise<{
    claimedResumeId?: string;
    failed: boolean;
}> {
    const draft = getStoredGuestDraft();
    if (!draft) {
        return { failed: false };
    }

    try {
        const result = await apiFetch<{ resumeId?: string }>('/api/guest/resumes/claim', {
            method: 'POST',
            auth: true,
            body: JSON.stringify({
                guestResumeId: draft.resumeId,
                claimToken: draft.claimToken,
            }),
        });

        localStorage.removeItem(GUEST_DRAFT_STORAGE_KEY);
        return { claimedResumeId: result?.resumeId ?? draft.resumeId, failed: false };
    } catch {
        return { failed: true };
    }
}