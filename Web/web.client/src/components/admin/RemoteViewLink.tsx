type RemoteViewLinkProps = {
  /** The beacon's remote view URL. Nothing is drawn when it is empty. */
  url: string | null | undefined;
  beaconName: string;
  className?: string;
  label?: string;
};

/**
 * Opens a beacon PC's read-only desktop view in a new browser tab. It is a plain link rather than a button that
 * calls window.open, so phones open it like any other link and pop-up blockers leave it alone.
 */
const RemoteViewLink = ({ url, beaconName, className = 'btn-secondary', label = 'View' }: RemoteViewLinkProps) => {
  if (!url) {
    return null;
  }

  return (
    <a
      className={`remote-view-link ${className}`}
      href={url}
      target="_blank"
      rel="noopener noreferrer"
      title={`Open the ${beaconName} desktop view in a new tab`}
      aria-label={`View ${beaconName} desktop (opens in a new tab)`}
    >
      <span aria-hidden="true">🖥️</span> {label}
    </a>
  );
};

export default RemoteViewLink;
