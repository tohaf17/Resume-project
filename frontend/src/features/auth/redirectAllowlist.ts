const ALLOWED_PREFIXES = [
    '/dashboard',
    '/editor',
    '/templates',
    '/pricing',
    '/account',
    '/admin',
];

export function resolveSafeReturnPath(
    rawReturnUrl: string | null | undefined,
    fallback = '/dashboard'
): string {
    if (!rawReturnUrl) return fallback;

    const trimmed = rawReturnUrl.trim();
    if (!trimmed.startsWith('/') || trimmed.startsWith('//') || trimmed.includes('\\')) {
        return fallback;
    }

    const pathname = trimmed.split('?')[0].split('#')[0];
    const isAllowed = ALLOWED_PREFIXES.some(
        (prefix) => pathname === prefix || pathname.startsWith(`${prefix}/`)
    );

    return isAllowed ? trimmed : fallback;
}