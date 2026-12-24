// What the chat shows between its header and the box: the messages and the cards in the order they were made, what the
// agent does right now, and the choices of a question that waits.
import { element } from "./dom.js";
import { iconNode } from "./icons.js";
import { avatarNode, moodOf } from "./message-avatar.js";
import { messageNode } from "./message-bubbles.js";
import { changeNode } from "./message-change.js";
import { choicesNode } from "./message-choices.js";
import { helloNode } from "./message-hello.js";
import { suggestionNode } from "./message-suggestion.js";

// The actions are what the thread does when the user presses something: reload, send, toggleList and startNew.
export function headerNodes(agentId, chat, isList, actions) {
  const back = element("a", "back-link thread-back", "‹ Messages");
  back.href = "#messages";

  // Grubbling itself has no profile page: it is not an agent the user sets up.
  const name = element(chat.main ? "span" : "a", "thread-name", chat.name);
  if (!chat.main) {
    name.href = `#messages/${encodeURIComponent(agentId)}/profile`;
  }

  const titles = element("div", "thread-titles");
  titles.append(name);

  const earlier = headerButton("history", "Chats", actions.toggleList);
  earlier.title = "The earlier chats";
  earlier.setAttribute("aria-pressed", String(isList));
  earlier.hidden = !chat.hasEarlier;

  const startNew = headerButton("new", "New chat", () => actions.startNew(startNew));
  startNew.title = "Start again without what was said before. The earlier messages are kept.";
  startNew.disabled = chat.busy || chat.isNew;

  const mood = moodOf({ busy: chat.busy, lastMessage: chat.messages.at(-1) });
  return [back, avatarNode(chat.name, mood), titles, earlier, startNew];
}

// On a phone only the icon shows (see message-thread.css), so the label is also there for a screen reader.
function headerButton(icon, label, onClick) {
  const node = element("button", "button thread-action");
  node.type = "button";
  node.setAttribute("aria-label", label);
  node.append(iconNode(icon), element("span", "thread-action-label", label));
  node.addEventListener("click", onClick);
  return node;
}

// The live row is null when the agent is not working.
export function logNodes(agentId, chat, liveRow, actions) {
  const nodes = timelineNodes(agentId, chat, actions);
  if (nodes.length === 0 && liveRow === null) {
    nodes.push(helloNode(chat, actions.send));
  }

  // A question in an earlier chat can no longer be answered.
  const choices = chat.isCurrent ? choicesNode(chat.messages, actions.send) : null;
  const last = liveRow ?? choices;
  return last === null ? nodes : [...nodes, last];
}

// The suggestions and the changes are cards, placed by their creation time.
function timelineNodes(agentId, chat, actions) {
  const items = [
    ...chat.messages.map(message => ({ time: message.timeUtc, node: messageNode(agentId, message) })),
    ...chat.suggestions.map(suggestion => ({ time: suggestion.createdUtc, node: suggestionNode(suggestion, actions.reload) })),
    ...chat.changes.map(change => ({ time: change.createdUtc, node: changeNode(change, actions.reload) }))
  ];

  return items
    .sort((first, second) => Date.parse(first.time) - Date.parse(second.time))
    .map(item => item.node);
}
