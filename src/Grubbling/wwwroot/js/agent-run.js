// The page of one run: when it ran and why, the summary, the problem if it did not finish, the prompt the AI was given,
// and then each tool call in order, with what the AI wrote between them. Each call can show the answer it got. Everything
// is shown as text, so nothing the AI wrote is read as HTML.
import { chip, element } from "./dom.js";
import { loadAgentTools, loadRun } from "./agent-api.js";
import { grubNode, kindOf } from "./grub.js";
import { backLink, renderView, sectionBlock } from "./agent-view.js";
import { profileHash } from "./agent-profile.js";
import { actStepLine } from "./agent-act-text.js";
import {
  problemWords,
  runStatusLabel,
  runStatusTint,
  runWhen,
  saidWords,
  shortArguments,
  stepTitle,
  tokenWords
} from "./agent-text.js";

export async function showRunPage(agentId, runId) {
  const [run, tools] = await Promise.all([loadRun(agentId, runId), loadAgentTools()]);

  const card = element("section", "card card-wide");
  card.append(headerNode(run), bodyNode(run, tools));
  renderView(backLink(`‹ ${run.agentName}`, profileHash(agentId)), card);
}

function headerNode(run) {
  const header = element("div", "card-header");
  const chips = element("div", "page-chips");
  chips.append(chip(runStatusLabel(run.status), runStatusTint(run.status)));
  if (run.testRun) {
    chips.append(chip("Test", "neutral"));
  }

  const who = element("div", "who");
  who.append(grubNode(kindOf({ name: run.agentName }), "awake", 48), element("h2", "card-title", run.agentName));

  header.append(who, chips);
  return header;
}

function bodyNode(run, tools) {
  const body = element("div", "card-body");
  body.append(detailsNode(run), summarySection(run));

  if (run.status !== "done") {
    body.append(problemSection(run));
  }

  body.append(promptSection(run), stepsSection(run, tools));
  return body;
}

// The time and the trigger on one line, then the model and the tokens when the provider counted them.
function detailsNode(run) {
  const lines = [`${runWhen(new Date(run.startedUtc))} · ${run.trigger}`, run.modelName, tokenWords(run.usage)];
  const block = element("div");
  block.append(...lines.filter(Boolean).map(line => element("p", "detail-line", line)));
  return block;
}

function summarySection(run) {
  if (!run.summary) {
    return sectionBlock("Summary", [element("p", "muted", "The agent wrote no summary.")]);
  }

  return sectionBlock("Summary", [element("p", "agent-summary", run.summary)]);
}

// A run that failed or was capped shows its problem as a warning. The words come from the run.
function problemSection(run) {
  return sectionBlock("Problem", [element("p", "notice notice-warning", problemWords(run))]);
}

// Only the newest runs of an agent keep their prompt, so an older run says so.
function promptSection(run) {
  if (!run.prompt) {
    return sectionBlock("Prompt", [element("p", "muted", "Not kept for this run. Only an agent's newest runs keep their prompt.")]);
  }

  return sectionBlock("Prompt", [toggle(run.prompt, "made-json run-prompt", "prompt")]);
}

function stepsSection(run, tools) {
  const replies = run.replies ?? [];
  if (run.steps.length === 0 && replies.length === 0) {
    return sectionBlock("What it did", [element("p", "muted", "The agent answered without looking anything up.")]);
  }

  const list = element("ol", "made-steps run-steps");
  run.steps.forEach((step, index) => {
    list.append(...repliesAt(replies, index), stepNode(step, tools));
  });
  list.append(...repliesAt(replies, run.steps.length));
  return sectionBlock("What it did", [list]);
}

// What the AI wrote before the step at this index. The words after the last step come at run.steps.length.
function repliesAt(replies, index) {
  return replies
    .filter(reply => reply.afterSteps === index)
    .map(replyNode);
}

function replyNode(reply) {
  const item = element("li", "made-step run-reply");
  item.append(element("p", "made-label", "The AI wrote"), element("p", "agent-summary", reply.text));
  return item;
}

function stepNode(step, tools) {
  const item = element("li", "made-step");
  item.append(element("p", "made-label", stepTitle(step.tool, tools)));

  // What a notification or a suggestion says is the point of the step, so it is shown without opening the answer.
  const said = saidWords(step.tool, step.arguments);
  if (said) {
    item.append(element("p", "made-said", said));
  }

  // An act step says what it did, asked, or was refused, so the run shows the result without opening the answer.
  const act = actStepLine(step.tool, step.arguments, step.answer);
  if (act) {
    item.append(element("p", "made-said", act));
  }

  const args = shortArguments(step.arguments);
  if (args !== "") {
    item.append(element("p", "detail-line", args));
  }

  item.append(element("p", "made-entity", `${step.durationMs} ms`), toggle(step.answer, "made-json", "answer"));
  return item;
}

// The text is already on the page, so the toggle only shows or hides it. The text is set with textContent.
function toggle(text, className, what) {
  const block = element("div");
  const pre = element("pre", className, text);
  pre.hidden = true;

  const button = element("button", "button", `Show ${what}`);
  button.type = "button";
  button.setAttribute("aria-expanded", "false");
  button.addEventListener("click", () => {
    pre.hidden = !pre.hidden;
    button.setAttribute("aria-expanded", String(!pre.hidden));
    button.textContent = pre.hidden ? `Show ${what}` : `Hide ${what}`;
  });

  block.append(button, pre);
  return block;
}
