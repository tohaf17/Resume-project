import React, { useState } from 'react';
import type { Meta, StoryObj } from '@storybook/nextjs-vite';
import { FileUpload } from './FileUpload';

const meta: Meta<typeof FileUpload> = {
    title: 'UI/FileUpload',
    component: FileUpload,
};
export default meta;

function FileUploadDemo() {
    const [file, setFile] = useState<File | null>(null);
    return (
        <div className="max-w-md">
            <FileUpload
                label="Фото профілю"
                fileName={file?.name ?? null}
                onFileSelect={setFile}
                onClear={() => setFile(null)}
            />
        </div>
    );
}

export const Interactive: StoryObj<typeof FileUpload> = {
    render: () => <FileUploadDemo />,
};