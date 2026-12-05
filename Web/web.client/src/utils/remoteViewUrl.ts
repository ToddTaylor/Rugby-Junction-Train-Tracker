/** Longest remote view URL the server accepts. */
export const REMOTE_VIEW_URL_MAX_LENGTH = 500;

/**
 * Checks the remote view URL typed on the Beacons admin page, with the same rules as the server: blank means
 * none, and anything else must be a full http or https address. Returns a message to show, or undefined when it is fine.
 */
export function validateRemoteViewUrl(input: string): string | undefined {
  const trimmed = input.trim();
  if (trimmed.length === 0) {
    return undefined;
  }

  if (trimmed.length > REMOTE_VIEW_URL_MAX_LENGTH) {
    return `Remote view URL must be ${REMOTE_VIEW_URL_MAX_LENGTH} characters or less`;
  }

  let url: URL;
  try {
    url = new URL(trimmed);
  } catch {
    return 'Remote view URL must be a full web address starting with https:// or http://';
  }

  return url.protocol === 'https:' || url.protocol === 'http:'
    ? undefined
    : 'Remote view URL must be a full web address starting with https:// or http://';
}
