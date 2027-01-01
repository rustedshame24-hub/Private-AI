import type { Metadata } from "next";
import { MemoryPage } from "@/components/memory-page";

export const metadata: Metadata = {
  title: "Ingatan – Private AI",
  description: "Yang diingat di semua percakapan, dan sakelar untuk mematikannya.",
};

export default function Memories() {
  return <MemoryPage />;
}
