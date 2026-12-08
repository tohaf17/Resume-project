'use client';

import React, { useCallback, useState } from 'react';
import Cropper, { type Area } from 'react-easy-crop';
import { Button, Modal } from '@/components/UI';
import type { PhotoCroppingDto } from '@/lib/api/types';

export interface PhotoCropModalProps {
    open: boolean;
    imageSrc: string | null;
    uploading?: boolean;
    onClose: () => void;
    onConfirm: (crop: PhotoCroppingDto, croppedPreviewUrl: string) => void;
}

async function generateCroppedBlobUrl(imageSrc: string, pixelCrop: Area): Promise<string> {
    const img = new Image();
    img.src = imageSrc;
    await new Promise<void>((resolve, reject) => {
        img.onload = () => resolve();
        img.onerror = () => reject(new Error('Failed to load image for crop preview'));
    });

    const canvas = document.createElement('canvas');
    canvas.width = Math.max(1, Math.round(pixelCrop.width));
    canvas.height = Math.max(1, Math.round(pixelCrop.height));
    const ctx = canvas.getContext('2d');
    if (!ctx) return imageSrc;

    ctx.drawImage(
        img,
        pixelCrop.x,
        pixelCrop.y,
        pixelCrop.width,
        pixelCrop.height,
        0,
        0,
        canvas.width,
        canvas.height
    );

    return new Promise<string>((resolve) => {
        canvas.toBlob((blob) => {
            resolve(blob ? URL.createObjectURL(blob) : imageSrc);
        }, 'image/jpeg', 0.9);
    });
}

export function PhotoCropModal({
    open,
    imageSrc,
    uploading = false,
    onClose,
    onConfirm,
}: PhotoCropModalProps) {
    const [crop, setCrop] = useState({ x: 0, y: 0 });
    const [zoom, setZoom] = useState(1);
    const [croppedAreaPixels, setCroppedAreaPixels] = useState<Area | null>(null);

    const onCropComplete = useCallback((_croppedArea: Area, pixels: Area) => {
        setCroppedAreaPixels(pixels);
    }, []);

    const handleApply = async () => {
        if (!imageSrc || !croppedAreaPixels) return;

        const previewUrl = await generateCroppedBlobUrl(imageSrc, croppedAreaPixels);
        onConfirm(
            {
                x: Math.round(croppedAreaPixels.x),
                y: Math.round(croppedAreaPixels.y),
                width: Math.round(croppedAreaPixels.width),
                height: Math.round(croppedAreaPixels.height),
                zoom: Number(zoom.toFixed(2)),
            },
            previewUrl
        );
    };

    return (
        <Modal
            open={open}
            onClose={onClose}
            title="Кадрування фото профілю"
            description="Оберіть область фотографії, яка відображатиметься в шапці резюме."
            footer={
                <>
                    <Button variant="ghost" onClick={onClose} disabled={uploading}>
                        Скасувати
                    </Button>
                    <Button onClick={handleApply} loading={uploading} disabled={!croppedAreaPixels}>
                        Застосувати та завантажити
                    </Button>
                </>
            }
        >
            <div className="flex flex-col gap-4">
                <div className="relative h-72 w-full overflow-hidden rounded-lg bg-slate-900">
                    {imageSrc && (
                        <Cropper
                            image={imageSrc}
                            crop={crop}
                            zoom={zoom}
                            aspect={1}
                            cropShape="round"
                            showGrid={false}
                            onCropChange={setCrop}
                            onZoomChange={setZoom}
                            onCropComplete={onCropComplete}
                        />
                    )}
                </div>

                <div className="flex items-center gap-3">
                    <label htmlFor="photo-zoom-range" className="text-xs font-medium text-text-muted">
                        Масштаб
                    </label>
                    <input
                        id="photo-zoom-range"
                        type="range"
                        min={1}
                        max={3}
                        step={0.05}
                        value={zoom}
                        onChange={(e) => setZoom(Number(e.target.value))}
                        className="flex-1 accent-primary"
                    />
                    <span className="w-10 text-right font-mono text-xs text-text-muted">
                        {zoom.toFixed(1)}x
                    </span>
                </div>
            </div>
        </Modal>
    );
}