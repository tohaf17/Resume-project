'use client';

import React, { useId, useRef, useState } from 'react';
import { cn } from '@/lib/cn';

export interface FileUploadProps {
    label?: string;
    hint?: string;
    error?: string;
    accept?: string;
    maxSizeBytes?: number;
    disabled?: boolean;
    loading?: boolean;
    fileName?: string | null;
    onFileSelect: (file: File) => void;
    onClear?: () => void;
}

export function FileUpload({
    label,
    hint = 'PNG або JPG, до 5 МБ',
    error,
    accept = 'image/png,image/jpeg',
    maxSizeBytes = 5 * 1024 * 1024,
    disabled = false,
    loading = false,
    fileName,
    onFileSelect,
    onClear,
}: FileUploadProps) {
    const inputId = useId();
    const inputRef = useRef<HTMLInputElement>(null);
    const [isDragging, setIsDragging] = useState(false);
    const [localError, setLocalError] = useState<string | null>(null);

    const effectiveError = error ?? localError;

    const validateAndSelect = (file: File | undefined) => {
        if (!file) return;
        setLocalError(null);

        if (maxSizeBytes && file.size > maxSizeBytes) {
            const maxMb = Math.round(maxSizeBytes / (1024 * 1024));
            setLocalError(`Файл завеликий. Максимальний розмір — ${maxMb} МБ.`);
            return;
        }

        onFileSelect(file);
    };

    return (
        <div className="flex flex-col gap-1.5 w-full">
            {label && (
                <label htmlFor={inputId} className="text-sm font-medium text-text">
                    {label}
                </label>
            )}

            <div
                role="button"
                tabIndex={disabled ? -1 : 0}
                aria-disabled={disabled || undefined}
                aria-label={label ?? 'Завантажити файл'}
                onClick={() => !disabled && !loading && inputRef.current?.click()}
                onKeyDown={(e) => {
                    if (!disabled && !loading && (e.key === 'Enter' || e.key === ' ')) {
                        e.preventDefault();
                        inputRef.current?.click();
                    }
                }}
                onDragOver={(e) => {
                    e.preventDefault();
                    if (!disabled) setIsDragging(true);
                }}
                onDragLeave={() => setIsDragging(false)}
                onDrop={(e) => {
                    e.preventDefault();
                    setIsDragging(false);
                    if (!disabled && !loading) {
                        validateAndSelect(e.dataTransfer.files?.[0]);
                    }
                }}
                className={cn(
                    'flex flex-col items-center justify-center rounded-lg border-2 border-dashed p-6 text-center cursor-pointer',
                    'transition-colors motion-reduce:transition-none',
                    isDragging
                        ? 'border-primary bg-primary/10'
                        : 'border-border-strong bg-surface-muted/40 hover:bg-surface-muted',
                    effectiveError && 'border-error',
                    (disabled || loading) && 'opacity-50 cursor-not-allowed'
                )}
            >
                <input
                    ref={inputRef}
                    id={inputId}
                    type="file"
                    accept={accept}
                    disabled={disabled || loading}
                    className="sr-only"
                    onChange={(e) => {
                        validateAndSelect(e.target.files?.[0]);
                        e.target.value = '';
                    }}
                />

                <svg
                    className="h-8 w-8 text-text-muted mb-2"
                    fill="none"
                    viewBox="0 0 24 24"
                    stroke="currentColor"
                    strokeWidth={1.5}
                    aria-hidden="true"
                >
                    <path
                        strokeLinecap="round"
                        strokeLinejoin="round"
                        d="M3 16.5v2.25A2.25 2.25 0 005.25 21h13.5A2.25 2.25 0 0021 18.75V16.5m-13.5-9L12 3m0 0l4.5 4.5M12 3v13.5"
                    />
                </svg>

                {loading ? (
                    <p className="text-sm font-medium text-text">Завантаження файлу...</p>
                ) : fileName ? (
                    <div className="flex items-center gap-2">
                        <span className="text-sm font-medium text-text truncate max-w-[220px]">
                            {fileName}
                        </span>
                        {onClear && (
                            <button
                                type="button"
                                onClick={(e) => {
                                    e.stopPropagation();
                                    setLocalError(null);
                                    onClear();
                                }}
                                className="text-xs text-error underline hover:opacity-80"
                            >
                                Видалити
                            </button>
                        )}
                    </div>
                ) : (
                    <>
                        <p className="text-sm font-medium text-text">
                            Натисніть або перетягніть файл сюди
                        </p>
                        {hint && <p className="mt-1 text-xs text-text-muted">{hint}</p>}
                    </>
                )}
            </div>

            {effectiveError && (
                <p role="alert" className="text-xs text-error font-medium">
                    {effectiveError}
                </p>
            )}
        </div>
    );
}