"use client";

import { useCallback, useEffect, useReducer, useRef, useState } from "react";
import type { KnowledgeDocumentDto, ModelsDto } from "@/lib/api-types";
import { chatApi, knowledgeApi } from "@/lib/api-client";
import { defaultAnswerSource, requestFlags, type AnswerSource } from "@/lib/answer-source";
import { chatReducer, initialChatState, type ChatState } from "@/lib/chat-state";
import { shortModelName } from "@/lib/format";
import { useServiceHealth } from "@/hooks/use-service-health";
import { ConversationSidebar, type ConversationList } from "./conversation-sidebar";
import { MessageList } from "./message-list";
import { Composer } from "./composer";
import { ErrorBanner } from "./error-banner";
import { AnswerSourcePicker } from "./answer-source-picker";

/** The whole chat screen: owns the state and talks to the API; the child components only display. */
export function ChatApp() {
  const [chat, dispatch] = useReducer(chatReducer, initialChatState);
  const [models, setModels] = useState<ModelsDto | null>(null);
  const [chosenModel, setChosenModel] = useState<string | null>(null);
  const [documents, setDocuments] = useState<KnowledgeDocumentDto[] | null>(null);
  const [chosenSource, setChosenSource] = useState<AnswerSource | null>(null);
  const [list, setList] = useState<ConversationList | null>(null);
  const [sidebarOpen, setSidebarOpen] = useState(false);
  const { health, recheck } = useServiceHealth(chatApi);
  // The reply whose events the screen shows. Opening another conversation detaches it: the API
  // keeps generating and still saves the answer; only "Hentikan" really cancels it.
  const replyRef = useRef<AbortController | null>(null);
  const inputRef = useRef<HTMLTextAreaElement>(null);

  const model = chosenModel ?? models?.defaultModel ?? null;
  // Until the user picks one: documents when at least one is ready to search, otherwise plain chat.
  const source = chosenSource ?? defaultAnswerSource(documents);
  const readyDocuments = documents?.filter((document) => document.status === "ready").length ?? null;
  const busy = chat.phase === "waiting" || chat.phase === "streaming";

  const refreshList = useCallback(() => {
    chatApi.listConversations().then(
      (items) => setList({ items, fetchedAt: new Date() }),
      (error: unknown) => dispatch({ type: "failed", error }),
    );
  }, []);

  useEffect(() => {
    chatApi.getModels().then(setModels, (error: unknown) => dispatch({ type: "failed", error }));
    // Only picks the default source, so a failure (e.g. Qdrant down) just leaves plain chat as the default.
    knowledgeApi.listDocuments().then(setDocuments, () => setDocuments([]));
    refreshList();
  }, [refreshList]);

  const send = async (text: string) => {
    const reply = new AbortController();
    const isShown = () => replyRef.current === reply;
    replyRef.current = reply;
    dispatch({ type: "submitted", text, key: crypto.randomUUID(), source });

    try {
      await chatApi.sendMessage(
        { conversationId: chat.conversationId ?? undefined, message: text, model: model ?? undefined, ...requestFlags(source) },
        (event) => {
          if (isShown()) {
            dispatch({ type: "streamEvent", event });
          }
        },
        reply.signal,
      );
    } catch (error) {
      // A stopped reply was already marked by stop(); a detached one is no longer on screen.
      if (isShown() && !reply.signal.aborted) {
        dispatch({ type: "sendFailed", error });
        recheck();
      }
    } finally {
      if (isShown()) {
        replyRef.current = null;
      }
      refreshList();
    }
  };

  const stop = () => {
    replyRef.current?.abort();
    replyRef.current = null;
    dispatch({ type: "stopped" });
  };

  const startNewChat = () => {
    replyRef.current = null;
    setSidebarOpen(false);
    dispatch({ type: "newChat" });
    inputRef.current?.focus();
  };

  const openConversation = async (id: string) => {
    replyRef.current = null;
    setSidebarOpen(false);
    dispatch({ type: "loadStarted", conversationId: id });
    try {
      dispatch({ type: "loaded", conversation: await chatApi.getConversation(id) });
    } catch (error) {
      dispatch({ type: "loadFailed", error });
    }
  };

  const deleteConversation = async (id: string) => {
    if (id === chat.conversationId) {
      // Its reply would otherwise try to save into a conversation that no longer exists.
      replyRef.current?.abort();
      replyRef.current = null;
      dispatch({ type: "newChat" });
    }
    try {
      await chatApi.deleteConversation(id);
    } catch (error) {
      dispatch({ type: "failed", error });
    } finally {
      refreshList();
    }
  };

  return (
    <div className="flex h-dvh overflow-hidden">
      <a
        href="#composer-input"
        className="sr-only z-50 rounded-md bg-accent px-4 py-2 text-accent-ink focus:not-sr-only focus:fixed focus:top-3 focus:left-3"
      >
        Langsung ke kotak pesan
      </a>

      <ConversationSidebar
        list={list}
        activeId={chat.conversationId}
        health={health}
        readyDocuments={readyDocuments}
        open={sidebarOpen}
        onClose={() => setSidebarOpen(false)}
        onNewChat={startNewChat}
        onOpen={openConversation}
        onDelete={deleteConversation}
      />

      <main className="flex min-w-0 flex-1 flex-col">
        <header className="flex items-center gap-3 border-b border-rule px-5 py-3 md:px-8">
          <button
            type="button"
            onClick={() => setSidebarOpen(true)}
            className="rounded-md border border-rule px-3 py-1.5 text-[0.875rem] md:hidden"
          >
            Riwayat
          </button>
          <h1 className="min-w-0 flex-1 truncate font-display text-[1.25rem] font-semibold tracking-tight">
            {chat.title ?? "Percakapan baru"}
          </h1>
          <label className="flex items-center gap-2 text-[0.8125rem] text-muted">
            <span className="sr-only sm:not-sr-only">Model</span>
            <select
              value={model ?? ""}
              disabled={!models}
              onChange={(event) => setChosenModel(event.target.value)}
              className="rounded-md border border-rule bg-paper px-2 py-1.5 text-[0.875rem] text-ink"
            >
              {models?.allowedModels.map((name) => (
                <option key={name} value={name} title={name}>
                  {shortModelName(name)}
                </option>
              ))}
            </select>
          </label>
        </header>

        <MessageList messages={chat.messages} phase={chat.phase} model={model} answerSource={chat.answerSource} />

        <div className="mx-auto w-full max-w-[46rem] space-y-3 px-5 pt-2 pb-5 md:px-8">
          {chat.error !== null && <ErrorBanner error={chat.error} onDismiss={() => dispatch({ type: "errorDismissed" })} />}
          <AnswerSourcePicker
            value={source}
            onChange={setChosenSource}
            disabled={chat.phase === "loading"}
            readyDocuments={readyDocuments}
          />
          <Composer inputRef={inputRef} busy={busy} disabled={chat.phase === "loading"} onSend={send} onStop={stop} />
        </div>

        <p className="sr-only" aria-live="polite">
          {announce(chat)}
        </p>
      </main>
    </div>
  );
}

/** Short status for screen readers; the reply text itself is not read out piece by piece. */
function announce(chat: ChatState): string {
  if (chat.phase === "waiting") {
    switch (chat.answerSource) {
      case "attendance":
        return "Pesan terkirim. Mengambil data absensi.";
      case "employees":
        return "Pesan terkirim. Mengambil data karyawan.";
      case "documents":
        return "Pesan terkirim. Mencari di dokumen.";
      default:
        return "Pesan terkirim. Menunggu jawaban.";
    }
  }
  if (chat.phase === "streaming") {
    return "Model sedang menjawab.";
  }
  const last = chat.messages.at(-1);
  return last?.role === "assistant" && last.state === "saved" ? "Jawaban selesai." : "";
}
