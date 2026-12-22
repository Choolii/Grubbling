// An automation that someone changed or deleted in Home Assistant, and the user's two choices about it.
import { postJson } from "./api.js";
import { element } from "./dom.js";
import { actionButton, pathOf, runAction } from "./instruction-actions.js";

// A rule that someone changed or deleted in Home Assistant. Grubbling waits for the user's choice before it touches it again.
export function flagSection(context) {
  const flag = context.instruction.automationFlag;
  const title = flag === "deleted" ? "Deleted in Home Assistant" : "Changed in Home Assistant";
  const node = element("div", "page-section");
  node.append(element("p", "section-label", title), element("p", "muted", flagText(flag)), flagRow(context));
  return node;
}

function flagText(flag) {
  if (flag === "deleted") {
    return "The automation was deleted in Home Assistant, so the rule is not running. Grubbling will not write it again until you choose.";
  }

  return "The automation was changed in Home Assistant. Grubbling will not overwrite it until you choose.";
}

// Two choices: take Grubbling's version back, or keep the version in Home Assistant and let go of the rule.
function flagRow(context) {
  const row = element("div", "actions");
  row.append(
    actionButton(context, "Use Grubbling's version", "button button-filled", clicked => {
      runAction(context, clicked, () => postJson(pathOf(context.instruction, "automation/restore")));
    }),
    actionButton(context, "Keep the Home Assistant version", "button", clicked => {
      keepHomeAssistantVersion(context, clicked);
    })
  );

  return row;
}

// Letting go removes the rule from Grubbling for good, so the user is asked first. The instruction is gone afterwards,
// so the page goes back to the list.
function keepHomeAssistantVersion(context, clicked) {
  const question = "Keep the automation as it is in Home Assistant? Grubbling will let go of it and remove this rule.";
  if (!window.confirm(question)) {
    return;
  }

  runAction(context, clicked, () => postJson(pathOf(context.instruction, "automation/let-go")), undefined, () => backToList(context.filterKey));
}

function backToList(filterKey) {
  location.hash = `#instructions/${filterKey}`;
}
