import React from 'react';
import type { Meta, StoryObj } from '@storybook/nextjs-vite';
import { ToastBanner, ToastProvider, useToast } from './Toast';
import { Button } from './Button';

const meta: Meta<typeof ToastBanner> = {
    title: 'UI/Toast',
    component: ToastBanner,
};
export default meta;

export const AllVariants: StoryObj<typeof ToastBanner> = {
    render: () => (
        <div className="flex flex-col gap-3 max-w-md">
            <ToastBanner variant="info" title="Автозбереження" description="Зміни синхронізовано." />
            <ToastBanner variant="success" title="Готово" description="DOCX успішно згенеровано." />
            <ToastBanner variant="warning" title="Увага" description="Залишилось 2 дні підписки." />
            <ToastBanner variant="error" title="Помилка мережі" description="Не вдалося зберегти чернетку." />
        </div>
    ),
};

function TriggerDemo() {
    const { pushToast } = useToast();
    return (
        <Button onClick={() => pushToast({ variant: 'success', title: 'Збережено у кабінет' })}>
            Показати Toast
        </Button>
    );
}

export const InteractiveProvider: StoryObj<typeof ToastBanner> = {
    render: () => (
        <ToastProvider>
            <TriggerDemo />
        </ToastProvider>
    ),
};