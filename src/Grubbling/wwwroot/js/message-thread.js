// The chat with one agent: its header, the messages, and the box for a new message. While the chat is on screen it polls
// the thread: every 4 seconds while the user waits for an answer, and every 30 seconds otherwise. While the agent works, it
// polls what the agent does right now instead, more than once a second.
import { getJson, postJson } from "./api.js";
import { problemFrom } from "./dom.js";
import { CURRENT, LIST, conversationList, visibleChat } from "./conversation.js";
import { messagesOnScreen, showInMain } from "./message-pane.js";
import { historyNode } from "./message-history.js";
import { buildPane } from "./message-layout.js";
import { headerNodes, logNodes } from "./message-log.js";
import { liveNode } from "./message-steps.js";
import { isRunning } from "./message-change.js";
import { refreshChatList } from "./messages-list.js";
import { refreshMessagesBadge } from "./tab-badge.js";

const LIVE_MS = 400;
const FAST_MS = 4000;
const SLOW_MS = 30000;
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
  const parts = buildPane({
    send: () => sendWritten(thread),
    stop: () => stopAgent(thread),
    jump: () => jumpToNewest(thread),
    showCurrent: () => openView(thread, CURRENT)
  });
  const thread = {
    agentId,
    ...parts,
    data: null,
    live: NOTHING_LIVE,
    liveSignature: "",
    liveRow: null,
    signature: "",
    // The conversation on screen, or the list of them (see conversation.js).
    view: CURRENT,
    // Whether the user has opened the finished steps of the live view, which is drawn again all the time.
    liveFold: { open: false },
    pinned: true,
    lastCount: -1,
    sends: 0,
    sending: false,
    timer: null
  };

  thread.log.addEventListener("scroll", () => followScroll(thread));

  thread.input.addEventListener("input", () => {
    updateSendButton(thread);
    // The box may have grown over the newest message.
    if (thread.pinned) {
      jumpToNewest(thread);
    }
  });

  thread.input.addEventListener("keydown", event => onComposerKey(event, thread));
  return thread;
}

function followScroll(thread) {
  thread.pinned = isNearBottom(thread.log);
  thread.jump.hidden = thread.pinned;
}

function jumpToNewest(thread) {
  thread.log.scrollTop = thread.log.scrollHeight;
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
  const row = liveNode(thread.data.name, live, thread.liveFold);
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

// Shown only while there is a chat run to stop. It takes the place of the send button until the user writes something. A scheduled run of the agent is not stopped from here.
function updateStopButton(thread) {
  const canStop = thread.data !== null && thread.data.busy && thread.live.canStop;
  if (canStop && thread.stop.hidden) {
    thread.stop.disabled = false;
  }

  thread.stop.hidden = !canStop;
  thread.send.hidden = canStop && thread.input.value.trim() === "";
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
  const chat = visibleChat(data, thread.view);
  const isList = thread.view === LIST;
  const actions = {
    reload: () => loadThread(thread),
    send: text => sendMessage(thread, text),
    toggleList: () => openView(thread, isList ? CURRENT : LIST),
    startNew: pressed => startNewChat(thread, pressed)
  };

  const showsLive = data.busy && chat.isCurrent && !isList;
  thread.liveRow = showsLive ? liveNode(data.name, thread.live, thread.liveFold) : null;
  thread.liveSignature = JSON.stringify(thread.live);
  thread.header.replaceChildren(...headerNodes(thread.agentId, chat, isList, actions));
  thread.log.replaceChildren(...(isList
    ? [historyNode(conversationList(data.messages), id => openView(thread, id))]
    : logNodes(thread.agentId, chat, thread.liveRow, actions)));

  // Only the current chat can be written in. The agent does not see the earlier ones.
  thread.composer.hidden = isList || !chat.isCurrent;
  thread.readBar.hidden = !thread.composer.hidden;
}

// Another conversation, or the list of them. The current one opens at its end, and the others at their start.
function openView(thread, view) {
  thread.view = view;
  drawThread(thread, thread.data);
  thread.log.scrollTop = view === CURRENT ? thread.log.scrollHeight : 0;
  followScroll(thread);
}

// The agent no longer sees what was said before. Nothing is deleted.
async function startNewChat(thread, pressed) {
  pressed.disabled = true;
  thread.sendNotice.replaceChildren();
  try {
    await postJson(`api/agents/${encodeURIComponent(thread.agentId)}/conversations`);
    thread.view = CURRENT;
    thread.pinned = true;
  } catch (error) {
    pressed.disabled = false;
    thread.sendNotice.replaceChildren(problemFrom(error));
    return;
  }

  if (isLive(thread)) {
    loadThread(thread);
    thread.input.focus();
  }
}

function sendWritten(thread) {
  const text = thread.input.value.trim();
  if (text !== "") {
    sendMessage(thread, text);
  }
}

// Answers whether the message was sent. The user wrote it in the box or picked it with the choices of a question.
async function sendMessage(thread, text) {
  if (thread.data === null || thread.sending) {
    return false;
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

    return true;
  } catch (error) {
    if (current === thread) {
      thread.sendNotice.replaceChildren(problemFrom(error));
    }

    return false;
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
  thread.liveFold.open = false;
  applyThread(thread, { ...thread.data, busy: true, messages: [...thread.data.messages, saved] });
  scheduleNext(thread);
}

function onComposerKey(event, thread) {
  if (event.key !== "Enter" || event.shiftKey || event.isComposing) {
    return;
  }

  event.preventDefault();
  sendWritten(thread);
}

function updateSendButton(thread) {
  const empty = thread.input.value.trim() === "";
  thread.send.disabled = empty || thread.sending || thread.data === null;
  updateStopButton(thread);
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
