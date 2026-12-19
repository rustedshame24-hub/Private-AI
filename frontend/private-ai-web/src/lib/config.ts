/**
 * Where the Private AI API listens. Override with NEXT_PUBLIC_API_BASE_URL when starting
 * `npm run dev` or `npm run build` (the value is baked into the browser code at that moment).
 */
export const apiBaseUrl = process.env.NEXT_PUBLIC_API_BASE_URL ?? "http://localhost:5080";
