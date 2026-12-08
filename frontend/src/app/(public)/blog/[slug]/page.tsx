import { notFound } from 'next/navigation';

export const dynamic = 'force-dynamic';

export default async function BlogArticlePage({
    params,
}: {
    params: Promise<{ slug: string }>;
}) {
    const { slug } = await params;
    if (!slug) notFound();

    // Поки бекенд-ендпоінт /api/articles ще в розробці, неіснуючий slug віддає 404 (AC3 US2E11)
    notFound();
}