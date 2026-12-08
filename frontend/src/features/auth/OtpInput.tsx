'use client';

import React, { useRef } from 'react';
import { cn } from '@/lib/cn';

export interface OtpInputProps {
    value: string;
    onChange: (value: string) => void;
    length?: number;
    disabled?: boolean;
    error?: boolean;
    ariaLabel?: string;
}

export function OtpInput({
    value,
    onChange,
    length = 6,
    disabled = false,
    error = false,
    ariaLabel = 'Одноразовий 6-значний код підтвердження',
}: OtpInputProps) {
    const inputsRef = useRef<Array<HTMLInputElement | null>>([]);
    const digits = Array.from({ length }, (_, idx) => value[idx] ?? '');

    const focusIndex = (idx: number) => {
        const clamped = Math.max(0, Math.min(length - 1, idx));
        inputsRef.current[clamped]?.focus();
        inputsRef.current[clamped]?.select();
    };

    const handleDigitChange = (idx: number, raw: string) => {
        const cleaned = raw.replace(/\D/g, '');
        if (!cleaned) {
            const next = digits.slice();
            next[idx] = '';
            onChange(next.join(''));
            return;
        }

        const next = digits.slice();
        for (let i = 0; i < cleaned.length && idx + i < length; i++) {
            next[idx + i] = cleaned[i];
        }
        const joined = next.join('').slice(0, length);
        onChange(joined);

        const nextFocus = Math.min(idx + cleaned.length, length - 1);
        focusIndex(nextFocus);
    };

    const handleKeyDown = (idx: number, e: React.KeyboardEvent<HTMLInputElement>) => {
        if (e.key === 'Backspace') {
            e.preventDefault();
            const next = digits.slice();
            if (next[idx]) {
                next[idx] = '';
                onChange(next.join(''));
            } else if (idx > 0) {
                next[idx - 1] = '';
                onChange(next.join(''));
                focusIndex(idx - 1);
            }
            return;
        }

        if (e.key === 'ArrowLeft') {
            e.preventDefault();
            focusIndex(idx - 1);
        } else if (e.key === 'ArrowRight') {
            e.preventDefault();
            focusIndex(idx + 1);
        }
    };

    const handlePaste = (e: React.ClipboardEvent<HTMLInputElement>) => {
        e.preventDefault();
        const pasted = e.clipboardData.getData('text').replace(/\D/g, '').slice(0, length);
        if (!pasted) return;
        onChange(pasted);
        focusIndex(Math.min(pasted.length, length - 1));
    };

    return (
        <div
            role="group"
            aria-label={ariaLabel}
            className="flex items-center justify-center gap-2 sm:gap-2.5"
        >
            {digits.map((digit, idx) => (
                <input
                    key={idx}
                    ref={(el) => {
                        inputsRef.current[idx] = el;
                    }}
                    type="text"
                    inputMode="numeric"
                    autoComplete={idx === 0 ? 'one-time-code' : 'off'}
                    pattern="\d*"
                    maxLength={length}
                    disabled={disabled}
                    value={digit}
                    aria-label={`Цифра ${idx + 1} з ${length}`}
                    aria-invalid={error || undefined}
                    onChange={(e) => handleDigitChange(idx, e.target.value)}
                    onKeyDown={(e) => handleKeyDown(idx, e)}
                    onPaste={handlePaste}
                    className={cn(
                        'h-12 w-10 sm:w-12 rounded-md border bg-surface text-center font-mono text-lg font-semibold text-text',
                        'transition-colors motion-reduce:transition-none',
                        'disabled:opacity-50 disabled:cursor-not-allowed disabled:bg-surface-muted',
                        error
                            ? 'border-error focus-visible:outline-error'
                            : 'border-border-strong hover:border-text-muted'
                    )}
                />
            ))}
        </div>
    );
}