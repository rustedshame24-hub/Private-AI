import type { Metadata } from "next";
import { KnowledgePage } from "@/components/knowledge-page";

export const metadata: Metadata = {
  title: "Pengetahuan – Private AI",
  description: "Dokumen yang dipakai AI untuk menjawab, disimpan di komputer ini.",
};

export default function Knowledge() {
  return <KnowledgePage />;
}
