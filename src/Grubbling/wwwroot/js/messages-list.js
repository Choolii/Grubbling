// The chats on the left of the Messages tab: one row per agent, newest first, as the server sorts them.
import { getJson } from "./api.js";
import { chip, element, problemFrom } from "./dom.js";
import { plainText } from "./markdown.js";
import { avatarNode, moodOf } from "./message-avatar.js";
import { formatWhen } from "./time.js";

// The agent whose chat is open. Its row is marked, so the user sees which chat the thread shows.
let selectedId = null;

export function selectChat(agentId) {
  selectedId = agentId;
  return refreshChatList();
}

// Called when the Messages tab is shown, and every 30 seconds while it is on screen.
export async function refreshChatList() {
  const list = document.getElementById("messages-list");
  try {
    const chats = await getJson("api/chats");
    list.replaceChildren(...chatNodes(chats));
  } catch (error) {
    list.replaceChildren(problemFrom(error));
  }
}

// Grubbling itself comes first, as the server sends it, with a line under it before the other agents.
function chatNodes(chats) {
  const nodes = chats.map(chatRow);
  if (chats.length === 1) {
    nodes.push(element("p", "muted chat-empty", "No other agents yet. Make one under Agents."));
  }

  return nodes;
}

function chatRow(chat) {
  const link = element("a", chat.main ? "chat-row chat-row-main" : "chat-row");
  link.href = `#messages/${encodeURIComponent(chat.agentId)}`;
  if (chat.agentId === selectedId) {
    link.setAttribute("aria-current", "page");
  }

  link.append(avatarNode(chat.name, moodOf(chat)), chatMain(chat));
  return link;
}

function chatMain(chat) {
  const main = element("span", "chat-main");
  const top = element("span", "chat-top");
  const when = chat.lastMessage ? formatWhen(new Date(chat.lastMessage.timeUtc)) : "";
  top.append(element("span", "chat-name", chat.name), element("span", "chat-time", when));

  const bottom = element("span", "chat-bottom");
  bottom.append(previewNode(chat), ...sideChips(chat));

  main.append(top, bottom);
  return main;
}

function previewNode(chat) {
  if (chat.busy) {
    return element("span", "chat-preview chat-typing", "typing…");
  }

  return element("span", "chat-preview", previewWords(chat.lastMessage, chat.main));
}

// The last message in one line: "You: ..." for the user's own, and "asks: ..." for a question from the agent.
export function previewWords(lastMessage, main) {
  if (!lastMessage) {
    return main ? "Ask what happened, or why" : "No messages yet";
  }

  if (lastMessage.from === "user") {
    return `You: ${lastMessage.text.replace(/\s+/g, " ").trim()}`;
  }

  const text = plainText(lastMessage.text);

  return lastMessage.isQuestion ? `asks: ${text}` : text;
}

function sideChips(chat) {
  const chips = [];
  if (chat.unread > 0) {
    chips.push(chip(String(chat.unread), "primary"));
  }

  if (chat.status === "paused") {
    chips.push(chip("Paused", "neutral"));
  }

  return chips;
}
