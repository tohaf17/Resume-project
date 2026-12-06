import { apiFetch } from '@/lib/api/client';
import type { ClaimDraftRequest, ClaimDraftResponse } from '@/lib/api/types';

export const GUEST_DRAFT_STORAGE_KEY = 'rm_guest_draft';

export interface StoredGuestDraft {
    resumeId: string;
    templateId: string;
    expiresAt: string;
}

export function saveGuestDraftMeta(draft: StoredGuestDraft): void {
    if (typeof window === 'undefined') return;
    localStorage.setItem(GUEST_DRAFT_STORAGE_KEY, JSON.stringify(draft));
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

export function clearStoredGuestDraft(): void {
    if (typeof window === 'undefined') return;
    localStorage.removeItem(GUEST_DRAFT_STORAGE_KEY);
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
        const payload: ClaimDraftRequest = { draftId: draft.resumeId };
        const result = await apiFetch<ClaimDraftResponse>('/api/resumes/claim-draft', {
            method: 'POST',
            auth: true,
            credentials: 'include',
            body: JSON.stringify(payload),
        });

        if (result?.claimed) {
            clearStoredGuestDraft();
        }
        return {
            claimedResumeId: result?.resumeId ?? draft.resumeId,
            failed: false,
        };
    } catch {
        return { failed: true };
    }
}