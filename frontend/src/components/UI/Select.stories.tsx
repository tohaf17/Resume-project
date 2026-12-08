import type { Meta, StoryObj } from '@storybook/nextjs-vite';
import { Select } from './Select';

const meta: Meta<typeof Select> = {
    title: 'UI/Select',
    component: Select,
    args: {
        label: 'Мова резюме',
        options: [
            { value: 'uk', label: 'Українська' },
            { value: 'en', label: 'English' },
            { value: 'pl', label: 'Polski' },
        ],
    },
};
export default meta;
type Story = StoryObj<typeof Select>;

export const Default: Story = {};
export const WithError: Story = { args: { error: 'Оберіть мову зі списку' } };
export const Disabled: Story = { args: { disabled: true } };