import type { Meta, StoryObj } from '@storybook/nextjs-vite';
import { PricingPlans } from './PricingPlans';

const meta = {
    title: 'Pages/PricingPlans',
    component: PricingPlans,
    parameters: { layout: 'padded' },
} satisfies Meta<typeof PricingPlans>;

export default meta;
type Story = StoryObj<typeof meta>;

const feature = (id: string, name: string) => ({ id, code: id, name });

export const FreeAndPro: Story = {
    args: {
        plans: [
            {
                id: 'free',
                name: 'Free',
                price: 0,
                currency: 'UAH',
                durationDays: 0,
                isActive: true,
                features: [feature('basic-editor', 'Редактор резюме')],
                rowVersion: '1',
            },
            {
                id: 'pro',
                name: 'Pro',
                price: 199,
                currency: 'UAH',
                durationDays: 30,
                isActive: true,
                features: [feature('docx', 'Експорт DOCX')],
                rowVersion: '1',
            },
        ],
    },
};

export const Empty: Story = { args: { plans: [] } };
