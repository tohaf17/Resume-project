import React from 'react';
import { ResumeEditorWorkspace } from '@/features/resume-editor/ResumeEditorWorkspace';

export default async function UserEditorPage({
    params,
}: {
    params: Promise<{ id: string }>;
}) {
    const { id } = await params;
    return <ResumeEditorWorkspace resumeId={id} initialMode="User" />;
}