'use client';

import React from 'react';
import {
    closestCenter,
    DndContext,
    KeyboardSensor,
    PointerSensor,
    useSensor,
    useSensors,
    type DragEndEvent,
} from '@dnd-kit/core';
import {
    arrayMove,
    SortableContext,
    sortableKeyboardCoordinates,
    useSortable,
    verticalListSortingStrategy,
} from '@dnd-kit/sortable';
import { CSS } from '@dnd-kit/utilities';
import type { ResumeBlockKey } from '@/lib/api/types';

const BLOCK_TITLES: Record<ResumeBlockKey, string> = {
    personalInfo: 'Про себе (Summary)',
    experience: 'Досвід роботи',
    education: 'Освіта',
    skills: 'Навички',
};

function SortableBlockRow({ id }: { id: ResumeBlockKey }) {
    const {
        attributes,
        listeners,
        setNodeRef,
        transform,
        transition,
        isDragging,
    } = useSortable({ id });

    const style: React.CSSProperties = {
        transform: CSS.Transform.toString(transform),
        transition,
    };

    return (
        <div
            ref={setNodeRef}
            style={style}
            className={`flex items-center justify-between rounded-md border px-3 py-2 text-sm bg-surface ${isDragging ? 'border-primary shadow-md z-10 opacity-90' : 'border-border'
                }`}
        >
            <span className="font-medium text-text">{BLOCK_TITLES[id]}</span>
            <button
                type="button"
                aria-label={`Перемістити блок ${BLOCK_TITLES[id]}`}
                className="cursor-grab active:cursor-grabbing rounded p-1 text-text-muted hover:bg-surface-muted hover:text-text"
                {...attributes}
                {...listeners}
            >
                ⋮⋮
            </button>
        </div>
    );
}

export interface SortableBlocksManagerProps {
    blocksOrder: ResumeBlockKey[];
    onChange: (nextOrder: ResumeBlockKey[]) => void;
}

export function SortableBlocksManager({
    blocksOrder,
    onChange,
}: SortableBlocksManagerProps) {
    const sensors = useSensors(
        useSensor(PointerSensor, {
            activationConstraint: { distance: 4 },
        }),
        useSensor(KeyboardSensor, {
            coordinateGetter: sortableKeyboardCoordinates,
        })
    );

    const handleDragEnd = (event: DragEndEvent) => {
        const { active, over } = event;
        if (!over || active.id === over.id) return;

        const oldIndex = blocksOrder.indexOf(active.id as ResumeBlockKey);
        const newIndex = blocksOrder.indexOf(over.id as ResumeBlockKey);
        if (oldIndex === -1 || newIndex === -1) return;

        onChange(arrayMove(blocksOrder, oldIndex, newIndex));
    };

    return (
        <DndContext
            sensors={sensors}
            collisionDetection={closestCenter}
            onDragEnd={handleDragEnd}
        >
            <SortableContext items={blocksOrder} strategy={verticalListSortingStrategy}>
                <div className="flex flex-col gap-2" aria-label="Порядок секцій резюме">
                    {blocksOrder.map((blockId) => (
                        <SortableBlockRow key={blockId} id={blockId} />
                    ))}
                </div>
            </SortableContext>
        </DndContext>
    );
}