import type { Meta, StoryObj } from '@storybook/nextjs-vite';
import { Table } from './Table';
import { Badge } from './Badge';
import { EmptyState } from './EmptyState';

interface Row {
    id: string;
    title: string;
    status: 'Published' | 'Draft';
    updatedAt: string;
}

const sampleData: Row[] = [
    { id: '1', title: 'Fullstack .NET + React', status: 'Published', updatedAt: '2026-12-06' },
    { id: '2', title: 'Product Designer CV', status: 'Draft', updatedAt: '2026-12-05' },
];

const meta: Meta<typeof Table<Row>> = {
    title: 'UI/Table',
    component: Table,
};
export default meta;

export const Default: StoryObj<typeof Table<Row>> = {
    render: () => (
        <Table<Row>
            data={sampleData}
            keyExtractor={(r) => r.id}
            columns={[
                { key: 'title', header: 'Назва резюме' },
                {
                    key: 'status',
                    header: 'Статус',
                    render: (r) => (
                        <Badge variant={r.status === 'Published' ? 'success' : 'neutral'}>
                            {r.status}
                        </Badge>
                    ),
                },
                { key: 'updatedAt', header: 'Оновлено', align: 'right' },
            ]}
        />
    ),
};

export const Loading: StoryObj<typeof Table<Row>> = {
    render: () => (
        <Table<Row>
            loading
            data={[]}
            keyExtractor={(r) => r.id}
            columns={[
                { key: 'title', header: 'Назва' },
                { key: 'status', header: 'Статус' },
            ]}
        />
    ),
};

export const Empty: StoryObj<typeof Table<Row>> = {
    render: () => (
        <Table<Row>
            data={[]}
            keyExtractor={(r) => r.id}
            columns={[{ key: 'title', header: 'Назва' }]}
            emptyState={
                <EmptyState
                    title="Резюме ще немає"
                    description="Створіть перше резюме з каталогу шаблонів."
                />
            }
        />
    ),
};