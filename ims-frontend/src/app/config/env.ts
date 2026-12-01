export const env = {
  // The dev server proxies /api to the backend (see vite.config.ts).
  API_BASE_URL: (import.meta.env.VITE_API_BASE_URL as string | undefined) || '/api',
  APP_NAME: 'IMS',
  APP_FULL_NAME: 'Inventory Management System',
  COMPANY: 'Trust Innovation Limited',
} as const
