import type { Meta, StoryObj } from '@storybook/nextjs-vite';
import { Input } from './Input';

const meta: Meta<typeof Input> = {
    title: 'UI/Input',
    component: Input,
    args: { label: 'Посада (Job Title)', placeholder: 'Frontend Developer' },
};
export default meta;
type Story = StoryObj<typeof Input>;

export const Default: Story = { args: { hint: 'Вкажіть бажану посаду в резюме' } };
export const WithError: Story = { args: { error: 'Це поле є обов’язковим', defaultValue: '' } };
export const Disabled: Story = { args: { disabled: true, defaultValue: 'Недоступно для редагування' } };