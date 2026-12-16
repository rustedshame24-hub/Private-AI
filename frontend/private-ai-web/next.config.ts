import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  cacheComponents: true,
  partialPrefetching: true,
  // No Next.js documentation rules for AI agents in AGENTS.md. Upgrade reminders stay on (default
  // "security" policy) because they warn about vulnerable Next.js versions; that block is gitignored.
  agentRules: false,
  // Keep the dev-only Next.js badge away from the service status in the bottom-left corner.
  devIndicators: {
    position: "bottom-right",
  },
  turbopack: {
    rules: {
      "*.css": {
        loaders: ["@tailwindcss/turbopack"],
        as: "*.css",
      },
    },
  },
};

export default nextConfig;
