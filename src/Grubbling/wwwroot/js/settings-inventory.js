import { element, problemFrom } from "./dom.js";
import { grubNode } from "./grub.js";
import { groupNodes, runChange } from "./inventory-groups.js";
import { answerInventory, loadInventory, startInventory } from "./inventory.js";
import { dayAndMonth } from "./time.js";

// The "Get to know the home" page in Settings. A run reads the home and asks the AI about the devices it does not understand.
// Nothing changes a device here. An approved group only fills in the device's profile, and each group is approved by the user.

// A long list of concerns shows this many, and the rest open with a button.
const CONCERNS_SHOWN = 5;

// How often the page asks for progress while a run is going.
const POLL_MS = 2000;

// The noise kinds named on the counts line. The others are counted in the total only, so the line stays short.
const NOISE_NAMED = 6;

let pollTimer = null;

// The line under the page in the Settings index: not run, running, failed, or what the last run found.
export async function inventoryStatus() {
  const view = await loadInventory();
  if (view.state === "never") {
    return "Not run yet";
  }

  if (view.state === "running") {
    return "Running…";
  }

  if (view.state === "failed") {
    return "The last run failed";
  }

  return `${view.groupCount} groups, ${view.questions.length} questions, last run ${dayAndMonth(new Date(view.finishedUtc))}`;
}

export function showInventorySettings() {
  return renderPage(document.getElementById("inventory-body"));
}

// Reads the run and draws the page. While a run is going, the page asks again every few seconds, and stops when the
// page is no longer on screen.
async function renderPage(body) {
  stopPolling();
  try {
    const view = await loadInventory();
    body.replaceChildren(...pageNodes(view, () => renderPage(body)));
    if (view.state === "running" && pageIsShown()) {
      pollTimer = setTimeout(() => renderPage(body), POLL_MS);
    }
  } catch (error) {
    body.replaceChildren(problemFrom(error));
  }
}

function stopPolling() {
  clearTimeout(pollTimer);
  pollTimer = null;
}

function pageIsShown() {
  return !document.getElementById("settings-inventory").hidden;
}

function pageNodes(view, reload) {
  const nodes = [startRow(view, reload)];

  if (view.state === "running") {
    nodes.push(progressLine(view.progress));
  }

  if (view.state === "failed") {
    nodes.push(problemText(view.problem));
  }

  if (view.state === "done" && view.model) {
    nodes.push(element("p", "muted inventory-counts", `Made with ${view.model}`));
  }

  if (view.entityCount > 0) {
    nodes.push(element("p", "muted inventory-counts", countsText(view)));
  }

  nodes.push(...outageNodes(view.outages));
  nodes.push(...questionNodes(view, reload));
  nodes.push(...concernNodes(view.concerns));
  nodes.push(...groupNodes(view, reload));
  return nodes;
}

// The button starts a run. Without an AI there is nothing to ask, so the button waits and the reason is shown.
function startRow(view, reload) {
  const wrap = element("div");
  const button = element("button", "button button-filled", "Go through my devices");
  button.type = "button";
  button.disabled = view.state === "running" || !view.aiReady;

  const feedback = element("div", "card-feedback");
  button.addEventListener("click", () => runChange([button], feedback, () => startInventory(), reload));

  const actions = element("div", "actions");
  actions.append(button);
  wrap.append(actions, feedback);

  if (!view.aiReady) {
    wrap.append(element("p", "muted", "The AI is not set up. Add a provider and a model under AI first."));
  }

  return wrap;
}

function progressLine(progress) {
  const line = element("div", "inventory-says");
  const character = grubNode("layout", "think", 48);
  character.classList.add("grub-busy");
  const text = element("p", "inventory-progress", progressText(progress));
  text.setAttribute("role", "status");
  line.append(character, text);
  return line;
}

function progressText(progress) {
  if (!progress || progress.stage !== "asking") {
    return progress?.entities ? `Looking at ${progress.entities} entities…` : "Looking at your devices…";
  }

  return `Asking the AI (${progress.call} of ${progress.calls})…`;
}

function problemText(problem) {
  return element("p", "notice notice-error", problem);
}

// "214 entities, 131 left out as noise (update 40, signal strength 38, …)". The total is shown even when the kinds are cut.
function countsText(view) {
  const named = view.noise.slice(0, NOISE_NAMED).map(item => `${item.kind} ${item.count}`);
  const more = view.noise.length > NOISE_NAMED ? ", …" : "";
  const kinds = named.length > 0 ? ` (${named.join(", ")}${more})` : "";
  return `${view.entityCount} entities, ${view.noiseTotal} left out as noise${kinds}`;
}

// A mass outage is one warning, ahead of everything else, because it explains many single devices at once.
function outageNodes(outages) {
  if (outages.length === 0) {
    return [];
  }

  const list = element("ul", "problem-list");
  for (const text of outages) {
    list.append(element("li", "notice notice-warning", text));
  }

  return [element("p", "section-label", "Outages"), list];
}

// The questions come next, with one answer box under them, the same as the instruction card.
function questionNodes(view, reload) {
  if (view.questions.length === 0) {
    return [];
  }

  const list = element("ul", "question-list");
  for (const question of view.questions) {
    list.append(element("li", null, question.text));
  }

  const field = element("textarea", "field");
  field.rows = 3;
  field.placeholder = "Your answer";
  field.setAttribute("aria-label", "Your answer");
  const answer = element("div", "answer-row");
  answer.append(field);

  const button = element("button", "button button-filled", "Answer");
  button.type = "button";
  const feedback = element("div", "card-feedback");
  button.addEventListener("click", () => answerQuestions(field.value, button, feedback, reload));

  const actions = element("div", "actions");
  actions.append(button);
  const asking = element("div", "inventory-says");
  asking.append(grubNode("layout", "ask", 48), element("h3", "inventory-title", "Questions"));

  const box = element("div", "inventory-questions");
  box.append(asking, list, answer, actions, feedback);
  return [box];
}

async function answerQuestions(text, button, feedback, reload) {
  if (text.trim().length === 0) {
    feedback.replaceChildren(element("p", "notice notice-error", "Write an answer first."));
    return;
  }

  button.disabled = true;
  button.textContent = "Thinking…";
  feedback.replaceChildren();
  try {
    await answerInventory(text);
    await reload();
  } catch (error) {
    feedback.replaceChildren(problemFrom(error));
    button.disabled = false;
    button.textContent = "Answer";
  }
}

// Concerns are warnings, one line each. They do not change anything by themselves. A long list folds after a few.
function concernNodes(concerns) {
  if (concerns.length === 0) {
    return [];
  }

  const list = element("ul", "problem-list");
  const folded = [];
  concerns.forEach((concern, position) => {
    const item = element("li", "notice notice-warning", concern.text);
    if (position >= CONCERNS_SHOWN) {
      item.hidden = true;
      folded.push(item);
    }

    list.append(item);
  });

  const nodes = [element("p", "section-label", "Concerns"), list];
  if (folded.length > 0) {
    nodes.push(foldToggle(folded));
  }

  return nodes;
}

function foldToggle(folded) {
  const showText = `Show ${folded.length} more`;
  const toggle = element("button", "button", showText);
  toggle.type = "button";

  toggle.addEventListener("click", () => {
    const opening = folded[0].hidden;
    for (const item of folded) {
      item.hidden = !opening;
    }

    toggle.textContent = opening ? "Show fewer" : showText;
  });

  return toggle;
}
