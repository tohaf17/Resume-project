import React from 'react';
import Link from 'next/link';

export function PublicFooter() {
    return (
        <footer className="border-t border-border bg-surface-muted/40">
            <div className="mx-auto max-w-7xl px-4 py-10 sm:px-6 lg:px-8">
                <div className="flex flex-col gap-6 sm:flex-row sm:items-center sm:justify-between">
                    <div>
                        <p className="text-sm font-semibold text-text">Resume Builder</p>
                        <p className="mt-1 text-xs text-text-muted">
                            Швидке створення та експорт резюме у PDF і DOCX без зайвих налаштувань.
                        </p>
                    </div>

                    <nav aria-label="Навігація футера" className="flex flex-wrap gap-x-6 gap-y-2 text-sm text-text-muted">
                        <Link href="/templates" className="hover:text-text">
                            Шаблони
                        </Link>
                        <Link href="/pricing" className="hover:text-text">
                            Тарифи
                        </Link>
                        <Link href="/about" className="hover:text-text">
                            Про сервіс
                        </Link>
                        <Link href="/faq" className="hover:text-text">
                            FAQ
                        </Link>
                        <Link href="/blog" className="hover:text-text">
                            Блог
                        </Link>
                        <Link href="/admin/login" className="hover:text-text">
                            Адмін-вхід
                        </Link>
                    </nav>
                </div>

                <div className="mt-8 border-t border-border pt-6 flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between text-xs text-text-muted">
                    <p>© {new Date().getFullYear()} Resume Builder. Усі права захищено.</p>
                    <p>Підтримка експорту PDF та Microsoft Word (.docx)</p>
                </div>
            </div>
        </footer>
    );
}