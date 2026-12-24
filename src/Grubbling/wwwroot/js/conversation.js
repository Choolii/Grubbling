// The conversations of a chat. The messages are one long list, and a mark in it says where the user started a new
// conversation. Pure, so the tests can check it.
import { plainText } from "./markdown.js";

// What the chat shows: the conversation that goes on, the list of all of them, or an earlier one by its id.
export const CURRENT = "current";
export const LIST = "list";

// The conversation before the first mark has no mark to take its id from.
const FIRST = "first";

// The conversations with something in them, the newest first, for the list the user picks from.
export function conversationList(messages) {
  const all = splitAtMarks(messages);
  const newest = all.at(-1);
  return all
    .filter(conversation => conversation.messages.length > 0)
    .map(conversation => ({
      id: conversation === newest ? CURRENT : conversation.id,
      title: titleOf(conversation.messages),
      timeUtc: conversation.messages.at(-1).timeUtc
    }))
    .reverse();
}

// The part of the chat to show. An earlier conversation that is no longer kept shows the current one instead.
export function visibleChat(data, view = CURRENT) {
  const all = splitAtMarks(data.messages);
  const newest = all.at(-1);
  const shown = all.find(conversation => conversation.id === view) ?? newest;
  const isCurrent = shown === newest;
  const isIn = card => isBetween(card.createdUtc, shown.startUtc, shown.endUtc);

  return {
    ...data,
    messages: shown.messages,
    // A card that still waits for the user, or is being done, is shown whatever conversation it came from.
    suggestions: data.suggestions.filter(card => isIn(card) || (isCurrent && card.status === "open")),
    changes: data.changes.filter(card => isIn(card) || (isCurrent && isWaiting(card))),
    isCurrent,
    isNew: newest.messages.length === 0,
    hasEarlier: all.slice(0, -1).some(conversation => conversation.messages.length > 0)
  };
}

// The first one has no start, and the newest has no end.
function splitAtMarks(messages) {
  const all = [{ id: FIRST, startUtc: null, endUtc: null, messages: [] }];
  for (const message of messages) {
    if (message.from === "mark") {
      all.at(-1).endUtc = message.timeUtc;
      all.push({ id: message.id, startUtc: message.timeUtc, endUtc: null, messages: [] });
    } else {
      all.at(-1).messages.push(message);
    }
  }

  return all;
}

// Named after what the user asked first.
function titleOf(messages) {
  const first = messages.find(message => message.from === "user") ?? messages[0];
  return plainText(first.text);
}

function isWaiting(change) {
  return change.status === "pending" || (change.status === "approved" && !change.outcome);
}

function isBetween(timeUtc, startUtc, endUtc) {
  const time = Date.parse(timeUtc);
  const isAfterStart = startUtc === null || time >= Date.parse(startUtc);
  const isBeforeEnd = endUtc === null || time < Date.parse(endUtc);
  return isAfterStart && isBeforeEnd;
}
