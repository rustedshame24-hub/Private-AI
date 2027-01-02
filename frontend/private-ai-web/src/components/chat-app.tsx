"use client";

import { useCallback, useEffect, useEffectEvent, useMemo, useReducer, useRef, useState } from "react";
import type {
  AnswerSourceDto,
  ChangeNoteRequest,
  KnowledgeDocumentDto,
  MemoriesDto,
  MemoryProposalDto,
  MessageChoiceDto,
  ModelsDto,
  RateReplyRequest,
} from "@/lib/api-types";
import { waitingAnnouncement } from "@/lib/answer-source";
import { chatApi, knowledgeApi, memoryApi } from "@/lib/api-client";
import { chatReducer, initialChatState, type ChatState } from "@/lib/chat-state";
import { shortModelName } from "@/lib/format";
import { mayPropose, proposalFor, withProposal } from "@/lib/memory";
import { useServiceHealth } from "@/hooks/use-service-health";
import { ConversationSidebar, type ConversationList } from "./conversation-sidebar";
import { MessageList } from "./message-list";
import { Composer } from "./composer";
import { ErrorBanner } from "./error-banner";

/** The whole chat screen: owns the state and talks to the API; the child components only display. */
export function ChatApp() {
  const [chat, dispatch] = useReducer(chatReducer, initialChatState);
  const [models, setModels] = useState<ModelsDto | null>(null);
  const [sources, setSources] = useState<AnswerSourceDto[]>([]);
  const [chosenModel, setChosenModel] = useState<string | null>(null);
  const [documents, setDocuments] = useState<KnowledgeDocumentDto[] | null>(null);
  const [memory, setMemory] = useState<MemoriesDto | null>(null);
  const [list, setList] = useState<ConversationList | null>(null);
  const [sidebarOpen, setSidebarOpen] = useState(false);
  const { health, recheck } = useServiceHealth(chatApi);
  // The reply whose events the screen shows. Opening another conversation detaches it: the API
  // keeps generating and still saves the answer; only "Hentikan" really cancels it.
  const replyRef = useRef<AbortController | null>(null);
  // Asks whether there is something to remember after a reply. The next question needs the same model, so it goes first.
  const proposalRef = useRef<AbortController | null>(null);
  const inputRef = useRef<HTMLTextAreaElement>(null);

  const conversationId = chat.conversationId;
  const model = chosenModel ?? models?.defaultModel ?? null;
  const readyDocuments = documents?.filter((document) => document.status === "ready").length ?? null;
  const busy = chat.phase === "waiting" || chat.phase === "streaming";

  const refreshList = useCallback(() => {
    chatApi.listConversations().then(
      (items) => setList({ items, fetchedAt: new Date() }),
      (error: unknown) => dispatch({ type: "failed", error }),
    );
  }, []);

  const refreshMemory = useCallback(() => memoryApi.list().then(setMemory, (error: unknown) => dispatch({ type: "failed", error })), []);

  useEffect(() => {
    chatApi.getModels().then(setModels, (error: unknown) => dispatch({ type: "failed", error }));
    chatApi.getSources().then(setSources, (error: unknown) => dispatch({ type: "failed", error }));
    // Only counts the ready documents for the sidebar and the empty chat, so a failure (e.g. Qdrant down) shows none.
    knowledgeApi.listDocuments().then(setDocuments, () => setDocuments([]));
    refreshList();
    void refreshMemory();
  }, [refreshList, refreshMemory]);

  const lookForProposal = async (conversationId: string, replyId: string) => {
    const asking = new AbortController();
    proposalRef.current = asking;
    try {
      const proposal = await memoryApi.propose(conversationId, replyId, asking.signal);
      if (proposal !== null) {
        setMemory((known) => known && withProposal(known, proposal));
      }
    } catch {
      // The user did not ask for this, so they are not told that it failed. The API logs why.
    }
  };

  const send = async (text: string) => {
    proposalRef.current?.abort();
    let answeredIn = conversationId;
    let proposeFor: string | null = null;
    const reply = new AbortController();
    const isShown = () => replyRef.current === reply;
    replyRef.current = reply;
    dispatch({ type: "submitted", text, key: crypto.randomUUID() });

    try {
      await chatApi.sendMessage(
        // No answer source: the model chooses it for each question, and the "source" event says which.
        { conversationId: conversationId ?? undefined, message: text, model: model ?? undefined },
        (event) => {
          if (isShown()) {
            dispatch({ type: "streamEvent", event });
          }
          if (event.type === "notes" && event.notes.saved !== null) {
            // Unknown until it is read again: the new note is not in the list yet, and would look deleted.
            setMemory(null);
            void refreshMemory();
          }
          if (event.type === "conversation") {
            answeredIn = event.conversationId;
          }
          if (event.type === "done" && mayPropose(memory, event.message)) {
            proposeFor = event.message.id;
          }
        },
        reply.signal,
      );
      if (answeredIn !== null && proposeFor !== null) {
        void lookForProposal(answeredIn, proposeFor);
      }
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

  // The letter is what the user would have typed. The button that had the focus is gone after this, so the message box gets it.
  const choose = (choice: MessageChoiceDto) => {
    inputRef.current?.focus();
    void send(choice.letter);
  };

  const stop = () => {
    replyRef.current?.abort();
    replyRef.current = null;
    dispatch({ type: "stopped" });
  };

  // Given to every turn. They stay the same while a reply is written, so that the other turns are not drawn again (lib/turn.ts).
  const rate = useCallback(async (messageId: string, rating: RateReplyRequest | null) => {
    if (conversationId === null) {
      return false;
    }
    try {
      if (rating === null) {
        await chatApi.takeBackRating(conversationId, messageId);
        dispatch({ type: "rated", messageId, rating: null });
      } else {
        dispatch({ type: "rated", messageId, rating: await chatApi.rateReply(conversationId, messageId, rating) });
      }
      return true;
    } catch (error) {
      dispatch({ type: "failed", error });
      return false;
    }
  }, [conversationId]);

  const fetchRows = useCallback(async (messageId: string) => {
    if (conversationId === null) {
      return null;
    }
    try {
      return await chatApi.getLatestTables(conversationId, messageId);
    } catch (error) {
      dispatch({ type: "failed", error });
      return null;
    }
  }, [conversationId]);

  const forget = useCallback(async (noteId: string) => {
    try {
      await memoryApi.remove(noteId);
      await refreshMemory();
      return true;
    } catch (error) {
      dispatch({ type: "failed", error });
      await refreshMemory();
      return false;
    }
  }, [refreshMemory]);

  const remember = useCallback(async (text: string) => {
    try {
      await memoryApi.save({ text, kind: "context", conversationId: conversationId });
      await refreshMemory();
      return true;
    } catch (error) {
      dispatch({ type: "failed", error });
      return false;
    }
  }, [conversationId, refreshMemory]);

  const saveProposal = useCallback(async (proposal: MemoryProposalDto, note: ChangeNoteRequest) => {
    try {
      const saved = await memoryApi.save({ ...note, proposalId: proposal.id });
      await refreshMemory();
      return saved;
    } catch (error) {
      dispatch({ type: "failed", error });
      return null;
    }
  }, [refreshMemory]);

  const ignoreProposal = useCallback(async (proposal: MemoryProposalDto) => {
    try {
      await memoryApi.ignore(proposal.id);
      await refreshMemory();
      return true;
    } catch (error) {
      dispatch({ type: "failed", error });
      await refreshMemory();
      return false;
    }
  }, [refreshMemory]);

  const noteActions = useMemo(
    () => ({ memory, onForget: forget, onRemember: remember, onSaveProposal: saveProposal, onIgnoreProposal: ignoreProposal }),
    [memory, forget, remember, saveProposal, ignoreProposal],
  );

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

  // A reference may be to a conversation that was deleted since. Then the one on screen stays.
  const openReference = useCallback(async (id: string) => {
    try {
      const conversation = await chatApi.getConversation(id);
      replyRef.current = null;
      dispatch({ type: "loadStarted", conversationId: id });
      dispatch({ type: "loaded", conversation });
    } catch (error) {
      dispatch({ type: "failed", error });
    }
  }, []);

  // A link from another page names the conversation to open. Only once: going on from there is no longer about that link.
  const openLinked = useEffectEvent(() => {
    const id = new URLSearchParams(window.location.search).get("percakapan");
    if (id !== null) {
      window.history.replaceState(null, "", window.location.pathname);
      void openReference(id);
    }
  });
  useEffect(() => openLinked(), []);

  const deleteConversation = async (id: string) => {
    if (id === conversationId) {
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
      // Its notes went with it.
      void refreshMemory();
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
        activeId={conversationId}
        health={health}
        readyDocuments={readyDocuments}
        memory={memory}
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

        <MessageList
          messages={chat.messages}
          phase={chat.phase}
          model={model}
          sources={sources}
          readyDocuments={readyDocuments}
          onChoose={choose}
          onRate={rate}
          onFetchRows={fetchRows}
          onOpenConversation={openReference}
          noteActions={noteActions}
        />

        <div className="mx-auto w-full max-w-[46rem] space-y-3 px-5 pt-2 pb-5 md:px-8">
          {chat.error !== null && <ErrorBanner error={chat.error} onDismiss={() => dispatch({ type: "errorDismissed" })} />}
          <Composer inputRef={inputRef} busy={busy} disabled={chat.phase === "loading"} onSend={send} onStop={stop} />
        </div>

        <p className="sr-only" aria-live="polite">
          {announce(chat, sources, memory)}
        </p>
      </main>
    </div>
  );
}

/** Short status for screen readers; the reply text itself is not read out piece by piece. */
function announce(chat: ChatState, sources: AnswerSourceDto[], memory: MemoriesDto | null): string {
  if (chat.phase === "waiting") {
    return "Pesan terkirim. Memilih sumber jawaban.";
  }
  const last = chat.messages.at(-1);
  if (chat.phase === "streaming" && last?.content === "") {
    return waitingAnnouncement(sources, chat.answerSource);
  }
  if (chat.phase === "streaming") {
    return "Model sedang menjawab.";
  }
  if (last?.role !== "assistant" || last.state !== "saved") {
    return "";
  }
  if (last.choices) {
    return "Ada lebih dari satu maksud. Pilih pertanyaannya, atau ketik hurufnya.";
  }
  return proposalFor(memory, last.key) ? "Jawaban selesai. Ada usulan untuk diingat di bawahnya." : "Jawaban selesai.";
}
