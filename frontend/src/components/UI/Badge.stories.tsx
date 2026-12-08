import type { Meta, StoryObj } from '@storybook/nextjs-vite';
import { Badge } from './Badge';

const meta: Meta<typeof Badge> = {
    title: 'UI/Badge',
    component: Badge,
};
export default meta;

export const Variants: StoryObj<typeof Badge> = {
    render: () => (
        <div className="flex flex-wrap gap-2">
            <Badge variant="neutral">Draft</Badge>
            <Badge variant="primary">Pro Template</Badge>
            <Badge variant="success" dot>Published</Badge>
            <Badge variant="warning" dot>Expiring</Badge>
            <Badge variant="error">Failed</Badge>
        </div>
    ),
};