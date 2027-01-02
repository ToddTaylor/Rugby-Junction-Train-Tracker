import React, { useEffect, useRef } from 'react';
import { ChevronLeft, X } from 'lucide-react';
import './SidePanel.css';

interface SidePanelProps {
    open: boolean;
    title: string;
    mapTheme: 'dark' | 'light';
    onClose: () => void;
    /** Given on a page inside the panel: goes back to the panel's first page. */
    onBack?: () => void;
    children: React.ReactNode;
}

/** A panel that slides in from the right, beside the map on a wide screen and over all of it on a phone. */
const SidePanel: React.FC<SidePanelProps> = ({ open, title, mapTheme, onClose, onBack, children }) => {
    const closeRef = useRef<HTMLButtonElement>(null);

    useEffect(() => {
        if (!open) return;
        const opener = document.activeElement as HTMLElement | null;
        closeRef.current?.focus({ preventScroll: true });
        const closeOnEscape = (event: KeyboardEvent) => {
            if (event.key === 'Escape') onClose();
        };
        document.addEventListener('keydown', closeOnEscape);
        return () => {
            document.removeEventListener('keydown', closeOnEscape);
            opener?.focus({ preventScroll: true });
        };
    }, [open, onClose]);

    return (
        <aside
            role="dialog"
            aria-label={title}
            className={`side-panel side-panel--${mapTheme}${open ? ' side-panel--open' : ''}`}
        >
            <div className="side-panel-header">
                {onBack && (
                    <button type="button" className="side-panel-previous" aria-label="Back to the menu" onClick={onBack} autoFocus>
                        <ChevronLeft size={24} aria-hidden="true" />
                    </button>
                )}
                <h2>{title}</h2>
                <button ref={closeRef} type="button" className="side-panel-close" onClick={onClose}>
                    <X size={20} aria-hidden="true" />Close
                </button>
            </div>
            {/* Another page starts at its top. */}
            <div className="side-panel-body" key={title}>{children}</div>
            <button type="button" className="side-panel-to-map" onClick={onClose}>Back to map</button>
        </aside>
    );
};

export default SidePanel;
