import { getJson, postJson } from "./api.js";
import { element, problemFrom } from "./dom.js";
import { loadDeviceNames } from "./devices.js";
import { grubNode } from "./grub.js";
import { instructionGrid } from "./instruction-list.js";
import { loadPlans } from "./instruction-next.js";
import { showInstructionPage } from "./instruction-page.js";
import { loadProviders, modelChoices } from "./providers.js";
import { clearWaiting, waitingNewText } from "./draft-handoff.js";
import { FILTERS, filterByKey, filterKeyOf } from "./instruction-filters.js";
import { fillSubTabs } from "./sub-tabs.js";

// The Instructions tab: a list with a filter row, and a page for one instruction. The New button opens the box for a new
// instruction, which is closed until it is wanted. The list and the chosen filter are kept, so the page's back link
// returns to the same filter.
let instructions = [];
let chosen = "all";

export function initInstructions() {
  document.getElementById("new-form").addEventListener("submit", sendNewInstruction);
  document.getElementById("new-button").addEventListener("click", toggleNewBox);
  document.getElementById("new-mark").append(grubNode("brand", "awake", 40));
}

// "#instructions/<filter>" is the list. "#instructions/<filter>/<id>" is the page of one instruction.
export async function showInstructions(sub, id) {
  chosen = filterKeyOf(sub);
  if (id) {
    showView("page");
    await loadDeviceNames();
    await showInstructionPage(chosen, id);
    return;
  }

  showView("list");
  await loadDeviceNames();
  await loadDraftChoices();
  if (prefillNewText()) {
    setNewBox(true);
  }

  await loadList();
}

// The filter row and the New box belong to the list, so they are hidden on a page. Only one of the list and the page shows.
function showView(view) {
  const onList = view === "list";
  document.getElementById("instruction-bar").hidden = !onList;
  document.getElementById("instruction-list").hidden = !onList;
  document.getElementById("instruction-page").hidden = onList;
  if (!onList) {
    setNewBox(false);
  }
}

// A suggestion from the Yesterday card for a new instruction fills the box, so the user sees it before pressing Send.
// Returns true when there was one, so the box opens with it.
function prefillNewText() {
  const text = waitingNewText();
  if (text === "") {
    return false;
  }

  // The box holds it from here. Forgetting it lets the user edit it, or send the same wish from Home once more.
  clearWaiting();
  document.getElementById("new-text").value = text;
  return true;
}

function toggleNewBox() {
  setNewBox(document.getElementById("new-box").hidden);
}

function setNewBox(open, focus = true) {
  document.getElementById("new-box").hidden = !open;
  document.getElementById("new-button").setAttribute("aria-expanded", String(open));
  if (open && focus) {
    document.getElementById("new-text").focus();
  }
}

// The "Draft with" choice lists the models, and only shows when there are two or more. With one, the drafting model drafts.
async function loadDraftChoices() {
  const select = document.getElementById("draft-with");
  const row = document.getElementById("draft-with-row");
  try {
    const data = await loadProviders();
    const choices = modelChoices(data);
    select.replaceChildren(...choices.map(choiceFor));
    select.value = data.jobs.draftModelId ?? "";
    row.hidden = choices.length < 2;
  } catch (error) {
    document.getElementById("new-feedback").replaceChildren(problemFrom(error));
  }
}

function choiceFor(choice) {
  const option = element("option", null, choice.label);
  option.value = choice.id;
  return option;
}

// The AI drafts the instruction, which can take a while on a local model. The button says so while it waits.
async function sendNewInstruction(event) {
  event.preventDefault();

  const field = document.getElementById("new-text");
  const feedback = document.getElementById("new-feedback");
  const button = document.getElementById("send-button");
  const providerId = document.getElementById("draft-with").value || null;

  feedback.replaceChildren(draftingNote());
  setSending(button, true);
  try {
    const created = await postJson("api/instructions", { text: field.value, providerId });
    field.value = "";
    feedback.replaceChildren();
    setNewBox(false);
    await showCreated(created);
  } catch (error) {
    feedback.replaceChildren(problemFrom(error));
  } finally {
    setSending(button, false);
  }
}

// The draft's own page shows what was made, or what the AI asks, so the user lands there.
async function showCreated(created) {
  if (created?.id) {
    location.hash = `#instructions/${chosen}/${encodeURIComponent(created.id)}`;
    return;
  }

  await loadList();
}

function draftingNote() {
  const note = element("div", "drafting");
  note.setAttribute("role", "status");
  const mark = grubNode("brand", "think", 40);
  mark.classList.add("grub-busy");
  note.append(mark, element("p", "muted", "The crew is drafting it. This can take a while."));
  return note;
}

function setSending(button, sending) {
  button.disabled = sending;
  button.textContent = sending ? "Thinking…" : "Send";
}

// Reads the list, then draws the filter row with its counts and the rows of the chosen filter.
async function loadList() {
  const list = document.getElementById("instruction-list");
  try {
    const [found, plans] = await Promise.all([getJson("api/instructions"), loadPlans()]);
    instructions = found;
    drawFilters();
    list.replaceChildren(...rowsFor(instructionsShown(), plans));

    // With nothing to list, writing the first one is the thing to do. Not focused, so a phone keyboard stays down.
    if (instructions.length === 0) {
      setNewBox(true, false);
    }
  } catch (error) {
    list.replaceChildren(problemFrom(error));
  }
}

function drawFilters() {
  const items = FILTERS.map(filter => ({
    key: filter.key,
    label: `${filter.label} ${instructions.filter(filter.keeps).length}`,
    href: `#instructions/${filter.key}`
  }));

  fillSubTabs(document.getElementById("instruction-filters"), items, chosen);
}

function instructionsShown() {
  return instructions.filter(filterByKey(chosen).keeps);
}

// "No instructions yet" is about the whole list. An empty filter says which kind has none.
function rowsFor(shown, plans) {
  if (instructions.length === 0) {
    return [element("p", "muted", "No instructions yet. Press New to write one.")];
  }

  if (shown.length === 0) {
    return [element("p", "muted", `No ${filterByKey(chosen).label.toLowerCase()} yet.`)];
  }

  return [instructionGrid(shown, chosen, plans)];
}
