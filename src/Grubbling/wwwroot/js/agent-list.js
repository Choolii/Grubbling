// The list of agents, shown as a crew: the built-in ones, the user's own, and the ready-made ones that can be added.
import { chip, element, problemFrom } from "./dom.js";
import { kindOf } from "./grub.js";
import { statusLabel, statusTint } from "./labels.js";
import { addReadyMadeAgent, loadAgents, loadBuiltInAgents, loadReadyMadeAgents } from "./agent-api.js";
import { renderView } from "./agent-view.js";
import { builtInCard } from "./agent-built-in.js";
import { crewCard, crewLine } from "./agent-crew.js";
import { profileHash } from "./agent-profile.js";
import { runWhen, scheduleLine } from "./agent-text.js";
import { loadDeviceNames, nameOf } from "./devices.js";

// An agent may be given tools that act, so the sentence says who decides that.
const DESCRIPTION = "An agent is an AI that looks at your home on a schedule and tells you what it sees. "
  + "It changes nothing in your home unless you allow it.";

export async function showList() {
  const [views, builtIn, readyMade] = await Promise.all([loadAgents(), loadBuiltInAgents(), loadReadyMadeAgents(), loadDeviceNames()]);
  const now = new Date();
  const own = views.map(view => agentCard(view, now));
  renderView(
    listHeader(),
    element("p", "muted crew-intro", DESCRIPTION),
    group("Built in", builtIn.map(entry => builtInCard(entry, now))),
    group("Your agents", own, "No agents of your own yet. Press New agent, or add a ready-made one."),
    group("Ready-made", readyMade.map(readyMadeCard))
  );
}

function listHeader() {
  const header = element("div", "crew-header");
  const button = element("button", "button button-filled", "New agent");
  button.type = "button";
  button.addEventListener("click", () => {
    location.hash = "#agents/new";
  });

  header.append(element("h2", "page-title", "Agents"), button);
  return header;
}

function group(title, cards, empty) {
  const section = element("section", "crew-group");
  section.append(element("h3", "card-title", title));
  if (cards.length === 0) {
    section.append(element("p", "muted", empty ?? ""));
    return section;
  }

  const grid = element("div", "crew");
  grid.append(...cards);
  section.append(grid);
  return section;
}

function agentCard(view, now) {
  const agent = view.agent;
  return crewCard({
    href: profileHash(agent.id),
    kind: kindOf({ name: agent.name }),
    mood: agent.status === "paused" ? "sleep" : "awake",
    name: agent.name,
    side: chip(statusLabel(agent.status), statusTint(agent.status)),
    lines: [
      crewLine("crew-what", agent.mission),
      crewLine("crew-fact", scheduleLine(view, nameOf, now)),
      lastRunLine(view, now)
    ]
  });
}

// A failed run is marked with a warning chip on its own line, so the rest of the card stays as it is.
function lastRunLine(view, now) {
  if (!view.lastRunUtc) {
    return crewLine("crew-fact", "No run yet");
  }

  const when = runWhen(new Date(view.lastRunUtc), now);
  if (view.lastRunStatus === "failed") {
    const line = element("p", "crew-fact");
    line.append(chip(`Last run ${when} failed`, "warning"));
    return line;
  }

  const summary = view.lastRunSummary ? `: ${view.lastRunSummary}` : "";
  return crewLine("crew-fact crew-last", `Last run ${when}${summary}`);
}

// The agents written ready for any home, each with a button that adds it and opens it, so the user can read its mission.
function readyMadeCard(entry) {
  const button = element("button", "button", "Add");
  button.type = "button";
  const card = crewCard({
    kind: kindOf({ name: entry.name }),
    name: entry.name,
    side: button,
    lines: [crewLine("crew-what", entry.description)]
  });

  button.addEventListener("click", async () => {
    button.disabled = true;
    try {
      const view = await addReadyMadeAgent(entry.key);
      location.hash = profileHash(view.agent.id);
    } catch (error) {
      button.disabled = false;
      card.append(problemFrom(error));
    }
  });

  return card;
}
