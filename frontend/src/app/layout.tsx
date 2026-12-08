import type { Metadata } from 'next';
import './globals.css';
import { ToastProvider } from '@/components/UI';


export const metadata: Metadata = {
    title: 'Resume Builder',
    description: 'Конструктор професійних резюме',
};

export default function RootLayout({
    children,
}: Readonly<{
    children: React.ReactNode;
}>) {
    return (
        <html lang="uk">
            <body className="min-h-screen bg-surface text-text antialiased">
                <ToastProvider>{children}</ToastProvider>
            </body>
        </html>
    );
}