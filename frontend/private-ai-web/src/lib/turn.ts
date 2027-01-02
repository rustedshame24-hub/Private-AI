import { canChoose, type ChatMessage, type ChatPhase } from "./chat-state.ts";

/**
 * What one turn of the conversation is drawn from. Every piece of a reply goes through the whole list, so what is in here has to be
 * the same thing as before when nothing about the turn changed: then React leaves it alone (React.memo), and the markdown of the
 * other replies is not read again.
 */
export interface Turn {
  message: ChatMessage;
  /** Whether the user can still choose one of the questions the reply asks about. */
  canChoose: boolean;
}

export function turnsOf(messages: ChatMessage[], phase: ChatPhase): Turn[] {
  return messages.map((message) => ({ message, canChoose: canChoose(messages, message, phase) }));
}
