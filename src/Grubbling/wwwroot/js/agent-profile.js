// The profile of one agent, opened from its chat or from the Agents tab. It is the agent's one page: who it is, the
// buttons that run, edit, pause or delete it, how its last look back judged it, its runs with what they cost, and what
// it knows. The Chat button goes
// back to the thread. The notes are loaded by their own card.
import { chip, element, problemFrom } from "./dom.js";
import { loadAgent, loadRuns } from "./agent-api.js";
import { loadProviders, modelChoices } from "./providers.js";
import { loadDeviceNames, nameOf } from "./devices.js";
import { modelWords, scheduleLine, scopeWords, toolLabel } from "./agent-text.js";
import { modeWords, rightWords } from "./agent-act-text.js";
import { statusLabel, statusTint } from "./labels.js";
import { sectionBlock } from "./agent-view.js";
import { avatarNode, moodOf } from "./message-avatar.js";
import { showInMain } from "./message-pane.js";
import { notesCard } from "./agent-notes.js";
import { controlsNode } from "./agent-controls.js";
import { runsCard } from "./agent-runs-card.js";
import { reviewCard } from "./agent-review-card.js";

export function profileHash(agentId) {
  return `#messages/${encodeURIComponent(agentId)}/profile`;
}

export async function showProfile(agentId) {
  showInMain(element("p", "muted", "Loading…"));
  try {
    // The device names are read with the profile, so its events and rights can name the devices they are about.
    const [view, runs, providers] = await Promise.all([loadAgent(agentId), loadRuns(agentId), loadProviders(), loadDeviceNames()]);
    // The reader may have gone on to the chat meanwhile. Then this answer must not replace it.
    if (!isShowingProfile(agentId)) {
      return;
    }

    const profile = profileNode(view, modelChoices(providers));
    profile.append(reviewCard(view.agent, runs), runsCard(agentId, runs), notesCard(agentId));
    showInMain(profile);
  } catch (error) {
    if (isShowingProfile(agentId)) {
      showInMain(problemFrom(error));
    }
  }
}

function isShowingProfile(agentId) {
  return location.hash === profileHash(agentId);
}

function profileNode(view, choices) {
  const agent = view.agent;
  const profile = element("div", "profile");
  profile.append(profileHead(agent), controlsNode(agent, () => showProfile(agent.id)), whoCard(view, choices));
  return profile;
}

// The avatar, the name, the status and the Chat button. The back link only shows on a narrow screen.
function profileHead(agent) {
  const back = element("a", "back-link thread-back", "‹ Messages");
  back.href = "#messages";

  const head = element("div", "profile-head");
  const titles = element("div", "profile-titles");
  titles.append(element("span", "profile-name", agent.name), chip(statusLabel(agent.status), statusTint(agent.status)));

  const chat = element("a", "button button-filled", "Chat");
  chat.href = `#messages/${encodeURIComponent(agent.id)}`;

  head.append(avatarNode(agent.name, moodOf({ status: agent.status }), 56), titles, chat);
  const top = element("div", "profile-top");
  top.append(back, head);
  return top;
}

function whoCard(view, choices) {
  const agent = view.agent;
  const card = element("section", "card");
  card.append(cardHeader("Who"));

  const body = element("div", "card-body");
  body.append(
    sectionBlock("Mission", [element("blockquote", "made-quote mission", agent.mission)]),
    sectionBlock("When it runs", [element("p", "detail-line", scheduleLine(view, nameOf, new Date()))]),
    sectionBlock("What it may do", rightsNodes(agent, choices)),
    sectionBlock("Tools", [toolsNode(agent.tools)])
  );

  card.append(body);
  return card;
}

function cardHeader(title) {
  const header = element("div", "card-header");
  header.append(element("h2", "card-title", title));
  return header;
}

// The model, what it sees, the devices it may act on and how, and its limits.
function rightsNodes(agent, choices) {
  return [
    element("p", "detail-line", `Model: ${modelWords(agent.modelId, choices)}`),
    element("p", "detail-line", `Sees: ${scopeWords(agent.scope)}`),
    ...actLines(agent),
    element("p", "detail-line", `Up to ${agent.maxRunsPerDay} scheduled runs a day, and ${agent.maxToolCalls} tool calls a run.`)
  ];
}

// The devices the agent may act on, the way it acts, and the instructions it may pause or resume. None are shown for an agent without them.
function actLines(agent) {
  const lines = agent.actions.map(right => element("p", "detail-line", `Acts on ${rightWords(right, nameOf)}`));
  if (agent.actions.length > 0) {
    lines.push(element("p", "detail-line", `Acting: ${modeWords(agent.actMode)}`));
  }

  if (agent.instructions.length > 0) {
    const count = agent.instructions.length === 1 ? "1 instruction" : `${agent.instructions.length} instructions`;
    lines.push(element("p", "detail-line", `May pause or resume ${count}`));
  }

  return lines;
}

function toolsNode(names) {
  if (names.length === 0) {
    return element("p", "muted", "No tools");
  }

  const row = element("div", "agent-chips");
  row.append(...names.map(name => chip(toolLabel(name), "neutral")));
  return row;
}
