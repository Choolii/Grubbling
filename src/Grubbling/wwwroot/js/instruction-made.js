// "How it was made": the steps from the user's words to the structured instruction, then what Grubbling checked before it
// could be switched on, and the automation that runs it. Everything comes from the stored instruction. The AI is not asked again.
import { getJson } from "./api.js";
import { element, problemFrom } from "./dom.js";
import { kindOf, structureOf } from "./instruction-structure.js";
import { dayAndClock } from "./time.js";

// The checks Grubbling runs for each kind before it can be switched on. When none of them found anything, each one shows a tick.
const CHECKS = {
  rule: ["The devices exist", "The services are allowed", "No device is protected", "No conflicts with other instructions"],
  goal: ["The device exists", "No device is protected", "No conflicts with other instructions"],
  adjustment: ["The device exists", "No device is protected", "No conflicts with other instructions"]
};

const SPEAKER_LABELS = { ai: "AI", you: "You" };

// Open by default, so the user sees how the instruction was made without an extra tap.
export function madeSection(instruction) {
  const section = element("details", "made");
  section.open = true;
  section.append(element("summary", "section-label", "How it was made"), stepList(instruction));
  return section;
}

function stepList(instruction) {
  const list = element("ol", "made-steps");
  for (const step of stepsOf(instruction)) {
    list.append(stepNode(step.label, step.nodes));
  }

  return list;
}

// The steps that apply to this instruction. A step with nothing to say is left out, so the list stays short.
function stepsOf(instruction) {
  const kind = kindOf(instruction);
  const steps = [{ label: "You wrote", nodes: [element("blockquote", "made-quote", instruction.text)] }];

  if (instruction.conversationLines.length > 0) {
    steps.push({ label: "The conversation", nodes: conversationNodes(instruction.conversationLines) });
  }

  steps.push({ label: "Drafted by", nodes: [element("p", "detail-line", draftedText(instruction))] });

  if (instruction.assumptions.length > 0) {
    steps.push({ label: "The AI assumed", nodes: [assumedList(instruction.assumptions)] });
  }

  if (kind !== null) {
    steps.push({ label: "The structured result", nodes: structureNodes(instruction) });
  }

  if (kind !== null && instruction.status !== "needs_info") {
    steps.push({ label: "Checked by Grubbling", nodes: checkNodes(instruction, kind) });
  }

  if (kind === "rule" && (instruction.status === "active" || instruction.status === "paused")) {
    steps.push({ label: "Written to Home Assistant", nodes: automationNodes(instruction) });
  }

  return steps;
}

function stepNode(label, nodes) {
  const item = element("li", "made-step");
  item.append(element("p", "made-label", label), ...nodes);
  return item;
}

// "AI  Which heater do you mean?" and "You  The floor one". The text is the question or the answer as it was written.
function conversationNodes(lines) {
  return lines.map(line => {
    const node = element("p", "made-line");
    node.append(element("span", "made-speaker", SPEAKER_LABELS[line.speaker] ?? line.speaker), element("span", null, line.text));
    return node;
  });
}

// The name of the AI and the time. The name is a snapshot, so it still reads right after that provider is deleted.
function draftedText(instruction) {
  const when = dayAndClock(new Date(instruction.updatedUtc));
  return instruction.draftedBy ? `${instruction.draftedBy}, ${when}` : when;
}

function assumedList(assumptions) {
  const list = element("ul", "made-list");
  for (const text of assumptions) {
    list.append(element("li", "detail-line", text));
  }

  return list;
}

function structureNodes(instruction) {
  const nodes = [];
  for (const group of structureOf(instruction)) {
    nodes.push(element("p", "made-group", group.title));
    for (const line of group.lines) {
      nodes.push(structureLine(line));
    }
  }

  nodes.push(jsonToggle("Show as JSON", "Hide the JSON", () => storedStructure(instruction)));
  return nodes;
}

// The entity id goes after the name in small muted text, when the entity has a name.
function structureLine(line) {
  const node = element("p", "detail-line", line.text);
  if (line.entityId) {
    node.append(" ", element("span", "made-entity", line.entityId));
  }

  return node;
}

// The structure as it is stored: the rule, the goal or the adjustment, with the same field names.
function storedStructure(instruction) {
  const kind = kindOf(instruction);
  return { [kind]: instruction[kind] };
}

// The checks, each with a tick when nothing was found. When something was found, it is shown as it is, under "Grubbling found:".
function checkNodes(instruction, kind) {
  const problems = instruction.problems;
  const warnings = instruction.warnings;
  if (problems.length === 0 && warnings.length === 0) {
    return CHECKS[kind].map(label => element("p", "check-ok", `✓ ${label}`));
  }

  return [element("p", "detail-line", "Grubbling found:"), foundList(problems, warnings)];
}

function foundList(problems, warnings) {
  const list = element("ul", "problem-list");
  for (const text of problems) {
    list.append(element("li", "notice notice-error", text));
  }

  for (const text of warnings) {
    list.append(element("li", "notice notice-warning", text));
  }

  return list;
}

// A rule that is active runs as its automation. A paused one has none, because pausing removes it from Home Assistant.
function automationNodes(instruction) {
  if (instruction.status === "paused") {
    return [element("p", "detail-line", "Paused. Its automation was taken out of Home Assistant, and it is written again when the instruction is activated.")];
  }

  const encodedId = encodeURIComponent(instruction.id);
  return [
    automationLine(instruction),
    jsonToggle("Show the automation", "Hide the automation", () => getJson(`api/instructions/${encodedId}/automation`))
  ];
}

function automationLine(instruction) {
  const line = element("p", "detail-line", `Runs as the automation ${instruction.automationId}. `);
  const link = element("a", "automation-link", "Open in Home Assistant");

  // The link is absolute on purpose: it opens Home Assistant's own page in the top window, not inside this panel.
  link.href = `/config/automation/edit/${encodeURIComponent(instruction.automationId)}`;
  link.target = "_top";
  link.rel = "noopener";
  line.append(link);
  return line;
}

// A button that shows a block of JSON under it, and hides it again. The JSON is read on the first press only. It is shown
// with textContent, so nothing in it is read as HTML.
function jsonToggle(showLabel, hideLabel, read) {
  const block = element("div");
  const button = element("button", "button", showLabel);
  button.type = "button";

  const pre = element("pre", "made-json");
  pre.hidden = true;

  // A failed read leaves the box empty and shows the problem, and the next press tries again.
  const problem = element("div");
  button.addEventListener("click", async () => {
    pre.hidden = !pre.hidden;
    button.textContent = pre.hidden ? showLabel : hideLabel;
    if (pre.hidden || pre.textContent !== "") {
      return;
    }

    try {
      pre.textContent = JSON.stringify(await read(), null, 2);
      problem.replaceChildren();
    } catch (error) {
      problem.replaceChildren(problemFrom(error));
    }
  });

  block.append(button, pre, problem);
  return block;
}
