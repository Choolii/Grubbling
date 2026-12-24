// The list of conversations in one chat. The user opens an earlier one to read it.
import { element } from "./dom.js";
import { CURRENT } from "./conversation.js";
import { formatWhen } from "./time.js";

// Open takes the id of the pressed conversation.
export function historyNode(conversations, open) {
  const node = element("div", "history-list");
  node.append(element("h2", "history-title", "Chats"));
  node.append(...conversations.map(conversation => conversationRow(conversation, open)));
  node.append(element("p", "muted history-note", "Only the newest 200 messages are kept."));
  return node;
}

function conversationRow(conversation, open) {
  const row = element("button", "history-row");
  row.type = "button";
  row.addEventListener("click", () => open(conversation.id));

  const when = conversation.id === CURRENT ? "Current chat" : formatWhen(new Date(conversation.timeUtc));
  row.append(element("span", "history-row-title", conversation.title), element("span", "history-row-time", when));
  return row;
}
