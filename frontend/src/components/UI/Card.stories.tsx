import type { Meta, StoryObj } from '@storybook/nextjs-vite';
import { Card, CardContent, CardDescription, CardFooter, CardHeader, CardTitle } from './Card';
import { Badge } from './Badge';
import { Button } from './Button';

const meta: Meta<typeof Card> = {
    title: 'UI/Card',
    component: Card,
};
export default meta;

export const ResumeCard: StoryObj<typeof Card> = {
    render: () => (
        <Card interactive className="max-w-sm">
            <CardHeader>
                <div className="flex items-center justify-between">
                    <CardTitle>Senior Frontend Engineer</CardTitle>
                    <Badge variant="success" dot>Опубліковано</Badge>
                </div>
                <CardDescription>Оновлено сьогодні о 11:15</CardDescription>
            </CardHeader>
            <CardContent>Шаблон: Modern Minimal • Мова: UK</CardContent>
            <CardFooter>
                <Button size="sm" variant="outline">Переглянути</Button>
                <Button size="sm">Редагувати</Button>
            </CardFooter>
        </Card>
    ),
};