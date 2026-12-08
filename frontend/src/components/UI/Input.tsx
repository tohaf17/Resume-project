import React, { useId } from 'react';
import { cn } from '@/lib/cn';

export interface InputProps extends React.InputHTMLAttributes<HTMLInputElement> {
    label?: string;
    hint?: string;
    error?: string;
    leftElement?: React.ReactNode;
    rightElement?: React.ReactNode;
}

export const Input = React.forwardRef<HTMLInputElement, InputProps>(
    (
        {
            className,
            id,
            label,
            hint,
            error,
            disabled,
            leftElement,
            rightElement,
            required,
            ...props
        },
        ref
    ) => {
        const generatedId = useId();
        const inputId = id ?? generatedId;
        const errorId = `${inputId}-error`;
        const hintId = `${inputId}-hint`;

        const describedBy =
            [error ? errorId : null, hint ? hintId : null].filter(Boolean).join(' ') || undefined;

        return (
            <div className="flex flex-col gap-1.5 w-full">
                {label && (
                    <label
                        htmlFor={inputId}
                        className="text-sm font-medium text-text flex items-center gap-1"
                    >
                        <span>{label}</span>
                        {required && (
                            <span className="text-error" aria-hidden="true">
                                *
                            </span>
                        )}
                    </label>
                )}

                <div className="relative flex items-center">
                    {leftElement && (
                        <span className="absolute left-3 text-text-muted pointer-events-none">
                            {leftElement}
                        </span>
                    )}

                    <input
                        ref={ref}
                        id={inputId}
                        disabled={disabled}
                        required={required}
                        aria-invalid={Boolean(error) || undefined}
                        aria-describedby={describedBy}
                        className={cn(
                            'h-10 w-full rounded-md border bg-surface px-3 text-sm text-text placeholder:text-text-muted',
                            'transition-colors motion-reduce:transition-none',
                            'disabled:opacity-50 disabled:cursor-not-allowed disabled:bg-surface-muted',
                            error
                                ? 'border-error focus-visible:outline-error'
                                : 'border-border-strong hover:border-text-muted',
                            Boolean(leftElement) && 'pl-9',
                            Boolean(rightElement) && 'pr-9',
                            className
                        )}
                        {...props}
                    />

                    {rightElement && (
                        <span className="absolute right-3 text-text-muted">{rightElement}</span>
                    )}
                </div>

                {error && (
                    <p id={errorId} role="alert" className="text-xs text-error font-medium">
                        {error}
                    </p>
                )}
                {!error && hint && (
                    <p id={hintId} className="text-xs text-text-muted">
                        {hint}
                    </p>
                )}
            </div>
        );
    }
);

Input.displayName = 'Input';