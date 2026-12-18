import React, { useState } from 'react';
import { AccessEnding, accessEndingMessage, dismissAccessEnding, isAccessEndingDismissed } from '../utils/accessEnding';
import { todayInput } from '../utils/contributionStatus';
import './AccessEndingBanner.css';

interface AccessEndingBannerProps {
  /** From the session check; null when access is not ending within a month. */
  ending: AccessEnding | null;
}

/**
 * Warns a user on the map that their access ends within a month, and what to do about it. Closing it hides it
 * for the rest of the day.
 */
const AccessEndingBanner: React.FC<AccessEndingBannerProps> = ({ ending }) => {
  const today = todayInput();
  const [dismissed, setDismissed] = useState<string | null>(null);

  if (!ending || dismissed === ending.endsOn || isAccessEndingDismissed(ending, today)) {
    return null;
  }

  const close = () => {
    dismissAccessEnding(ending, today);
    setDismissed(ending.endsOn);
  };

  return (
    <div className="access-ending-banner" role="status" aria-live="polite">
      <p>{accessEndingMessage(ending, today)}</p>
      <button type="button" className="access-ending-banner-close" onClick={close} aria-label="Dismiss until tomorrow">×</button>
    </div>
  );
};

export default AccessEndingBanner;
