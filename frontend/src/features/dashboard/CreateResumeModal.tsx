'use client';

import React, { useEffect, useState } from 'react';
import { useRouter } from 'next/navigation';
import {
    Button,
    Input,
    Modal,
    Select,
    ToastBanner,
    useToast,
} from '@/components/UI';
import { dashboardApi } from '@/lib/api/dashboardApi';
import { ApiError, type TemplateSummaryResponse } from '@/lib/api/types';

export interface CreateResumeModalProps {
    open: boolean;
    onClose: () => void;
}

export function CreateResumeModal({ open, onClose }: CreateResumeModalProps) {
    const router = useRouter();
    const { pushToast } = useToast();

    const [templates, setTemplates] = useState<TemplateSummaryResponse[]>([]);
    const [loadingTemplates, setLoadingTemplates] = useState(false);

    const [title, setTitle] = useState('');
    const [templateId, setTemplateId] = useState('');
    const [submitting, setSubmitting] = useState(false);
    const [error, setError] = useState<string | null>(null);

    useEffect(() => {
        if (!open) return;
        setError(null);
        setTitle('');

        let cancelled = false;
        setLoadingTemplates(true);

        dashboardApi
            .getTemplatesCatalog()
            .then((list) => {
                if (cancelled) return;
                setTemplates(list);
                if (list.length > 0 && !templateId) {
                    setTemplateId(list[0].id);
                }
            })
            .catch(() => {
                if (!cancelled) {
                    setError('Не вдалося завантажити список шаблонів.');
                }
            })
            .finally(() => {
                if (!cancelled) setLoadingTemplates(false);
            });

        return () => {
            cancelled = true;
        };
    }, [open, templateId]);

    const handleSubmit = async (e: React.FormEvent) => {
        e.preventDefault();
        if (!templateId || submitting) return;

        setSubmitting(true);
        setError(null);

        try {
            const created = await dashboardApi.createResume({
                title: title.trim() || 'Нове резюме',
                templateId,
            });

            pushToast({ variant: 'success', title: 'Резюме створено' });
            onClose();
            router.push(`/editor/${created.id}`);
        } catch (err) {
            setError(
                err instanceof ApiError
                    ? err.message
                    : 'Не вдалося створити резюме. Перевірте права доступу або тариф.'
            );
        } finally {
            setSubmitting(false);
        }
    };

    return (
        <Modal
            open={open}
            onClose={onClose}
            title="Створити нове резюме"
            description="Вкажіть робочу назву та оберіть стартовий шаблон оформлення."
            footer={
                <>
                    <Button variant="ghost" onClick={onClose} disabled={submitting}>
                        Скасувати
                    </Button>
                    <Button
                        type="submit"
                        form="create-resume-form"
                        loading={submitting}
                        disabled={!templateId || loadingTemplates}
                    >
                        Створити та відкрити редактор
                    </Button>
                </>
            }
        >
            <form id="create-resume-form" onSubmit={handleSubmit} className="flex flex-col gap-4">
                {error && <ToastBanner variant="error" title="Помилка" description={error} />}

                <Input
                    label="Назва резюме"
                    placeholder="Наприклад: Senior Frontend Developer (EN)"
                    value={title}
                    required
                    disabled={submitting}
                    onChange={(e) => setTitle(e.target.value)}
                />

                <Select
                    label="Шаблон оформлення"
                    value={templateId}
                    disabled={loadingTemplates || submitting}
                    options={templates.map((t) => ({
                        value: t.id,
                        label: `${t.name} (${t.category})${t.isPremium ? ' — Pro' : ' — Free'}`,
                    }))}
                    onChange={(e) => setTemplateId(e.target.value)}
                />
            </form>
        </Modal>
    );
}