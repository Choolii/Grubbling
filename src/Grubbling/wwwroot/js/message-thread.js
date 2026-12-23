// The chat with one agent: its header, the bubbles, and the box for a new message. While the chat is on screen it polls
// the thread: every 4 seconds while the user waits for an answer, and every 30 seconds otherwise. While the agent works, it
// polls what the agent does right now instead, more than once a second.
import { getJson, postJson } from "./api.js";
import { element, problemFrom } from "./dom.js";
import { avatarNode, moodOf } from "./message-avatar.js";
import { messagesOnScreen, showInMain } from "./message-pane.js";
import { countedBox } from "./message-controls.js";
import { messageNode } from "./message-bubbles.js";
import { liveNode } from "./message-steps.js";
import { suggestionNode } from "./message-suggestion.js";
import { changeNode, isRunning } from "./message-change.js";
import { refreshChatList } from "./messages-list.js";
import { refreshMessagesBadge } from "./tab-badge.js";

const LIVE_MS = 700;
const FAST_MS = 4000;
const SLOW_MS = 30000;
const MAX_LENGTH = 2000;
// How close to the bottom counts as "at the bottom", so the log keeps following the newest message.
const NEAR_BOTTOM_PX = 40;

const NOTHING_LIVE = { busy: true, canStop: false, items: [] };

// The chat that is open. Only one is open at a time. Its state lives here, so the draft and the scroll survive a visit to
// the profile.
let current = null;

// Opens the chat with one agent. The same chat is shown again when the user comes back from the profile.
export function showThread(agentId) {
  if (current === null || current.agentId !== agentId) {
    current = newThread(agentId);
  }

  showInMain(current.pane);
  loadThread(current);
}

function newThread(agentId) {
  const parts = buildPane();
  const thread = {
    agentId,
    ...parts,
    data: null,
    live: NOTHING_LIVE,
    liveSignature: "",
    liveRow: null,
    signature: "",
    pinned: true,
    lastCount: -1,
    sends: 0,
    sending: false,
    timer: null
  };

  thread.log.addEventListener("scroll", () => {
    thread.pinned = isNearBottom(thread.log);
  });

  thread.input.addEventListener("input", () => updateSendButton(thread));
  thread.input.addEventListener("keydown", event => onComposerKey(event, thread));
  thread.send.addEventListener("click", () => sendMessage(thread));
  thread.stop.addEventListener("click", () => stopAgent(thread));
  return thread;
}

// The fixed parts of the chat. The header and the log are drawn again on each change, and the box stays as it is.
function buildPane() {
  const pane = element("div", "thread");
  const header = element("div", "thread-header");
  const loadNotice = element("div", "thread-notice");
  const log = element("div", "thread-log");
  const sendNotice = element("div", "thread-notice");

  const field = countedBox({ maxLength: MAX_LENGTH, placeholder: "Write a message", rows: 2 });
  const send = element("button", "button button-filled", "Send");
  send.type = "button";
  send.disabled = true;

  const composer = element("div", "thread-composer");
  const stop = element("button", "button", "Stop");
  stop.type = "button";
  stop.hidden = true;

  composer.append(field.wrap, stop, send);
  pane.append(header, loadNotice, log, sendNotice, composer);
  return { pane, header, loadNotice, log, sendNotice, input: field.box, stop, send };
}

async function loadThread(thread) {
  const sendsAtStart = thread.sends;
  try {
    const data = await getJson(messagesPath(thread.agentId));
    // A send that started meanwhile wins: this answer may be older than the message being saved.
    if (isLive(thread) && sendsAtStart === thread.sends && !thread.sending) {
      thread.loadNotice.replaceChildren();
      applyThread(thread, data);
    }
  } catch (error) {
    if (isLive(thread)) {
      thread.loadNotice.replaceChildren(problemFrom(error));
    }
  }

  if (isLive(thread)) {
    scheduleNext(thread);
  }
}

// The chat keeps polling only while it is on screen. Going to another tab or to the profile stops it.
function isLive(thread) {
  return current === thread && thread.pane.isConnected && messagesOnScreen();
}

function scheduleNext(thread) {
  clearTimeout(thread.timer);
  const busy = thread.data !== null && thread.data.busy;
  const next = busy ? loadLive : loadThread;
  thread.timer = setTimeout(() => {
    if (isLive(thread)) {
      next(thread);
    }
  }, busy ? LIVE_MS : pollDelay(thread.data));
}

// Reads what the agent does right now. When it has finished, the thread is read again, with the reply in it.
async function loadLive(thread) {
  try {
    const live = await getJson(livePath(thread.agentId));
    if (!isLive(thread)) {
      return;
    }

    thread.loadNotice.replaceChildren();
    if (!live.busy) {
      loadThread(thread);
      return;
    }

    applyLive(thread, live);
  } catch (error) {
    if (isLive(thread)) {
      thread.loadNotice.replaceChildren(problemFrom(error));
    }
  }

  if (isLive(thread)) {
    scheduleNext(thread);
  }
}

function applyLive(thread, live) {
  thread.live = live;
  updateStopButton(thread);

  const signature = JSON.stringify(live);
  if (signature === thread.liveSignature || thread.liveRow === null) {
    return;
  }

  const stick = thread.pinned;
  const row = liveNode(thread.data.name, live);
  thread.liveSignature = signature;
  thread.liveRow.replaceWith(row);
  thread.liveRow = row;
  if (stick) {
    thread.log.scrollTop = thread.log.scrollHeight;
  }
}

