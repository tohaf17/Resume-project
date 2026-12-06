import React, { useState } from 'react';
import type { Meta, StoryObj } from '@storybook/nextjs-vite';
import { Pagination } from './Pagination';

const meta: Meta<typeof Pagination> = {
    title: 'UI/Pagination',
    component: Pagination,
};
export default meta;

function PaginationDemo() {
    const [page, setPage] = useState(1);
    return <Pagination page={page} totalPages={10} onPageChange={setPage} />;
}

export const Interactive: StoryObj<typeof Pagination> = {
    render: () => <PaginationDemo />,
};