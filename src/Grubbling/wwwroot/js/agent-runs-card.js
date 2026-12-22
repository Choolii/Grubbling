// The runs card on an agent's profile: the newest runs, each with its status and what it cost. A row opens the run.
import { chip, element } from "./dom.js";
import { rowLink } from "./agent-view.js";
import { firstLine, runStatusLabel, runStatusTint, runWhen } from "./agent-text.js";

const RUNS_SHOWN = 30;

export function runsCard(agentId, runs) {
  const card = element("section", "card");
  const header = element("div", "card-header");
  header.append(element("h2", "card-title", "Runs"));

  const body = element("div", "card-body");
  body.append(...runNodes(agentId, runs.slice(0, RUNS_SHOWN)));
  card.append(header, body);
  return card;
}

function runNodes(agentId, runs) {
  if (runs.length === 0) {
    return [element("p", "muted", "No runs yet.")];
  }

  const now = new Date();
  return [costLine(runs), ...runs.map(run => runRow(agentId, run, now))];
}

// What the runs shown cost together. It is unknown when one of them has no price, as on the Economy tab.
function costLine(runs) {
  const unknown = runs.some(run => run.usage && run.cost === null);
  if (unknown) {
    return element("p", "muted", "Add prices to your AI models under Settings → AI to see what each run cost.");
  }

  const total = runs.reduce((sum, run) => sum + (run.cost ?? 0), 0);
  return element("p", "detail-line", `These ${runs.length} runs cost ${moneyWords(total)}.`);
}

function runRow(agentId, run, now) {
  const chips = [chip(runStatusLabel(run.status), runStatusTint(run.status))];
  if (run.testRun) {
    chips.push(chip("Test", "neutral"));
  }

  const cost = costWords(run);
  if (cost) {
    chips.push(chip(cost, "neutral"));
  }

  return rowLink({
    href: `#agents/${encodeURIComponent(agentId)}/runs/${encodeURIComponent(run.id)}`,
    title: `${runWhen(new Date(run.startedUtc), now)} · ${run.trigger}`,
    line: firstLine(run.summary),
    chips,
    warning: run.status === "failed"
  });
}

// The cost when the model has a price, or else the tokens. Nothing for a run that used no AI.
function costWords(run) {
  if (!run.usage) {
    return null;
  }

  if (run.cost === null) {
    return `${run.usage.promptTokens + run.usage.completionTokens} tokens`;
  }

  return moneyWords(run.cost);
}

// A run often costs less than a cent, so a small cost says so instead of showing 0.00.
function moneyWords(amount) {
  if (amount > 0 && amount < 0.01) {
    return "under 0.01";
  }

  return amount.toFixed(2);
}
