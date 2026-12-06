import type { Meta, StoryObj } from '@storybook/nextjs-vite';
import { Skeleton } from './Skeleton';

const meta: Meta<typeof Skeleton> = {
    title: 'UI/Skeleton',
    component: Skeleton,
};
export default meta;

export const CardPlaceholder: StoryObj<typeof Skeleton> = {
    render: () => (
        <div className="flex items-center gap-4 max-w-md p-4 border border-border rounded-lg">
            <Skeleton variant="circular" className="h-12 w-12 shrink-0" />
            <div className="flex-1">
                <Skeleton variant="text" lines={3} />
            </div>
        </div>
    ),
};