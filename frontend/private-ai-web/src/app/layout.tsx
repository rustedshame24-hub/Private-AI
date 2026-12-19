import type { Metadata } from "next";
import "./globals.css";

export const metadata: Metadata = {
  title: "Private AI",
  description: "Asisten AI pribadi yang berjalan sepenuhnya di komputer ini.",
};

export default function RootLayout({ children }: LayoutProps<"/">) {
  return (
    <html lang="id" className="h-full">
      <body className="h-full antialiased">{children}</body>
    </html>
  );
}
