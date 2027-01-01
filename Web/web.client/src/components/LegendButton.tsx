import React, { useEffect, useRef } from 'react';
import L from 'leaflet';
import { List } from 'lucide-react';
import './LegendPanel.css';

/** Opens and closes the legend from the corner of the map. */
const LegendButton: React.FC<{ open: boolean; mapTheme: 'dark' | 'light'; onClick: () => void }> = ({ open, mapTheme, onClick }) => {
    const buttonRef = useRef<HTMLButtonElement>(null);
    // The button is inside the map, which would otherwise zoom on a double click on it.
    useEffect(() => {
        if (buttonRef.current) L.DomEvent.disableClickPropagation(buttonRef.current);
    }, []);
    return (
        <button ref={buttonRef} type="button" className={`legend-button legend-button--${mapTheme}`} aria-expanded={open} onClick={onClick}>
            <List size={20} aria-hidden="true" />Legend
        </button>
    );
};

export default LegendButton;
