export const OFFLINE_MESSAGE = 'No internet connection. Check your connection and try again.';
export const SERVER_UNREACHABLE_MESSAGE = 'Unable to connect to the server. Check your connection and try again.';
export const SERVER_UNAVAILABLE_MESSAGE = 'The server is temporarily unavailable. Please try again shortly.';
export const TIMEOUT_MESSAGE = 'The server is taking too long to respond. Check your connection and try again.';

export const connectionFailureMessage = () =>
  typeof navigator !== 'undefined' && navigator.onLine === false ? OFFLINE_MESSAGE : SERVER_UNREACHABLE_MESSAGE;

// An online browser cannot tell server downtime apart from DNS, CORS or routing
// failures. Report an unreachable server without claiming the user's internet is down.
export function transportErrorMessage(error) {
  const status = error?.response?.status ?? error?.status;
  const message = typeof error === 'string' ? error : error?.userMessage || error?.message || '';
  const response = typeof error?.response?.data === 'string' ? error.response.data : '';
  const isOffline = typeof navigator !== 'undefined' && navigator.onLine === false;
  if (status >= 500) return isOffline ? OFFLINE_MESSAGE : SERVER_UNAVAILABLE_MESSAGE;
  if (/ERR_NGROK|<html[\s>]/i.test(response) && /ngrok|offline/i.test(response)) return isOffline ? OFFLINE_MESSAGE : SERVER_UNAVAILABLE_MESSAGE;
  // Received HTTP errors have their own validation, authorization and conflict messages.
  if (status) return null;
  if (['ECONNABORTED', 'ETIMEDOUT'].includes(error?.code)) {
    return typeof navigator !== 'undefined' && navigator.onLine === false ? OFFLINE_MESSAGE : TIMEOUT_MESSAGE;
  }
  if (error?.request || ['ERR_NETWORK', 'ECONNREFUSED', 'ENOTFOUND', 'EHOSTUNREACH'].includes(error?.code) ||
      /backend unavailable|ngrok|network error|failed to fetch|fetch failed|err_network|check your connection|unable to reach (?:the )?(?:server|product service)|no internet connection/i.test(message)) {
    return connectionFailureMessage();
  }
  return null;
}
