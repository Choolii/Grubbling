// The Instructions list: a grid with a card for each instruction. A card is a link to the instruction's own page, and shows
// the name, one line of what it does, what happens next and the chips. Nothing else, so a long list stays easy to scan.
import { chip, element } from "./dom.js";
import { grubNode } from "./grub.js";
import { nextText } from "./instruction-next.js";
import { adjustmentShort, goalShort, ruleShort } from "./instruction-text.js";
import { statusLabel, statusTint } from "./labels.js";

// The cards of one filter. The filter key goes into each card's link, so the page's back link returns to the same filter.
export function instructionGrid(instructions, filterKey, plans) {
  const grid = element("div", "instruction-grid");
  grid.append(...sortForList(instructions).map(instruction => cardFor(instruction, filterKey, plans)));
  return grid;
}

// Rows that need the user come first. Inside each group the newest comes first.
export function sortForList(instructions) {
  return [...instructions].sort((a, b) => {
    const attention = Number(needsAttention(b)) - Number(needsAttention(a));
    if (attention !== 0) {
      return attention;
    }

    return Date.parse(b.createdUtc) - Date.parse(a.createdUtc);
  });
}

// A problem, an automation flag or error, or a question waiting for an answer. A warning alone does not count.
export function needsAttention(instruction) {
  return instruction.status === "needs_info"
    || (instruction.problems ?? []).length > 0
    || Boolean(instruction.automationFlag)
    || Boolean(instruction.automationError);
}

// The name of the row: the summary when there is one, else the user's own words on one line.
export function rowName(instruction) {
  if (instruction.summary) {
    return instruction.summary;
  }

  return instruction.text.replace(/\s+/g, " ").trim();
}

// The one line under the name, in plain words. A question waiting for an answer says so instead.
export function rowLine(instruction) {
  if (instruction.status === "needs_info") {
    return needsAnswerText(instruction.questions ?? []);
  }

  if (instruction.goal) {
    return goalShort(instruction.goal);
  }

  if (instruction.rule) {
    return ruleShort(instruction.rule);
  }

  if (instruction.adjustment) {
    return adjustmentShort(instruction.adjustment);
  }

  return "";
}

function needsAnswerText(questions) {
  if (questions.length === 0) {
    return "Needs your answer";
  }

  return `Needs your answer: ${questions.length} ${questions.length === 1 ? "question" : "questions"}`;
}

// The kind of the instruction as a chip: Goal, Limit, Rule or Adjust. A question has no kind yet, so it has no chip.
export function kindChipLabel(instruction) {
  if (instruction.goal) {
    return "Goal";
  }

  if (instruction.isLimit) {
    return "Limit";
  }

  if (instruction.rule) {
    return "Rule";
  }

  if (instruction.adjustment) {
    return "Adjust";
  }

  if (instruction.aiDecision) {
    return "AI decision";
  }

  return null;
}

function cardFor(instruction, filterKey, plans) {
  const link = element("a", "instruction-card");
  link.href = `#instructions/${filterKey}/${encodeURIComponent(instruction.id)}`;
  link.append(element("span", "instruction-card-name", rowName(instruction)), lineFor(instruction));

  const next = nextText(instruction, plans);
  if (next !== "") {
    link.append(element("span", "instruction-card-next", next));
  }

  link.append(chipsFor(instruction));
  return link;
}

// A question waiting for an answer is the AI speaking, so the asking character stands beside it.
function lineFor(instruction) {
  const line = element("span", "instruction-card-line", rowLine(instruction));
  if (instruction.status !== "needs_info") {
    return line;
  }

  const asking = element("span", "instruction-card-asking");
  asking.append(grubNode("brand", "ask", 32), line);
  return asking;
}

// The attention dot comes first, so it is the first thing the eye finds. The status and the kind follow.
function chipsFor(instruction) {
  const chips = element("span", "instruction-card-chips");
  if (needsAttention(instruction)) {
    const dot = element("span", "attention-dot");
    dot.title = "Needs your attention";
    dot.setAttribute("role", "img");
    dot.setAttribute("aria-label", dot.title);
    chips.append(dot);
  }

  chips.append(chip(statusLabel(instruction.status), statusTint(instruction.status)));
  if (instruction.previewOnly) {
    chips.append(chip("Preview", "warning"));
  }

  const kind = kindChipLabel(instruction);
  if (kind !== null) {
    chips.append(chip(kind, "neutral"));
  }

  return chips;
}
