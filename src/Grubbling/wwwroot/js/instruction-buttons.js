// The buttons of an instruction's page: what to do with it now, and apart from those, deleting it.
import { postJson, remove } from "./api.js";
import { element } from "./dom.js";
import { actionButton, pathOf, runAction } from "./instruction-actions.js";
import { goLiveButton, previewButton } from "./instruction-preview.js";

const READY = "ready";
const PAUSED = "paused";
const ACTIVE = "active";

// One button at most is filled: the next step the user is most likely to take.
export function actionsRow(context, changeButton) {
  const instruction = context.instruction;
  const row = element("div", "actions page-actions");

  if (instruction.status === READY || instruction.status === PAUSED) {
    const canPreview = Boolean(instruction.rule || instruction.goal);
    if (canPreview) {
      row.append(previewButton(context));
    }

    if (!instruction.previewOnly) {
      const look = canPreview ? "button" : "button button-filled";
      row.append(actionButton(context, "Activate", look, clicked => {
        runAction(context, clicked, () => postJson(pathOf(instruction, "activate")));
      }));
    }
  }

  if (instruction.status === ACTIVE) {
    if (instruction.previewOnly && !instruction.globalDryRun && !instruction.automationFlag) {
      row.append(goLiveButton(context));
    }

    row.append(actionButton(context, "Pause", "button", clicked => {
      runAction(context, clicked, () => postJson(pathOf(instruction, "pause")));
    }));
  }

  row.append(changeButton);
  return row;
}

export function dangerZone(context) {
  const zone = element("div", "danger-zone");
  zone.append(actionButton(context, "Delete", "button button-danger", clicked => {
    deleteInstruction(context, clicked);
  }));

  return zone;
}

function deleteInstruction(context, clicked) {
  if (!window.confirm("Delete this instruction?")) {
    return;
  }

  const backToList = () => (location.hash = `#instructions/${context.filterKey}`);
  runAction(context, clicked, () => remove(pathOf(context.instruction)), undefined, backToList);
}
