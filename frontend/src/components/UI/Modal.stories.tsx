import React, { useState } from 'react';
import type { Meta, StoryObj } from '@storybook/nextjs-vite';
import { Modal } from './Modal';
import { Button } from './Button';

const meta: Meta<typeof Modal> = {
    title: 'UI/Modal',
    component: Modal,
};
export default meta;

function ModalDemo() {
    const [open, setOpen] = useState(false);
    return (
        <>
            <Button variant="danger" onClick={() => setOpen(true)}>
                Видалити резюме
            </Button>
            <Modal
                open={open}
                onClose={() => setOpen(false)}
                title="Підтвердження видалення"
                description="Цю дію неможливо скасувати. Чернетку буде остаточно видалено."
                footer={
                    <>
                        <Button variant="ghost" onClick={() => setOpen(false)}>
                            Скасувати
                        </Button>
                        <Button variant="danger" onClick={() => setOpen(false)}>
                            Так, видалити
                        </Button>
                    </>
                }
            >
                <p>Перевірте Tab/Shift+Tab (focus trap) та клавішу Escape.</p>
            </Modal>
        </>
    );
}

export const Interactive: StoryObj<typeof Modal> = {
    render: () => <ModalDemo />,
};