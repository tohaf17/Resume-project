import '../src/app/globals.css';
import { useEffect } from 'react';
import type { Preview } from '@storybook/nextjs-vite';

const preview: Preview = {
    globalTypes: {
        theme: {
            description: 'Кольорова тема Design System',
            toolbar: {
                title: 'Theme',
                icon: 'mirror',
                items: [
                    { value: 'light', title: 'Light' },
                    { value: 'dark', title: 'Dark' },
                ],
                dynamicTitle: true,
            },
        },
    },
    initialGlobals: {
        theme: 'light',
    },
    parameters: {
        viewport: {
            options: {
                mobile: {
                    name: 'Mobile (375px)',
                    styles: { width: '375px', height: '812px' },
                },
                tablet: {
                    name: 'Tablet (768px)',
                    styles: { width: '768px', height: '1024px' },
                },
                desktop: {
                    name: 'Desktop (1440px)',
                    styles: { width: '1440px', height: '900px' },
                },
            },
        },
        controls: {
            matchers: {
                color: /(background|color)$/i,
                date: /Date$/i,
            },
        },
    },
    decorators: [
        (Story, context) => {
            const theme = context.globals.theme ?? 'light';

            useEffect(() => {
                const root = document.documentElement;
                root.setAttribute('data-theme', theme);
                root.classList.toggle('dark', theme === 'dark');
            }, [theme]);

            return (
                <div className="min-h-[120px] bg-surface text-text p-4">
                    <Story />
                </div>
            );
        },
    ],
};

export default preview;