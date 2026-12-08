import React, { useId } from 'react';
import { cn } from '@/lib/cn';

export interface SelectOption {
    value: string;
    label: string;
    disabled?: boolean;
}

export interface SelectProps extends React.SelectHTMLAttributes<HTMLSelectElement> {
    label?: string;
    options: SelectOption[];
    placeholder?: string;
    hint?: string;
    error?: string;
}

export const Select = React.forwardRef<HTMLSelectElement, SelectProps>(
    (
        {
            className,
            id,
            label,
            options,
            placeholder,
            hint,
            error,
            disabled,
            required,
            ...props
        },
        ref
    ) => {
        const generatedId = useId();
        const selectId = id ?? generatedId;
        const errorId = `${selectId}-error`;
        const hintId = `${selectId}-hint`;

        const describedBy =
            [error ? errorId : null, hint ? hintId : null].filter(Boolean).join(' ') || undefined;

        return (
            <div className="flex flex-col gap-1.5 w-full">
                {label && (
                    <label
                        htmlFor={selectId}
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

                <div className="relative">
                    <select
                        ref={ref}
                        id={selectId}
                        disabled={disabled}
                        required={required}
                        aria-invalid={Boolean(error) || undefined}
                        aria-describedby={describedBy}
                        className={cn(
                            'h-10 w-full appearance-none rounded-md border bg-surface pl-3 pr-9 text-sm text-text',
                            'transition-colors motion-reduce:transition-none',
                            'disabled:opacity-50 disabled:cursor-not-allowed disabled:bg-surface-muted',
                            error
                                ? 'border-error focus-visible:outline-error'
                                : 'border-border-strong hover:border-text-muted',
                            className
                        )}
                        {...props}
                    >
                        {placeholder && (
                            <option value="" disabled>
                                {placeholder}
                            </option>
                        )}
                        {options.map((opt) => (
                            <option key={opt.value} value={opt.value} disabled={opt.disabled}>
                                {opt.label}
                            </option>
                        ))}
                    </select>

                    <svg
                        className="pointer-events-none absolute right-3 top-1/2 -translate-y-1/2 h-4 w-4 text-text-muted"
                        viewBox="0 0 20 20"
                        fill="currentColor"
                        aria-hidden="true"
                    >
                        <path
                            fillRule="evenodd"
                            d="M5.23 7.21a.75.75 0 011.06.02L10 11.168l3.71-3.938a.75.75 0 111.08 1.04l-4.25 4.5a.75.75 0 01-1.08 0l-4.25-4.5a.75.75 0 01.02-1.06z"
                            clipRule="evenodd"
                        />
                    </svg>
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

Select.displayName = 'Select';