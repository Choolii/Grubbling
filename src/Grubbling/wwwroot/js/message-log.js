// What the chat shows between its header and the box: the messages and the cards in the order they were made, what the
// agent does right now, and the choices of a question that waits.
import { button, element } from "./dom.js";
import { avatarNode, moodOf } from "./message-avatar.js";
import { messageNode } from "./message-bubbles.js";
import { changeNode } from "./message-change.js";
import { choicesNode } from "./message-choices.js";
import { suggestionNode } from "./message-suggestion.js";

// The actions are what the thread does when the user presses something: reload, send, showEarlier and startNew.
export function headerNodes(agentId, chat, actions) {
  const back = element("a", "back-link thread-back", "‹ Messages");
  back.href = "#messages";

  // Grubbling itself has no profile page: it is not an agent the user sets up.
  const name = element(chat.main ? "span" : "a", "thread-name", chat.name);
  if (!chat.main) {
    name.href = `#messages/${encodeURIComponent(agentId)}/profile`;
  }

  const status = chat.busy
    ? element("span", "thread-status thread-typing", "typing…")
    : element("span", "thread-status", "");

  const titles = element("div", "thread-titles");
  titles.append(name, status);

  const startNew = button("New chat", () => actions.startNew(startNew));
  startNew.title = "Start again without what was said before. The earlier messages are kept.";
  startNew.disabled = chat.busy || chat.isNew;

  const mood = moodOf({ busy: chat.busy, lastMessage: chat.messages.at(-1) });
  return [back, avatarNode(chat.name, mood), titles, startNew];
}

// The live row is null when the agent is not working.
export function logNodes(agentId, chat, liveRow, actions) {
  const nodes = timelineNodes(agentId, chat, actions);
  if (nodes.length === 0 && liveRow === null) {
    nodes.push(element("p", "muted", helloWords(chat.main)));
  }

  if (chat.hasEarlier) {
    const earlier = button("Show earlier messages", actions.showEarlier);
    earlier.classList.add("thread-earlier");
    nodes.unshift(earlier);
  }

  const last = liveRow ?? choicesNode(chat.messages, actions.send);
  return last === null ? nodes : [...nodes, last];
}

function helloWords(isMain) {
  return isMain
    ? "Ask me anything about the home, such as “Why did the sauna not heat last night?” I can also change things, such as pausing an instruction, when you approve it."
    : "No messages yet. Say hello.";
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
