import type { Meta, StoryObj } from '@storybook/nextjs-vite';
import { EmptyState } from './EmptyState';
import { Button } from './Button';

const meta: Meta<typeof EmptyState> = {
    title: 'UI/EmptyState',
    component: EmptyState,
    args: {
        title: 'Поки що порожньо',
        description: 'Оберіть безкоштовний шаблон, щоб створити перше резюме без реєстрації.',
        action: <Button>Обрати шаблон</Button>,
    },
};
export default meta;
export const Default: StoryObj<typeof EmptyState> = {};