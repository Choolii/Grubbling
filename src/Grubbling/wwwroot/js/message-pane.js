// The two panes of the Messages tab: the chats on the left, and the thread or the profile on the right. On a narrow
// screen only one of them shows. The layout's data-pane attribute says which one ("list" or "chat").
import { element } from "./dom.js";

export function setPane(name) {
  document.getElementById("messages-layout").dataset.pane = name;
}

export function showInMain(...nodes) {
  document.getElementById("messages-main").replaceChildren(...nodes);
}

// The empty right pane on a wide screen, when no chat is open.
export function pickHint() {
  return element("p", "muted empty-main", "Pick someone to talk to.");
}

// The Messages tab is on screen. Polling stops when the user has gone to another tab.
export function messagesOnScreen() {
  return !document.getElementById("view-messages").hidden;
}
