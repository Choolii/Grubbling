// The page of one instruction: its name and chips, then the sections in the order the user needs them. Each action reloads
// this page. Delete, and letting go of an automation, remove the instruction, so they go back to the list instead.
import { getJson, postJson } from "./api.js";
import { chip, element, problemFrom } from "./dom.js";
import { loadDayPlan } from "./day-plan.js";
import { answerSection, changeSection } from "./instruction-answer.js";
import { actionsRow, dangerZone } from "./instruction-buttons.js";
import { editParts } from "./instruction-edit.js";
import { actionContext } from "./instruction-actions.js";
import { lazyBlock, section, whatItDoes } from "./instruction-does.js";
import { flagSection } from "./instruction-flag.js";
import { kindChipLabel, rowName } from "./instruction-list.js";
import { madeSection } from "./instruction-made.js";
import { mergeSection } from "./instruction-merge.js";
import { previewLines } from "./instruction-preview.js";
import { lessonsSection } from "./adjustment-lessons.js";
import { handbookLink } from "./instruction-handbook.js";
import { statusLabel, statusTint } from "./labels.js";
import { kindOf } from "./instruction-structure.js";

const ACTIVE = "active";
const NEEDS_INFO = "needs_info";

// The two warnings about a goal's device, as GoalChecks words them. A goal warning with one of these gets a link to the
// device's settings. Keep these in step with GoalChecks.DeviceWarnings.
const DEVICE_WARNING_PARTS = ["is not marked as shiftable", "has no power draw set"];

// Shows the instruction with this id. filterKey is the filter the list was on, so the back link returns to the same filter.
// A failure shows in the page, and the back link still works.
export async function showInstructionPage(filterKey, id) {
  const page = document.getElementById("instruction-page");
  try {
    const [instruction, dayPlan] = await Promise.all([
      getJson(`api/instructions/${encodeURIComponent(id)}`),
      loadDayPlan().catch(error => {
        // The day plan is extra on an adjustment. A failed read must not hide the instruction itself.
        console.error(error);
        return null;
      })
    ]);
    page.replaceChildren(backLink(filterKey), pageCard(instruction, filterKey, dayPlan));
  } catch (error) {
    page.replaceChildren(backLink(filterKey), problemFrom(error));
  }
}

function backLink(filterKey) {
  const link = element("a", "back-link", "‹ Instructions");
  link.href = `#instructions/${filterKey}`;
  return link;
}

function pageCard(instruction, filterKey, dayPlan) {
  const context = actionContext(instruction, () => showInstructionPage(filterKey, instruction.id));
  context.filterKey = filterKey;

  const card = element("article", "card card-wide");
  card.append(cardHeader(instruction), cardBody(context, dayPlan));
  return card;
}

function cardHeader(instruction) {
  const header = element("div", "card-header instruction-header");

  const chips = element("div", "page-chips");
  chips.append(chip(statusLabel(instruction.status), statusTint(instruction.status)));
  if (instruction.previewOnly) {
    chips.append(chip("Preview", "warning"));
  }

  const kind = kindChipLabel(instruction);
  if (kind !== null) {
    chips.append(chip(kind, "neutral"));
  }

  header.append(chips, element("h2", "page-title", rowName(instruction)));
  return header;
}

// The order is what the user needs: anything that waits for them, what will happen, what stands in the way, then the
// buttons. History and details follow, and Delete is last and apart.
function cardBody(context, dayPlan) {
  const instruction = context.instruction;
  const body = element("div", "card-body");
  const add = node => node && body.append(node);

  if (instruction.automationFlag) {
    add(flagSection(context));
  }

  if (instruction.status === NEEDS_INFO) {
    add(section("Needs your answer", [answerSection(context)]));
    add(storageReview(instruction));
  }

  if (kindOf(instruction) !== null) {
    add(whatItDoes(context, dayPlan));
  }

  add(problemsSection(instruction));

  // The Change box sits right under the buttons, so it opens where the user just clicked.
  const edit = editParts(context);
  body.append(actionsRow(context, edit.button), context.feedback, edit.box);
  add(changeSection(context));

  if (instruction.previewOnly && instruction.status === ACTIVE) {
    add(previewSection(instruction));
  }

  if (instruction.adjustment) {
    body.append(handbookLink(instruction.adjustment.entityId), lessonsSection(instruction.id));
  }

  add(mergeSection(context));
  body.append(madeSection(instruction), dangerZone(context));
  return body;
}

function previewSection(instruction) {
  const lines = [element("p", "muted", "Preview follows your home's conditions and simulates device calls.")];
  if (instruction.globalDryRun) {
    lines.push(element("p", "muted", "To go live, turn off dry run in the add-on configuration."));
  }

  lines.push(lazyBlock(() => previewLines(instruction)));
  return section("Preview activity", lines);
}

function storageReview(instruction) {
  const content = element("div", "page-section");
  const feedback = element("div");
  const button = element("button", "button", "Review storage and suggest entities");
  button.type = "button";
  button.addEventListener("click", async () => {
    button.disabled = true;
    feedback.replaceChildren(element("p", "muted", "Reviewing storage…"));
    try {
      const result = await postJson(`api/instructions/${encodeURIComponent(instruction.id)}/storage-suggestions`);
      feedback.replaceChildren(element("p", "", result.problem || result.summary || "Review finished."));
      if (result.status !== "failed") {
        const link = element("a", "", "Review suggestions on Home");
        link.href = "#home";
        feedback.append(link);
      }
    } catch (error) {
      feedback.replaceChildren(problemFrom(error));
    } finally {
      button.disabled = false;
    }
  });
  content.append(button, feedback);
  return content;
}


// The problems block activation, the warnings do not, and an automation error is shown with them. Nothing when there are none.
function problemsSection(instruction) {
  const list = element("ul", "problem-list");
  for (const text of instruction.problems) {
    list.append(element("li", "notice notice-error", text));
  }

  for (const text of instruction.warnings) {
    list.append(warningItem(instruction, text));
  }

  if (instruction.automationError) {
    list.append(element("li", "notice notice-error", instruction.automationError));
  }

  if (list.children.length === 0) {
    return null;
  }

  return section("Problems and warnings", [list]);
}

// A goal's warning about its device gets a link, so the fix is one tap away.
function warningItem(instruction, text) {
  const item = element("li", "notice notice-warning", text);
  if (instruction.goal && isDeviceWarning(text)) {
    item.append(" ", deviceLink(instruction.goal.entityId));
  }

  return item;
}

function isDeviceWarning(text) {
  return DEVICE_WARNING_PARTS.some(part => text.includes(part));
}

// The link opens the Devices page of Settings with this device's form open. The hash carries the entity id.
function deviceLink(entityId) {
  const link = element("a", "device-link", "Open device settings");
  link.href = `#settings/devices/${entityId}`;
  return link;
}
