import { NextRequest, NextResponse } from 'next/server';
import { SERVER_API_BASE_URL } from '@/lib/api/client';

export const dynamic = 'force-dynamic';

const FORWARDED_REQUEST_HEADERS = [
    'authorization',
    'cookie',
    'content-type',
    'accept',
    'idempotency-key',
    'stripe-signature',
    'x-deletion-status-token',
];

const FORWARDED_RESPONSE_HEADERS = [
    'content-type',
    'content-disposition',
    'location',
    'retry-after',
    'cache-control',
];

async function proxyRequest(
    request: NextRequest,
    context: { params: Promise<{ path: string[] }> }
): Promise<NextResponse> {
    const { path } = await context.params;
    const targetUrl = `${SERVER_API_BASE_URL}/api/${path.join('/')}${request.nextUrl.search}`;

    const headers = new Headers();
    for (const headerName of FORWARDED_REQUEST_HEADERS) {
        const value = request.headers.get(headerName);
        if (value) {
            headers.set(headerName, value);
        }
    }

    const method = request.method.toUpperCase();
    const hasBody = method !== 'GET' && method !== 'HEAD';
    const body = hasBody ? await request.arrayBuffer() : undefined;

    try {
        const upstream = await fetch(targetUrl, {
            method,
            headers,
            body: body && body.byteLength > 0 ? body : undefined,
            redirect: 'manual',
            cache: 'no-store',
        });

        const responseHeaders = new Headers();
        for (const headerName of FORWARDED_RESPONSE_HEADERS) {
            const value = upstream.headers.get(headerName);
            if (value) {
                responseHeaders.set(headerName, value);
            }
        }

        const getSetCookie = (upstream.headers as unknown as { getSetCookie?: () => string[] }).getSetCookie;
        if (typeof getSetCookie === 'function') {
            for (const cookie of getSetCookie.call(upstream.headers)) {
                responseHeaders.append('set-cookie', cookie);
            }
        } else {
            const singleCookie = upstream.headers.get('set-cookie');
            if (singleCookie) {
                responseHeaders.append('set-cookie', singleCookie);
            }
        }

        if (upstream.status === 204 || upstream.status === 304) {
            return new NextResponse(null, { status: upstream.status, headers: responseHeaders });
        }

        const payload = await upstream.arrayBuffer();
        return new NextResponse(payload, {
            status: upstream.status,
            headers: responseHeaders,
        });
    } catch {
        return NextResponse.json(
            { message: 'Сервер API тимчасово недоступний.' },
            { status: 502 }
        );
    }
}

export async function GET(request: NextRequest, context: { params: Promise<{ path: string[] }> }) {
    return proxyRequest(request, context);
}

export async function POST(request: NextRequest, context: { params: Promise<{ path: string[] }> }) {
    return proxyRequest(request, context);
}

export async function PUT(request: NextRequest, context: { params: Promise<{ path: string[] }> }) {
    return proxyRequest(request, context);
}

export async function PATCH(request: NextRequest, context: { params: Promise<{ path: string[] }> }) {
    return proxyRequest(request, context);
}

export async function DELETE(request: NextRequest, context: { params: Promise<{ path: string[] }> }) {
    return proxyRequest(request, context);
}

export async function HEAD(request: NextRequest, context: { params: Promise<{ path: string[] }> }) {
    return proxyRequest(request, context);
}

export async function OPTIONS(request: NextRequest, context: { params: Promise<{ path: string[] }> }) {
    return proxyRequest(request, context);
}
