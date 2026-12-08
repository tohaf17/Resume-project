import type { Meta, StoryObj } from '@storybook/nextjs-vite';
import { Button } from './Button';

const meta: Meta<typeof Button> = {
    title: 'UI/Button',
    component: Button,
    args: { children: 'Створити резюме', variant: 'primary', size: 'md' },
};
export default meta;
type Story = StoryObj<typeof Button>;

export const Primary: Story = {};
export const Secondary: Story = { args: { variant: 'secondary', children: 'Скасувати' } };
export const Outline: Story = { args: { variant: 'outline', children: 'Переглянути шаблон' } };
export const Danger: Story = { args: { variant: 'danger', children: 'Видалити резюме' } };
export const Loading: Story = { args: { loading: true, children: 'Експорт у DOCX...' } };
export const Disabled: Story = { args: { disabled: true } };
export const MobileViewport: Story = {
    args: { fullWidth: true },
    globals: { viewport: { value: 'mobile' } },
};