async function stopAgent(thread) {
  thread.stop.disabled = true;
  thread.sendNotice.replaceChildren();
  try {
    await postJson(`${livePath(thread.agentId)}/stop`);
  } catch (error) {
    if (current === thread) {
      thread.sendNotice.replaceChildren(problemFrom(error));
    }
  }
}

// Shown only while there is a chat run to stop. A scheduled run of the agent is not stopped from here.
function updateStopButton(thread) {
  const canStop = thread.data !== null && thread.data.busy && thread.live.canStop;
  if (canStop && thread.stop.hidden) {
    thread.stop.disabled = false;
  }

  thread.stop.hidden = !canStop;
}

// Four seconds while the user is waiting for an answer, thirty seconds otherwise.
function pollDelay(data) {
  if (!data) {
    return FAST_MS;
  }

  const last = data.messages.at(-1);
  const waitingForAnswer = last !== undefined && last.from === "user";
  return waitingForAnswer || data.changes.some(isRunning) ? FAST_MS : SLOW_MS;
}

// Draws the thread when it has changed. The chats list and the tab badge are refreshed when the number of messages changes,
// because reading the thread marks its messages as read.
function applyThread(thread, data) {
  thread.data = data;
  if (!data.busy) {
    thread.live = NOTHING_LIVE;
  }

  updateStopButton(thread);
  const signature = JSON.stringify(data);
  if (signature !== thread.signature) {
    const stick = thread.pinned;
    thread.signature = signature;
    drawThread(thread, data);
    if (stick) {
      thread.log.scrollTop = thread.log.scrollHeight;
    }
  }

  updateSendButton(thread);
  if (data.messages.length !== thread.lastCount) {
    thread.lastCount = data.messages.length;
    refreshChatList();
    refreshMessagesBadge();
  }
}

function drawThread(thread, data) {
  thread.header.replaceChildren(...headerNodes(thread.agentId, data));
  thread.log.replaceChildren(...logNodes(thread, data));
}

function headerNodes(agentId, data) {
  const back = element("a", "back-link thread-back", "‹ Messages");
  back.href = "#messages";

  // Grubbling itself has no profile page: it is not an agent the user sets up.
  const name = element(data.main ? "span" : "a", "thread-name", data.name);
  if (!data.main) {
    name.href = `#messages/${encodeURIComponent(agentId)}/profile`;
  }

  const status = data.busy
    ? element("span", "thread-status thread-typing", "typing…")
    : element("span", "thread-status", "");

  const titles = element("div", "thread-titles");
  titles.append(name, status);
  const mood = moodOf({ busy: data.busy, lastMessage: data.messages.at(-1) });
  return [back, avatarNode(data.name, mood), titles];
}

// The messages, the suggestions and the changes in the order they were made. The last two are cards, placed by their creation time.
function logNodes(thread, data) {
  const nodes = timelineNodes(thread, data);
  thread.liveRow = null;
  if (data.busy) {
    thread.liveRow = liveNode(data.name, thread.live);
    thread.liveSignature = JSON.stringify(thread.live);
    nodes.push(thread.liveRow);
  }

  if (nodes.length === 0) {
    const hello = data.main
      ? "Ask me anything about the home, such as \u201cWhy did the sauna not heat last night?\u201d I can also change things, such as pausing an instruction, when you approve it."
      : "No messages yet. Say hello.";
    nodes.push(element("p", "muted", hello));
  }

  return nodes;
}

function timelineNodes(thread, data) {
  const items = [
    ...data.messages.map(message => ({ time: message.timeUtc, node: messageNode(message) })),
    ...data.suggestions.map(suggestion => ({
      time: suggestion.createdUtc,
      node: suggestionNode(suggestion, () => loadThread(thread))
    })),
    ...data.changes.map(change => ({
      time: change.createdUtc,
      node: changeNode(change, () => loadThread(thread))
    }))
  ];

  return items
    .sort((first, second) => Date.parse(first.time) - Date.parse(second.time))
    .map(item => item.node);
}

async function sendMessage(thread) {
  const text = thread.input.value.trim();
  if (text === "" || thread.data === null || thread.sending) {
    return;
  }

  thread.sends += 1;
  thread.sending = true;
  thread.sendNotice.replaceChildren();
  updateSendButton(thread);
  try {
    const saved = await postJson(messagesPath(thread.agentId), { text });
    if (current === thread) {
      acceptSent(thread, saved, text);
    }
  } catch (error) {
    if (current === thread) {
      thread.sendNotice.replaceChildren(problemFrom(error));
    }
  } finally {
    thread.sending = false;
    updateSendButton(thread);
  }
}

// The saved message shows at once. The text is cleared only when the user has not typed anything new meanwhile.
function acceptSent(thread, saved, text) {
  if (thread.input.value.trim() === text) {
    thread.input.value = "";
    thread.input.dispatchEvent(new Event("input"));
  }

  thread.pinned = true;
  applyThread(thread, { ...thread.data, busy: true, messages: [...thread.data.messages, saved] });
  scheduleNext(thread);
}

function onComposerKey(event, thread) {
  if (event.key !== "Enter" || event.shiftKey || event.isComposing) {
    return;
  }

  event.preventDefault();
  sendMessage(thread);
}

function updateSendButton(thread) {
  const empty = thread.input.value.trim() === "";
  thread.send.disabled = empty || thread.sending || thread.data === null;
}

function isNearBottom(log) {
  return log.scrollHeight - log.scrollTop - log.clientHeight < NEAR_BOTTOM_PX;
}

function livePath(agentId) {
  return `api/agents/${encodeURIComponent(agentId)}/live`;
}

function messagesPath(agentId) {
  return `api/agents/${encodeURIComponent(agentId)}/messages`;
}
