// Another instruction changes the same device, so the two may fight over it. Merging puts this instruction's text after
// the other's, drafts the two as one, and deletes this one. The page then opens the merged instruction, for the user to
// read before switching it on.
import { postJson } from "./api.js";
import { element } from "./dom.js";
import { actionButton, pathOf, runAction } from "./instruction-actions.js";

// One line per other instruction, with its button. Null when no other instruction shares a device.
export function mergeSection(context) {
  const others = distinctById(context.instruction.sameDevice ?? []);
  if (others.length === 0) {
    return null;
  }

  const content = element("div", "page-section");
  content.append(element("p", "section-label", "Same device"));

  for (const other of others) {
    content.append(mergeLine(context, other));
  }

  return content;
}

function mergeLine(context, other) {
  const line = element("div");
  const text = `${other.entityId} is also changed by "${other.name}". Merge this instruction into it, so one instruction ` +
    "steers the device. Where they disagree, this one wins.";

  const button = actionButton(context, "Merge into it", "button", clicked => {
    runAction(context, clicked, () => merge(context, other), "Merging…", () => openMerged(context, other));
  });

  line.append(element("p", "detail-line", text), button);
  return line;
}

function merge(context, other) {
  return postJson(pathOf(context.instruction, "merge"), { intoId: other.id });
}

// This instruction is gone after the merge, so the page moves to the one it was merged into.
function openMerged(context, other) {
  location.hash = `#instructions/${context.filterKey}/${encodeURIComponent(other.id)}`;
}

// A device shared twice with the same instruction gives two entries, but one button is enough.
function distinctById(others) {
  const seen = new Set();
  return others.filter(other => {
    if (seen.has(other.id)) {
      return false;
    }

    seen.add(other.id);
    return true;
  });
}
