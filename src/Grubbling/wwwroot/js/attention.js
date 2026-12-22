// The Home card "Needs attention": the questions that wait for the user's answer, and the problems of the last day, such
// as a device that did not do what was expected. It is hidden when there are none. "Mark as seen" hides the problems shown
// now, and a new one shows again.
import { getJson, postJson } from "./api.js";
import { button, chip, element, problemFrom, row } from "./dom.js";
import { nameOf } from "./devices.js";
import { swap } from "./keep-focus.js";
import { formatWhen } from "./time.js";

// Called each time the Home tab refreshes, like the other cards. A failed read hides the card, and the reason goes to the console.
export async function showAttentionCard() {
  const card = document.getElementById("attention-card");
  try {
    const view = await getJson("api/attention");
    card.hidden = view.problems.length + view.questions.length === 0;
    swap(document.getElementById("attention-body"), [...questionList(view.questions), ...problemList(view.problems)]);
  } catch (error) {
    console.error(error);
    card.hidden = true;
  }
}

function questionList(questions) {
  if (questions.length === 0) {
    return [];
  }

  return [element("h3", "attention-heading", "Waiting for your answer"), ...questions.map(questionRow)];
}

// The whole row is a link to the page where the question is answered.
function questionRow(question) {
  const link = element("a", "attention-link");
  link.href = question.link;
  const kind = question.kind === "agent" ? "Agent asks" : "Instruction";
  link.append(row(question.title, question.text, chip(kind, "primary")));
  return link;
}

function problemList(problems) {
  if (problems.length === 0) {
    return [];
  }

  const seen = button("Mark as seen", async () => {
    seen.disabled = true;
    try {
      await postJson("api/attention/seen");
      await showAttentionCard();
    } catch (error) {
      seen.after(problemFrom(error));
      seen.disabled = false;
    }
  });

  const heading = element("div", "attention-problems-header");
  heading.append(element("h3", "attention-heading", "Problems in the last day"), seen);
  return [heading, ...problems.map(problemRow)];
}

// A warning about no instruction and no device is about the home itself, such as a full disk, so nothing was missed.
function labelOf(problem) {
  if (problem.kind === "failed") {
    return "Failed";
  }

  return problem.instructionId || problem.entityId ? "Missed" : "Warning";
}

// "03:30 · Electrolux wp71", with a link to the instruction when the problem belongs to one.
function problemRow(problem) {
  const when = formatWhen(new Date(problem.timeUtc));
  const where = problem.entityId ? ` · ${nameOf(problem.entityId)}` : "";
  const tint = problem.kind === "failed" ? "error" : "warning";
  const line = row(problem.message, `${when}${where}`, chip(labelOf(problem), tint));
  if (!problem.instructionId) {
    return line;
  }

  const link = element("a", "attention-link");
  link.href = `#instructions/all/${encodeURIComponent(problem.instructionId)}`;
  link.append(line);
  return link;
}
